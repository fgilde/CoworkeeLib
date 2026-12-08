using Coworkee.Application.Privacy;
using Coworkee.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Coworkee.Realtime.Status;

/// <summary>The status a user chose, with its text and end.</summary>
internal sealed class UserStatusPersonalData(CoworkeeDbContext db) : IPersonalDataContributor
{
    public string Section => "status";

    public async Task<object?> ExportAsync(PersonalDataSubject subject, CancellationToken cancellationToken) =>
        await db.Set<UserStatus>().IgnoreQueryFilters().AsNoTracking().Where(s => s.UserId == subject.UserId)
            .Select(s => new { s.Key, s.Text, s.Until, s.Away }).SingleOrDefaultAsync(cancellationToken);

    public Task EraseAsync(PersonalDataSubject subject, CancellationToken cancellationToken) =>
        db.Set<UserStatus>().IgnoreQueryFilters().Where(s => s.UserId == subject.UserId).ExecuteDeleteAsync(cancellationToken);
}
