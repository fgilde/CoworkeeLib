using System.Collections.Concurrent;
using System.ComponentModel;
using System.Security.Cryptography;
using System.Text.Json;
using Coworkee.Contracts.Configuration;
using Coworkee.Contracts.Identity;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Coworkee.AuthServer.External;

/// <summary>A sign-in provider as the auth server offers it; <see cref="Options"/> holds everything merged (label, order, secrets in plain text).</summary>
public sealed record EffectiveProvider(string Scheme, ExternalProviderOptions Options, SignInProviderSource Source);

/// <summary>
/// The sign-in providers in force, registered as authentication schemes at runtime: a provider added, changed or removed takes effect
/// with the next request once the cached list expires (or its <see cref="CacheTag"/> is removed), without a restart.
/// </summary>
public sealed partial class ExternalSchemes(
    HybridCache cache, IOptionsMonitor<AuthServerOptions> options, IAuthenticationSchemeProvider schemes, IEnumerable<ExternalSchemeHandler> handlers,
    IEnumerable<IExternalSchemeOptionsCache> optionCaches, ILogger<ExternalSchemes> logger)
{
    public const string CacheTag = "coworkee:sign-in-providers";

    // holds secrets in plain text: never in the distributed cache
    internal static readonly HybridCacheEntryOptions Entry = new()
    {
        Expiration = TimeSpan.FromSeconds(15),
        LocalCacheExpiration = TimeSpan.FromSeconds(15),
        Flags = HybridCacheEntryFlags.DisableDistributedCache,
    };

    private readonly Dictionary<ExternalProviderType, Type> _handlers = handlers.GroupBy(h => h.Type).ToDictionary(g => g.Key, g => g.Last().HandlerType);
    private readonly ConcurrentDictionary<string, bool> _reportedIncomplete = new(StringComparer.OrdinalIgnoreCase);
    private readonly SemaphoreSlim _reconciling = new(1, 1);
    private volatile Applied _applied = new(string.Empty, Snapshot.Empty);

    /// <summary>The providers in force, in their order; registers the schemes of new or changed ones and removes the others first.</summary>
    public async ValueTask<IReadOnlyList<EffectiveProvider>> GetAsync(CancellationToken cancellationToken)
    {
        var current = await cache.GetOrCreateAsync(CacheTag, this, static (self, _) => ValueTask.FromResult(self.Merge()), Entry, [CacheTag], cancellationToken);
        if (current.Fingerprint != _applied.From)
        {
            await ApplyAsync(current, cancellationToken);
        }

        return _applied.Offered.Providers;
    }

    /// <summary>The provider of a registered scheme.</summary>
    public EffectiveProvider? Find(string scheme) => _applied.Offered.ByScheme.GetValueOrDefault(scheme);

    /// <summary>The origins the sign-in form may redirect to (content security policy form-action).</summary>
    public static IReadOnlyList<string> Origins(IEnumerable<EffectiveProvider> providers) =>
        [.. providers.SelectMany(p => ExternalProviderPresets.Origins(p.Options)).Distinct(StringComparer.OrdinalIgnoreCase)];

    private Snapshot Merge()
    {
        var providers = new List<(EffectiveProvider Provider, string Hash)>();
        foreach (var (scheme, configured) in options.CurrentValue.External.Providers)
        {
            if (!configured.Enabled || !_handlers.ContainsKey(configured.Type))
            {
                continue;
            }

            if (ExternalProviderPresets.Missing(configured) is { Count: > 0 } missing)
            {
                if (_reportedIncomplete.TryAdd(scheme, true))
                {
                    LogNotConfigured(scheme, string.Join(", ", missing));
                }

                continue;
            }

            // a copy, so the snapshot stays as it was hashed
            var json = JsonSerializer.SerializeToUtf8Bytes(configured);
            providers.Add((new EffectiveProvider(scheme, JsonSerializer.Deserialize<ExternalProviderOptions>(json)!, SignInProviderSource.Code),
                Convert.ToHexString(SHA256.HashData(json))));
        }

        return new Snapshot([.. providers.OrderBy(p => p.Provider.Options.Order ?? int.MaxValue)]);
    }

    private async Task ApplyAsync(Snapshot current, CancellationToken cancellationToken)
    {
        await _reconciling.WaitAsync(cancellationToken);
        try
        {
            if (current.Fingerprint == _applied.From)
            {
                return;
            }

            // a name another scheme of the app has stays that scheme's: the provider is never offered, configured or removed
            var ours = _applied.Offered.Hashes;
            var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var provider in current.Providers)
            {
                if (!ours.ContainsKey(provider.Scheme) && await schemes.GetSchemeAsync(provider.Scheme) is not null)
                {
                    taken.Add(provider.Scheme);
                    LogSchemeTaken(provider.Scheme);
                }
            }

            var offered = current.Without(taken);
            // first, so the options of a (re)added scheme are built from the new provider
            _applied = new Applied(current.Fingerprint, offered);
            foreach (var (scheme, hash) in ours)
            {
                if (offered.Hashes.GetValueOrDefault(scheme) != hash)
                {
                    schemes.RemoveScheme(scheme);
                    foreach (var optionCache in optionCaches)
                    {
                        optionCache.Forget(scheme);
                    }
                }
            }

            var refused = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var provider in offered.Providers)
            {
                if (ours.GetValueOrDefault(provider.Scheme) != offered.Hashes[provider.Scheme]
                    && !schemes.TryAddScheme(new AuthenticationScheme(provider.Scheme, provider.Options.DisplayName ?? provider.Scheme, _handlers[provider.Options.Type])))
                {
                    // registered by someone else since the check above
                    refused.Add(provider.Scheme);
                    LogSchemeTaken(provider.Scheme);
                }
            }

            if (refused.Count > 0)
            {
                _applied = new Applied(current.Fingerprint, offered.Without(refused));
            }
        }
        finally
        {
            _reconciling.Release();
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Sign-in provider {Scheme} is not configured ({Missing} empty); it is not offered.")]
    private partial void LogNotConfigured(string scheme, string missing);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Sign-in provider {Scheme} is not offered: another authentication scheme has its name.")]
    private partial void LogSchemeTaken(string scheme);

    /// <summary>The snapshot the schemes were last reconciled with (<see cref="Snapshot.Fingerprint"/>) and the providers offered of it.</summary>
    private sealed record Applied(string From, Snapshot Offered);

    /// <summary>The merged providers with a hash of each one's options; immutable, so the local cache keeps the instance instead of a serialized copy.</summary>
    [ImmutableObject(true)]
    internal sealed class Snapshot
    {
        public static readonly Snapshot Empty = new([]);

        public Snapshot(IReadOnlyList<(EffectiveProvider Provider, string Hash)> providers)
        {
            Providers = [.. providers.Select(p => p.Provider)];
            Hashes = providers.ToDictionary(p => p.Provider.Scheme, p => p.Hash, StringComparer.OrdinalIgnoreCase);
            ByScheme = Providers.ToDictionary(p => p.Scheme, StringComparer.OrdinalIgnoreCase);
            Fingerprint = string.Join(';', providers.Select(p => $"{p.Provider.Scheme}:{p.Hash}"));
        }

        public IReadOnlyList<EffectiveProvider> Providers { get; }

        public IReadOnlyDictionary<string, string> Hashes { get; }

        public IReadOnlyDictionary<string, EffectiveProvider> ByScheme { get; }

        public string Fingerprint { get; }

        public Snapshot Without(IReadOnlySet<string> schemes) =>
            schemes.Count == 0 ? this : new Snapshot([.. Providers.Where(p => !schemes.Contains(p.Scheme)).Select(p => (p, Hashes[p.Scheme]))]);
    }
}
