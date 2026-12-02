using Coworkee.AspNetCore.RateLimiting;
using Coworkee.Contracts.RateLimiting;
using Coworkee.Core.Security;
using Coworkee.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Coworkee.Settings.RateLimits;

/// <summary>
/// The built-in rules with the administrators' changes, and their own rules. Cached for a minute; a save clears the cache on this instance and, through
/// Redis, on the others.
/// </summary>
internal sealed partial class StoredRateLimitRules(
    IOptions<CoworkeeRateLimitOptions> options, HybridCache cache, IServiceScopeFactory scopes, ILogger<StoredRateLimitRules> logger) : IRateLimitRuleSource
{
    internal const string CacheTag = "coworkee:rate-limits";

    private static readonly HybridCacheEntryOptions Entry = new() { Expiration = TimeSpan.FromMinutes(1), LocalCacheExpiration = TimeSpan.FromMinutes(1) };

    public ValueTask<RateLimitRuleSet> GetAsync(CancellationToken cancellationToken) =>
        cache.GetOrCreateAsync(CacheTag, this, static (self, ct) => self.LoadAsync(ct), Entry, [CacheTag], cancellationToken);

    /// <summary>
    /// The built-in rules (changed ones as stored) followed by the own rules; with <paramref name="orphaned"/> also the stored changes of built-in rules the
    /// configuration no longer has (never applied, listed so they can be deleted). Not removed by themselves: another host (the auth server) may still have
    /// the policy.
    /// </summary>
    public IEnumerable<RateLimitRuleDto> Merge(IReadOnlyList<RateLimit> rows, bool orphaned = false)
    {
        var changed = rows.Where(r => r.BuiltIn is not null).ToDictionary(r => r.BuiltIn!, StringComparer.OrdinalIgnoreCase);
        var builtIns = options.Value.BuiltInRules().ToList();
        foreach (var builtIn in builtIns)
        {
            yield return changed.Remove(builtIn.BuiltIn!, out var row) ? row.ToDto() with { Target = builtIn.Target, Policy = builtIn.Policy } : builtIn;
        }

        foreach (var row in rows.Where(r => r.BuiltIn is null).OrderBy(r => r.CreatedAt))
        {
            yield return row.ToDto();
        }

        if (orphaned)
        {
            foreach (var row in changed.Values.OrderBy(r => r.BuiltIn, StringComparer.OrdinalIgnoreCase))
            {
                yield return row.ToDto() with { Source = RateLimitRuleSource.Orphaned };
            }
        }
    }

    public RateLimitRuleDto? FindBuiltIn(string name) =>
        options.Value.BuiltInRules().FirstOrDefault(r => string.Equals(r.BuiltIn, name, StringComparison.OrdinalIgnoreCase));

    private async ValueTask<RateLimitRuleSet> LoadAsync(CancellationToken cancellationToken)
    {
        try
        {
            using var actor = CurrentUserScope.Begin(new ImpersonatedUser(null, null));
            await using var scope = scopes.CreateAsyncScope();
            var rows = await scope.ServiceProvider.GetRequiredService<CoworkeeDbContext>().Set<RateLimit>().AsNoTracking().ToListAsync(cancellationToken);
            return new RateLimitRuleSet(Merge(rows));
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // e.g. before the migration that adds the table: the built-in rules keep working, and no request fails over its limits
            LogUnreadable(logger, exception);
            return new RateLimitRuleSet(options.Value.BuiltInRules());
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The stored rate limit rules cannot be read; the built-in rules apply for the next minute.")]
    private static partial void LogUnreadable(ILogger logger, Exception exception);
}
