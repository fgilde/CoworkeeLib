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

    public async Task<Snapshot> GetAsync(CancellationToken cancellationToken) =>
        _snapshot is { } snapshot && clock.GetUtcNow() - snapshot.At < Fresh ? snapshot : await LoadAsync(cancellationToken);

    /// <summary>The longest a save waits for the first read (or the read after a rule was saved on this instance).</summary>
    public static readonly TimeSpan FirstReadWait = TimeSpan.FromSeconds(2);

    /// <summary>
    /// The watches as known now, for code inside a save: a stale copy while a fresh one is read in the background. Without a copy (the start, a rule saved on
    /// this instance) it waits up to <see cref="FirstReadWait"/> for the read. It never throws: a read that fails or takes longer gives no watches (logged),
    /// so a business save never fails for alerts. The start reads them in the background already (<see cref="AlertWatchesWarmup"/>).
    /// </summary>
    public Snapshot Current
    {
        get
        {
            if (_snapshot is { } snapshot)
            {
                if (clock.GetUtcNow() - snapshot.At >= Fresh)
                {
                    Refresh();
                }

                return snapshot;
            }

            try
            {
                var loading = Refresh();
                return loading.Wait(FirstReadWait) ? loading.Result : Empty;
            }
            catch (Exception exception)
            {
                LogFailed(exception);
                return Empty;
            }
        }
    }

    private Snapshot Empty => new(DateTimeOffset.MinValue, []);

    /// <summary>A rule was saved on this instance: the watches are read again at once.</summary>
    public void Changed()
    {
        Interlocked.Increment(ref _generation);
        _snapshot = null;
        Volatile.Write(ref _loading, null);
        Refresh();
    }

    private Task<Snapshot>? _loading;
    private int _generation;

    /// <summary>Starts a read in the background.</summary>
    public void Warm() => Refresh();

    // one read at a time; failures are logged and leave the old copy
    private Task<Snapshot> Refresh()
    {
        if (Volatile.Read(ref _loading) is { IsCompleted: false } running)
        {
            return running;
        }

        var task = Task.Run(async () =>
        {
            try
            {
                return await LoadAsync(CancellationToken.None);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                LogFailed(exception);
                return _snapshot ?? Empty;
            }
        });
        Volatile.Write(ref _loading, task);
        return task;
    }

    private async Task<Snapshot> LoadAsync(CancellationToken cancellationToken)
    {
        var at = clock.GetUtcNow();
        var generation = Volatile.Read(ref _generation);
        await using var scope = scopes.CreateAsyncScope();
        var rows = await scope.ServiceProvider.GetRequiredService<CoworkeeDbContext>().Set<AlertRule>().IgnoreQueryFilters().AsNoTracking()
            .Where(r => r.IsActive && r.Condition == AlertCondition.Changed && r.DateField != null)
            .Select(r => new Watch(r.TenantId, r.Id, r.EntitySet, r.DateField!))
            .ToListAsync(cancellationToken);
        var snapshot = new Snapshot(at, rows);
        if (generation == Volatile.Read(ref _generation))
        {
            // a read that started before a rule was saved here would bring the old rules back
            _snapshot = snapshot;
        }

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

/// <summary>Reads the watched fields when the app starts, so the first saves need not wait for them.</summary>
internal sealed class AlertWatchesWarmup(AlertWatches watches) : Microsoft.Extensions.Hosting.IHostedService
{
    public Task StartAsync(CancellationToken cancellationToken)
    {
        watches.Warm();
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
