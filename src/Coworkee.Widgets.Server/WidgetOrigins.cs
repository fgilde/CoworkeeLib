using System.ComponentModel;
using System.Net;
using Coworkee.Contracts.Identity;
using Coworkee.Contracts.Net;
using Coworkee.Contracts.Widgets;
using Coworkee.Core.Security;
using Coworkee.Identity.ApiKeys;
using Coworkee.Identity.Domain;
using Coworkee.Infrastructure.Persistence;
using Coworkee.Settings;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Coworkee.Widgets.Server;

/// <summary>
/// The sites the widgets work on: <see cref="Listed"/> in the setting, the <see cref="KeyOrigins"/> of active publishable keys and the app's <see cref="Own"/>
/// pages (its public address and <see cref="WidgetServerOptions.AppOrigins"/>). All normalized with <see cref="WidgetOrigin.Normalize"/>.
/// </summary>
/// <param name="AnonymousIpRanges">Empty: any address; null: the stored list cannot be read and no address may use the anonymous widgets.</param>
[ImmutableObject(true)]
public sealed record WidgetOriginSet(IReadOnlySet<string> Listed, IReadOnlySet<string> KeyOrigins, IReadOnlySet<string> Own, bool OnlyListed, IReadOnlyList<IpRange>? AnonymousIpRanges)
{
    /// <summary>Pages of <paramref name="origin"/> may sign in to the widgets and call the API from the browser.</summary>
    public bool MayLogin(string origin) => WidgetOrigin.Normalize(origin) is { } o && (Listed.Contains(o) || KeyOrigins.Contains(o) || Own.Contains(o));

    /// <summary>Pages of <paramref name="origin"/> may use the anonymous widgets: any site, or with <see cref="OnlyListed"/> those <see cref="MayLogin"/> allows.</summary>
    public bool MayUseAnonymous(string origin) => !OnlyListed || MayLogin(origin);

    /// <summary>A visitor from <paramref name="client"/> may use the anonymous widgets: no ranges set, or one of them contains the address.</summary>
    public bool MayUseAnonymousFrom(IPAddress? client) => AnonymousIpRanges is { } ranges && (ranges.Count == 0 || IpRange.AnyContains(ranges, client));
}

/// <summary>
/// The current <see cref="WidgetOriginSet"/>, read on every cross-origin request: cached under the settings tag and <see cref="CacheTag"/>, which a saved
/// setting or publishable key clears on every instance.
/// </summary>
internal sealed class WidgetOrigins(HybridCache cache, IServiceScopeFactory scopes)
{
    public const string CacheTag = WidgetOrigin.CacheTag;

    // read on every cross-origin request: it stays in each instance's memory, removals reach the others through RedisHybridCache
    private static readonly HybridCacheEntryOptions Entry = new()
    {
        Expiration = TimeSpan.FromMinutes(5), LocalCacheExpiration = TimeSpan.FromMinutes(5), Flags = HybridCacheEntryFlags.DisableDistributedCache,
    };

    public async Task<WidgetOriginSet> CurrentAsync(CancellationToken ct) =>
        await cache.GetOrCreateAsync(CacheTag, scopes, static (scopes, token) => new ValueTask<WidgetOriginSet>(LoadAsync(scopes, token)), Entry,
            [ISettingProvider.CacheTag, CacheTag], ct);

    private static async Task<WidgetOriginSet> LoadAsync(IServiceScopeFactory scopes, CancellationToken ct)
    {
        // the same set for everyone: read as nobody, the keys of every tenant
        using var acting = CurrentUserScope.Begin(new ImpersonatedUser(null, null));
        await using var scope = scopes.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var settings = services.GetRequiredService<ISettingProvider>();
        var now = services.GetRequiredService<TimeProvider>().GetUtcNow();
        // only keys that work: the key handler refuses those of an inactive or locked user and of an inactive organisation, so their sites go too
        var db = services.GetRequiredService<CoworkeeDbContext>();
        var keyOrigins = await (from key in db.Set<ApiKey>().IgnoreQueryFilters().AsNoTracking()
                                join user in db.Set<User>().IgnoreQueryFilters() on key.UserId equals user.Id
                                join tenant in db.Set<Tenant>().IgnoreQueryFilters() on key.TenantId equals tenant.Id
                                where key.Kind == ApiKeyKind.Publishable && key.RevokedAt == null && key.ExpiresAt > now
                                    && user.IsActive && (user.LockoutEnd == null || user.LockoutEnd <= now) && user.TenantId == key.TenantId && tenant.IsActive
                                select key.Origins)
            .ToListAsync(ct);
        return Build(await settings.GetAsync(WidgetSettingNames.Origins, ct), await settings.GetAsync<bool>(WidgetSettingNames.OnlyListedOrigins, ct),
            await settings.GetAsync(WidgetSettingNames.AllowedIpRanges, ct), keyOrigins.SelectMany(o => o), services.GetRequiredService<IOptions<WidgetServerOptions>>().Value,
            services.GetRequiredService<ILogger<WidgetOrigins>>());
    }

    internal static WidgetOriginSet Build(string? origins, bool onlyListed, string? ipRanges, IEnumerable<string> keyOrigins, WidgetServerOptions options, ILogger? logger = null) =>
        new(Normalized(Lines(origins)), Normalized(keyOrigins), Normalized(options.AppOrigins.Prepend(options.PublicUrl)), onlyListed, Ranges(ipRanges, logger));

    // the setting's check refuses bad lines; one stored around it must not break CORS for everyone: the anonymous widgets close, sign-in and the app go on
    private static IReadOnlyList<IpRange>? Ranges(string? text, ILogger? logger)
    {
        try
        {
            return IpRange.ParseList(text);
        }
        catch (FormatException exception)
        {
            logger?.LogError(exception, "The setting {Setting} cannot be read; the anonymous widgets answer no address until it is fixed", WidgetSettingNames.AllowedIpRanges);
            return null;
        }
    }

    internal static IEnumerable<string> Lines(string? text) => (text ?? "").Split(['\n', '\r'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    private static HashSet<string> Normalized(IEnumerable<string?> origins) => origins.Select(WidgetOrigin.Normalize).OfType<string>().ToHashSet(StringComparer.Ordinal);
}
