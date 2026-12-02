using Coworkee.Settings.RateLimits;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Caching.Hybrid;

namespace Coworkee.Settings;

/// <summary>Clears the cached settings or rate limit rules after a save that changed them (on every instance with Redis).</summary>
internal sealed class SettingCacheInterceptor(HybridCache cache) : SaveChangesInterceptor
{
    private readonly HashSet<string> _pending = [];

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        Detect(eventData.Context);
        return ValueTask.FromResult(result);
    }

    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        Detect(eventData.Context);
        return result;
    }

    public override async ValueTask<int> SavedChangesAsync(SaveChangesCompletedEventData eventData, int result, CancellationToken cancellationToken = default)
    {
        if (_pending.Count > 0)
        {
            var tags = _pending.ToList();
            _pending.Clear();
            await cache.RemoveByTagAsync(tags, cancellationToken);
        }

        return result;
    }

    public override int SavedChanges(SaveChangesCompletedEventData eventData, int result)
    {
        if (_pending.Count > 0)
        {
            var tags = _pending.ToList();
            _pending.Clear();
            cache.RemoveByTagAsync(tags).AsTask().GetAwaiter().GetResult();
        }

        return result;
    }

    public override void SaveChangesFailed(DbContextErrorEventData eventData) => _pending.Clear();

    public override Task SaveChangesFailedAsync(DbContextErrorEventData eventData, CancellationToken cancellationToken = default)
    {
        _pending.Clear();
        return Task.CompletedTask;
    }

    private void Detect(DbContext? context)
    {
        if (context is null)
        {
            return;
        }

        if (Changed<SettingValue>(context))
        {
            _pending.Add(SettingProvider.CacheTag);
        }

        if (Changed<RateLimit>(context))
        {
            _pending.Add(StoredRateLimitRules.CacheTag);
        }
    }

    private static bool Changed<T>(DbContext context) where T : class =>
        context.ChangeTracker.Entries<T>().Any(e => e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted);
}
