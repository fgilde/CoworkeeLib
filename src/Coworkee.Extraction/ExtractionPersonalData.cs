using Coworkee.Application.Privacy;
using Coworkee.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Coworkee.Extraction;

/// <summary>The extractions the user reviewed. They belong to the tenant's documents, so erasing keeps them with the tombstone id as reviewer.</summary>
internal sealed class ExtractionPersonalData(CoworkeeDbContext db) : IPersonalDataContributor
{
    public string Section => "extractions";

    public async Task<object?> ExportAsync(PersonalDataSubject subject, CancellationToken cancellationToken) =>
        new
        {
            reviewed = await db.Set<StoredExtraction>().IgnoreQueryFilters().AsNoTracking().Where(e => e.ReviewedBy == subject.UserId).OrderBy(e => e.ReviewedAt)
                .Select(e => new { e.SourceKind, e.SourceId, e.SchemaKey, e.FileName, e.ReviewedAt }).ToListAsync(cancellationToken),
        };

    public Task EraseAsync(PersonalDataSubject subject, CancellationToken cancellationToken) =>
        db.Set<StoredExtraction>().IgnoreQueryFilters().Where(e => e.ReviewedBy == subject.UserId)
            .ExecuteUpdateAsync(e => e.SetProperty(x => x.ReviewedBy, PersonalDataSubject.ErasedUserId), cancellationToken);
}
