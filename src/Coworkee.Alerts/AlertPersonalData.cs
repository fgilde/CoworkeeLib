using Coworkee.Application.Privacy;
using Coworkee.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Coworkee.Alerts;

/// <summary>
/// The rules the user saved last and the alerts he acknowledged. Rules belong to the tenant, so erasing keeps them, switched off (they were read with his
/// permissions, which are gone) and without him among the recipients; saving one again makes the saving person its owner. Acknowledgements keep the
/// tombstone id.
/// </summary>
internal sealed class AlertPersonalData(CoworkeeDbContext db) : IPersonalDataContributor
{
    public string Section => "alerts";

    public async Task<object?> ExportAsync(PersonalDataSubject subject, CancellationToken cancellationToken)
    {
        var rules = await db.Set<AlertRule>().IgnoreQueryFilters().AsNoTracking().Where(r => r.OwnerId == subject.UserId).OrderBy(r => r.CreatedAt)
            .Select(r => new { r.Name, r.EntitySet, r.IsActive, r.CreatedAt, r.ModifiedAt }).ToListAsync(cancellationToken);
        var recipientOf = (await db.Set<AlertRule>().IgnoreQueryFilters().AsNoTracking().ToListAsync(cancellationToken))
            .Where(r => r.RecipientUserIds.Contains(subject.UserId)).Select(r => r.Name).ToList();
        var acknowledged = await db.Set<AlertOccurrence>().IgnoreQueryFilters().AsNoTracking().Where(o => o.AcknowledgedBy == subject.UserId)
            .OrderBy(o => o.AcknowledgedAt).Select(o => new { o.EntitySet, o.EntityId, o.AcknowledgedAt }).ToListAsync(cancellationToken);
        return new { rules, recipientOf, acknowledged };
    }

    public async Task EraseAsync(PersonalDataSubject subject, CancellationToken cancellationToken)
    {
        // ponytail: every rule is loaded to find him among the recipients (a JSON list); rules are few per tenant
        foreach (var rule in await db.Set<AlertRule>().IgnoreQueryFilters().ToListAsync(cancellationToken))
        {
            if (rule.OwnerId == subject.UserId)
            {
                (rule.OwnerId, rule.IsActive) = (PersonalDataSubject.ErasedUserId, false);
            }

            if (rule.RecipientUserIds.Contains(subject.UserId))
            {
                rule.RecipientUserIds = [.. rule.RecipientUserIds.Where(id => id != subject.UserId)];
            }
        }

        await db.Set<AlertOccurrence>().IgnoreQueryFilters().Where(o => o.AcknowledgedBy == subject.UserId)
            .ExecuteUpdateAsync(o => o.SetProperty(x => x.AcknowledgedBy, PersonalDataSubject.ErasedUserId), cancellationToken);
    }
}
