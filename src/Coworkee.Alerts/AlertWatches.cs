using Coworkee.Contracts.Alerts;
using Coworkee.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Coworkee.Alerts;

/// <summary>
/// The fields active Changed rules watch, per tenant and set, for code that must decide without a query of its own (the change sink inside a save, the
/// signals). Read again after <see cref="Fresh"/>, and at once on this instance when a rule is saved.
/// </summary>
internal sealed partial class AlertWatches(IServiceScopeFactory scopes, TimeProvider clock, ILogger<AlertWatches> logger)
{
    // ponytail: other instances see a saved rule within this; a realtime signal to every instance if that is too late
    public static readonly TimeSpan Fresh = TimeSpan.FromSeconds(15);

    private volatile Snapshot? _snapshot;
    private int _refreshing;

    public async Task<Snapshot> GetAsync(CancellationToken cancellationToken) =>
        _snapshot is { } snapshot && clock.GetUtcNow() - snapshot.At < Fresh ? snapshot : await LoadAsync(cancellationToken);

    /// <summary>The watches as known now, without waiting (inside a save): read once at the first call, then a stale copy while a fresh one is read in the background.</summary>
    public Snapshot Current
    {
        get
        {
            if (_snapshot is not { } snapshot)
            {
                return Task.Run(() => LoadAsync(CancellationToken.None)).GetAwaiter().GetResult();
            }

            if (clock.GetUtcNow() - snapshot.At >= Fresh && Interlocked.Exchange(ref _refreshing, 1) == 0)
            {
                _ = Task.Run(async () =>
                {
                    try
                    {
                        await LoadAsync(CancellationToken.None);
                    }
                    catch (Exception exception) when (exception is not OperationCanceledException)
                    {
                        LogFailed(exception);
                    }
                    finally
                    {
                        Volatile.Write(ref _refreshing, 0);
                    }
                });
            }

            return snapshot;
        }
    }

    /// <summary>A rule was saved on this instance: the next use reads them again.</summary>
    public void Changed() => _snapshot = null;

    private async Task<Snapshot> LoadAsync(CancellationToken cancellationToken)
    {
        var at = clock.GetUtcNow();
        await using var scope = scopes.CreateAsyncScope();
        var rows = await scope.ServiceProvider.GetRequiredService<CoworkeeDbContext>().Set<AlertRule>().IgnoreQueryFilters().AsNoTracking()
            .Where(r => r.IsActive && r.Condition == AlertCondition.Changed && r.DateField != null)
            .Select(r => new Watch(r.TenantId, r.Id, r.EntitySet, r.DateField!))
            .ToListAsync(cancellationToken);
        var snapshot = new Snapshot(at, rows);
        _snapshot = snapshot;
        return snapshot;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The alert rules could not be read again")]
    private partial void LogFailed(Exception exception);

    internal sealed record Watch(Guid TenantId, Guid RuleId, string EntitySet, string Property);

    internal sealed record Snapshot(DateTimeOffset At, IReadOnlyList<Watch> Watches)
    {
        /// <summary>The properties of the set Changed rules of the tenant watch.</summary>
        public IReadOnlySet<string> Properties(Guid? tenantId, string entitySet) =>
            Watches.Where(w => (tenantId is null || w.TenantId == tenantId) && w.EntitySet == entitySet).Select(w => w.Property).ToHashSet(StringComparer.OrdinalIgnoreCase);
    }
}
