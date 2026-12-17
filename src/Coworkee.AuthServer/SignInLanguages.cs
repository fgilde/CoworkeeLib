using Coworkee.Application.Caching;
using Coworkee.Application.Localization;
using Coworkee.Core.Security;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.DependencyInjection;

namespace Coworkee.AuthServer;

/// <summary>
/// The languages of the account pages' language switch: those the app offers (<see cref="IOfferedLanguages"/> of CoworkeeTextsModule, the enabled
/// languages), else English and the languages of the auth server's own texts; the same for every visitor, kept a minute like the branding.
/// </summary>
public sealed class SignInLanguages(HybridCache cache, IServiceProvider services)
{
    private static readonly HybridCacheEntryOptions Entry = new() { Expiration = TimeSpan.FromMinutes(1), LocalCacheExpiration = TimeSpan.FromMinutes(1) };

    private const string Prefix = "Coworkee.AuthServer.Texts.";

    public async Task<IReadOnlyList<OfferedLanguage>> GetAsync(CancellationToken cancellationToken) =>
        await cache.GetOrCreateInScopeAsync(services, new ImpersonatedUser(null, null), "coworkee:auth-languages", LoadAsync, Entry, cancellationToken: cancellationToken);

    private static async Task<IReadOnlyList<OfferedLanguage>> LoadAsync(IServiceProvider scope, CancellationToken cancellationToken) =>
        scope.GetServices<IOfferedLanguages>().FirstOrDefault() is { } offered
            ? await offered.GetAsync(cancellationToken)
            : OfferedLanguage.For(typeof(SignInLanguages).Assembly.GetManifestResourceNames()
                .Where(n => n.StartsWith(Prefix, StringComparison.Ordinal) && n.EndsWith(".json", StringComparison.Ordinal))
                .Select(n => n[Prefix.Length..^".json".Length]).Prepend("en"));
}
