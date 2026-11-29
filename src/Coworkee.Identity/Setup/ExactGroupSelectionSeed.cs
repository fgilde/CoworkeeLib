using Nextended.Core.Attributes;
using Coworkee.Application.Setup;
using Coworkee.Identity.Domain;
using Coworkee.Identity.Groups;
using Coworkee.Infrastructure.Persistence;
using Coworkee.OData.Transfer;
using Microsoft.EntityFrameworkCore;

namespace Coworkee.Identity.Setup;

/// <summary>
/// Converts the group selections and export schedules written when a selected group implied its sub-groups: each gets the sub-groups as rows of its own and is marked exact,
/// so nobody's data changes with the exact meaning. Runs once per row (the flag), later narrowed selections stay as they are.
/// </summary>
[RegisterAs(typeof(ISeedContributor))]
internal sealed class ExactGroupSelectionSeed(CoworkeeDbContext db) : ISeedContributor
{
    public async Task SeedAsync(SeedContext context, CancellationToken cancellationToken)
    {
        var tenantId = context.TenantId;
        var selections = await db.Set<GroupSelection>().Where(s => !s.Exact && db.Set<UserGroup>().IgnoreQueryFilters().Any(g => g.Id == s.GroupId && g.TenantId == tenantId)).ToListAsync(cancellationToken);
        var schedules = await db.Set<ExportSchedule>().IgnoreQueryFilters().Where(s => s.TenantId == tenantId && !s.GroupsExact).ToListAsync(cancellationToken);
        if (selections.Count == 0 && schedules.Count == 0)
        {
            return;
        }

        var groups = await db.Set<UserGroup>().IgnoreQueryFilters().AsNoTracking().Where(g => g.TenantId == tenantId && g.Code != null).Select(g => new { g.Id, Code = g.Code! }).ToListAsync(cancellationToken);
        var codes = groups.ToDictionary(g => g.Id, g => g.Code);
        // every stored row of these users, the exact ones too: a sub-group stored exact already must not be added a second time
        var users = selections.Select(s => s.UserId).Distinct().ToList();
        var stored = (await db.Set<GroupSelection>().Where(s => users.Contains(s.UserId)).Select(s => new { s.UserId, s.GroupId }).ToListAsync(cancellationToken))
            .ToLookup(s => s.UserId, s => s.GroupId);

        // through the change tracker: the realtime signal fires
        foreach (var user in selections.GroupBy(s => s.UserId))
        {
            var have = user.Select(s => s.GroupId).ToHashSet();
            foreach (var id in Expand(have, codes, groups.Select(g => (g.Id, g.Code))).Except(stored[user.Key]))
            {
                db.Add(new GroupSelection { UserId = user.Key, GroupId = id, Exact = true });
            }

            foreach (var row in user)
            {
                row.Exact = true;
            }
        }

        foreach (var schedule in schedules)
        {
            schedule.Groups = [.. Expand(schedule.Groups, codes, groups.Select(g => (g.Id, g.Code)))];
            schedule.GroupsExact = true;
        }
    }

    // the groups themselves and every group of the tenant below them (code "<code>." prefix); ids that no longer exist stay as they are
    private static IEnumerable<Guid> Expand(IEnumerable<Guid> ids, Dictionary<Guid, string> codes, IEnumerable<(Guid Id, string Code)> all)
    {
        var rootCodes = ids.Where(codes.ContainsKey).Select(id => codes[id]).ToHashSet(StringComparer.Ordinal);
        // a look-up per level of a group's code, linear in the groups
        return ids.Concat(all.Where(g => GroupCodes.Prefixes(g.Code).Any(rootCodes.Contains)).Select(g => g.Id)).Distinct();
    }
}
