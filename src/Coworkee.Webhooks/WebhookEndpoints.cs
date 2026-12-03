using Coworkee.Infrastructure.Persistence;
using Coworkee.OData.DataFilters;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Coworkee.Webhooks;

/// <summary>
/// The active endpoints of every tenant (their events and filters), for code that must decide without a query of its own: the change sink (which
/// properties of a change the filters need) and the watch listener (which watched sets anyone wants). Read again after <see cref="Fresh"/>, and at once on
/// this instance when an endpoint is saved.
/// </summary>
internal sealed partial class WebhookEndpoints(IServiceScopeFactory scopes, TimeProvider clock, ILogger<WebhookEndpoints> logger)
{
    // ponytail: other instances see a saved endpoint within this; a realtime signal to every instance if that is too late
    public static readonly TimeSpan Fresh = TimeSpan.FromSeconds(15);

    private volatile Snapshot? _snapshot;
    private int _refreshing;

    /// <summary>The endpoints, read again when older than <see cref="Fresh"/>.</summary>
    public async Task<Snapshot> GetAsync(CancellationToken cancellationToken) =>
        _snapshot is { } snapshot && clock.GetUtcNow() - snapshot.At < Fresh ? snapshot : await LoadAsync(cancellationToken);

    /// <summary>
    /// The endpoints as known now, without waiting (inside a save): read once at the first call, afterwards a stale copy is used while a fresh one is read
    /// in the background.
    /// </summary>
    public Snapshot Current
    {
        get
        {
            if (_snapshot is not { } snapshot)
            {
                return Task.Run(() => LoadAsync(CancellationToken.None)).GetAwaiter().GetResult();
            }

            if (clock.GetUtcNow() - snapshot.At >= Fresh)
            {
                Refresh();
            }

            return snapshot;
        }
    }

    /// <summary>An endpoint was saved on this instance: the next use reads them again (the next save of a filtered set already carries its values).</summary>
    public void Changed() => _snapshot = null;

    private void Refresh()
    {
        if (Interlocked.Exchange(ref _refreshing, 1) == 0)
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
    }

    private async Task<Snapshot> LoadAsync(CancellationToken cancellationToken)
    {
        var at = clock.GetUtcNow();
        await using var scope = scopes.CreateAsyncScope();
        var rows = await scope.ServiceProvider.GetRequiredService<CoworkeeDbContext>().Set<WebhookSubscription>().IgnoreQueryFilters().AsNoTracking()
            .Where(s => s.IsActive).Select(s => new { s.TenantId, s.Events, s.Filters }).ToListAsync(cancellationToken);
        var snapshot = new Snapshot(at, [.. rows.Select(r => new Endpoint(r.TenantId, r.Events, r.Filters))]);
        _snapshot = snapshot;
        return snapshot;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The webhook endpoints could not be read again")]
    private partial void LogFailed(Exception exception);

    internal sealed record Endpoint(Guid TenantId, IReadOnlyList<string> Events, IReadOnlyDictionary<string, string> Filters);

    internal sealed record Snapshot(DateTimeOffset At, IReadOnlyList<Endpoint> Endpoints)
    {
        /// <summary>
        /// The own properties of <paramref name="entitySet"/> the filters of the tenant's endpoints name (<c>Brand.Name</c> is a related row, read as it is
        /// when the event leaves); empty when no endpoint filters the set, so a change carries no values.
        /// </summary>
        public IReadOnlySet<string> FilteredProperties(Guid tenantId, string entitySet) =>
            Endpoints.Where(e => e.TenantId == tenantId && e.Filters.TryGetValue(entitySet, out _))
                .SelectMany(e => EntityQueryRules.FieldsOf(e.Filters[entitySet]))
                .Where(field => field.IndexOfAny(['.', '/']) < 0)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
    }
}
