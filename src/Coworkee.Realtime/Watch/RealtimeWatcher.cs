using Coworkee.Contracts.Realtime;
using Coworkee.Core.Security;
using Coworkee.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Coworkee.Realtime.Watch;

/// <summary>
/// Looks at each watched set while a connection of this instance follows it ("type:X" or "entity:X:id") and sends what changed as <see cref="RealtimeEventTypes.EntityChanged"/>,
/// like a change made in the app, to the organisations that follow it, and hands the changed rows to the <see cref="IRealtimeWatchListener"/>s that want the set
/// (webhooks); a set nobody follows and no listener wants is not read.
/// </summary>
// shortcut: every instance watches for its own connections, so behind a backplane an organisation followed on two instances hears a change twice (clients
// reload once per burst anyway); one watcher per cluster (a distributed lock) when that matters
internal sealed partial class RealtimeWatcher(
    RealtimeWatches watches, RealtimeConnections connections, IRealtimePublisher publisher, IServiceScopeFactory scopes, ILogger<RealtimeWatcher> logger, TimeProvider? clock = null,
    IEnumerable<IRealtimeWatchListener>? listeners = null)
    : BackgroundService
{
    private static readonly TimeSpan Tick = TimeSpan.FromMilliseconds(100);

    private static readonly TimeSpan Idle = TimeSpan.FromSeconds(1);

    private readonly TimeProvider _clock = clock ?? TimeProvider.System;

    private readonly IRealtimeWatchListener[] _listeners = [.. listeners ?? []];

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!watches.All.Any())
        {
            return;
        }

        using var timer = new PeriodicTimer(Tick, _clock);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            foreach (var state in watches.All.Where(s => s.Due <= _clock.GetUtcNow()))
            {
                await LookAsync(state, stoppingToken);
            }
        }
    }

    internal async Task LookAsync(RealtimeWatches.State state, CancellationToken cancellationToken)
    {
        var name = state.Watch.EntityType.Name;
        var following = state.Enabled ? connections.Following(name) : [];
        var listening = state.Enabled ? await ListeningAsync(state.Watch.EntityType, cancellationToken) : [];
        if (state.Listened && listening.Count == 0)
        {
            // no listener wants the set any more: its place is forgotten, a later one starts from the newest rows
            state.Listened = false;
            state.Kept = null;
            await ForgetAsync(name, cancellationToken);
        }

        if (following.Count == 0 && listening.Count == 0)
        {
            // nobody looks (or the watch is switched off): nothing is read, and the next look starts from the newest rows then (within a second, not an interval)
            state.Watermark = null;
            state.Due = _clock.GetUtcNow() + (state.Watch.Interval < Idle ? state.Watch.Interval : Idle);
            return;
        }

        state.Due = _clock.GetUtcNow() + state.Watch.Interval;

        try
        {
            using var system = CurrentUserScope.Begin(new ImpersonatedUser(null, null));
            await using var scope = scopes.CreateAsyncScope();
            if (listening.Count > 0 && !state.Restored)
            {
                // the first look a listener wants after a start: go on where the instances stopped (a restart or deploy of all of them)
                state.Restored = true;
                state.Watermark ??= await RestoreAsync(scope.ServiceProvider, state, cancellationToken);
            }

            var round = await state.Watch.ReadAsync(scope.ServiceProvider, state.Watermark, listening.Count > 0, cancellationToken);
            state.Polled();
            var primed = state.Watermark is not null;
            state.Watermark = round.Watermark ?? state.Watermark ?? DateTimeOffset.MinValue;
            if (primed)
            {
                await SendAsync(name, round, following, cancellationToken);
                if (round.Many && listening.Count > 0)
                {
                    // the listeners (webhooks) miss these rows: more than a complete look reads
                    LogDropped(name, round.Why);
                }

                foreach (var listener in listening.Where(_ => round.Changes.Count > 0))
                {
                    await listener.ChangedAsync(state.Watch.EntityType, round.Changes, cancellationToken);
                }
            }

            if (listening.Count > 0 && state.Kept != state.Watermark)
            {
                state.Listened = true;
                await KeepAsync(scope.ServiceProvider, name, state.Watermark.Value, cancellationToken);
                state.Kept = state.Watermark;
            }
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            LogFailed(exception, name);
        }
    }

    // the stored place, at most CatchUp back (by the app's clock); none stored, the first look starts from the newest rows as always
    private async Task<DateTimeOffset?> RestoreAsync(IServiceProvider services, RealtimeWatches.State state, CancellationToken cancellationToken)
    {
        var name = state.Watch.EntityType.Name;
        try
        {
            var ticks = await services.GetRequiredService<CoworkeeDbContext>().Set<RealtimeWatchMark>().AsNoTracking()
                .Where(m => m.EntityType == name).Select(m => (long?)m.Watermark).FirstOrDefaultAsync(cancellationToken);
            if (ticks is not { } stored)
            {
                return null;
            }

            var mark = new DateTimeOffset(stored, TimeSpan.Zero);
            var limit = _clock.GetUtcNow() - state.Watch.CatchUp;
            if (mark >= limit)
            {
                return mark;
            }

            LogSkipped(name, mark, limit);
            return limit;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            LogNoMarks(exception, name);
            return null;
        }
    }

    // forward only: several instances keep the place of the same set, a slower one never moves it back
    private async Task KeepAsync(IServiceProvider services, string name, DateTimeOffset watermark, CancellationToken cancellationToken)
    {
        var ticks = watermark.UtcTicks;
        var now = _clock.GetUtcNow();
        try
        {
            var marks = services.GetRequiredService<CoworkeeDbContext>().Set<RealtimeWatchMark>();
            if (await marks.Where(m => m.EntityType == name && m.Watermark < ticks)
                    .ExecuteUpdateAsync(set => set.SetProperty(m => m.Watermark, ticks).SetProperty(m => m.UpdatedAt, now), cancellationToken) > 0
                || await marks.AnyAsync(m => m.EntityType == name, cancellationToken))
            {
                return;
            }

            await using var scope = scopes.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<CoworkeeDbContext>();
            db.Add(new RealtimeWatchMark { EntityType = name, Watermark = ticks, UpdatedAt = now });
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            // another instance stored it first
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            LogNoMarks(exception, name);
        }
    }

    private async Task ForgetAsync(string name, CancellationToken cancellationToken)
    {
        try
        {
            using var system = CurrentUserScope.Begin(new ImpersonatedUser(null, null));
            await using var scope = scopes.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<CoworkeeDbContext>().Set<RealtimeWatchMark>().Where(m => m.EntityType == name).ExecuteDeleteAsync(cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            LogNoMarks(exception, name);
        }
    }

    [LoggerMessage(4, LogLevel.Warning, "{EntityType}: the watch stopped at {Stored:O}; it goes on from {Limit:O} (CatchUp), the rows changed in between reach no listener")]
    private partial void LogSkipped(string entityType, DateTimeOffset stored, DateTimeOffset limit);

    [LoggerMessage(5, LogLevel.Warning, "{EntityType}: the place of the watch could not be read or kept (is the table cw.RealtimeWatchMarks migrated?); a restart starts from the newest rows")]
    private partial void LogNoMarks(Exception exception, string entityType);

    private async Task<List<IRealtimeWatchListener>> ListeningAsync(Type entityType, CancellationToken cancellationToken)
    {
        var wanting = new List<IRealtimeWatchListener>();
        foreach (var listener in _listeners)
        {
            try
            {
                if (await listener.WantsAsync(entityType, cancellationToken))
                {
                    wanting.Add(listener);
                }
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                LogFailed(exception, entityType.Name);
            }
        }

        return wanting;
    }

    private async Task SendAsync(string name, RealtimeWatchRound round, IReadOnlyCollection<(Guid? TenantId, string Topic)> following, CancellationToken cancellationToken)
    {
        var type = RealtimeTopics.Type(name);
        if (round.Many)
        {
            // too many to send one by one: the set as a whole changed
            LogWholeSet(name, round.Why);
            foreach (var tenant in following.Where(f => f.Topic == type).Select(f => f.TenantId).Distinct())
            {
                await publisher.PublishAsync(tenant, type, RealtimeEventTypes.EntityChanged, new EntityChangedPayload(name, string.Empty, EntityChangedPayload.Updated, []), cancellationToken);
            }

            return;
        }

        foreach (var change in round.Changes)
        {
            var payload = new EntityChangedPayload(name, change.Id, change.Action, []);
            var entity = RealtimeTopics.Entity(name, change.Id);
            foreach (var (tenant, topic) in following.Where(f => (f.Topic == type || f.Topic == entity) && (change.TenantId is null || f.TenantId == change.TenantId)))
            {
                await publisher.PublishAsync(tenant, topic, RealtimeEventTypes.EntityChanged, payload, cancellationToken);
            }
        }
    }

    [LoggerMessage(3, LogLevel.Warning, "{EntityType}: the rows of this window reach no listener (webhooks) one by one: {Why}")]
    private partial void LogDropped(string entityType, string? why);

    [LoggerMessage(2, LogLevel.Information, "{EntityType} changed as a whole: {Why}")]
    private partial void LogWholeSet(string entityType, string? why);

    [LoggerMessage(1, LogLevel.Warning, "Watching {EntityType} for changes failed")]
    private partial void LogFailed(Exception exception, string entityType);
}
