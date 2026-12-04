using Coworkee.Application.Retention;
using Coworkee.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Coworkee.Alerts;

/// <summary>Cleared alerts older than the retention; open ones always stay. Without the Retention module the history is kept.</summary>
internal sealed class AlertHistoryRetention(CoworkeeDbContext db, IOptions<AlertOptions> options) : IRetentionTarget
{
    public string Key => "alert-history";

    public string Title => "Alert history";

    public string? Description => "Alerts that ended; open alerts stay.";

    public int? DefaultDays => options.Value.HistoryDays > 0 ? options.Value.HistoryDays : null;

    public Task<long> CountAsync(DateTimeOffset before, CancellationToken cancellationToken) => Older(before).LongCountAsync(cancellationToken);

    public Task<long> DeleteAsync(DateTimeOffset before, CancellationToken cancellationToken) =>
        Older(before).OrderBy(o => o.ClearedAt).ExecuteDeleteInBatchesAsync(cancellationToken);

    private IQueryable<AlertOccurrence> Older(DateTimeOffset before) => db.Set<AlertOccurrence>().IgnoreQueryFilters().Where(o => o.ClearedAt != null && o.ClearedAt < before);
}
