using Coworkee.Application.Privacy;
using Coworkee.DynamicEntities.Domain;
using Coworkee.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Coworkee.DynamicEntities;

/// <summary>
/// The versions the user published, the jobs he started and the documents he uploaded for an import. Versions belong to the installation, so
/// erasing keeps them with the tombstone id as publisher; his jobs and waiting documents are deleted.
/// </summary>
internal sealed class DynamicEntitiesPersonalData(CoworkeeDbContext db) : IPersonalDataContributor
{
    public string Section => "dynamicEntities";

    public async Task<object?> ExportAsync(PersonalDataSubject subject, CancellationToken cancellationToken)
    {
        var userId = (Guid?)subject.UserId;
        return new
        {
            published = await (from version in db.Set<DynamicSchemaVersion>().AsNoTracking()
                               join schema in db.Set<DynamicSchema>().AsNoTracking() on version.SchemaId equals schema.Id
                               where version.PublishedBy == userId
                               orderby version.PublishedAt
                               select new { schema.Key, version.Number, version.PublishedAt, version.Note }).ToListAsync(cancellationToken),
            jobs = await Jobs(subject.UserId).AsNoTracking().OrderBy(j => j.CreatedAt)
                .Select(j => new { j.Kind, j.SchemaKey, j.Status, j.Total, j.Processed, j.Failed, j.Message, j.CreatedAt, j.FinishedAt })
                .ToListAsync(cancellationToken),
            importDocuments = await Documents(subject.UserId).AsNoTracking().OrderBy(d => d.CreatedAt)
                .Select(d => new { d.SchemaKey, d.FileName, d.ContentType, d.CreatedAt })
                .ToListAsync(cancellationToken),
        };
    }

    public async Task EraseAsync(PersonalDataSubject subject, CancellationToken cancellationToken)
    {
        var userId = (Guid?)subject.UserId;
        await db.Set<DynamicSchemaVersion>().Where(v => v.PublishedBy == userId)
            .ExecuteUpdateAsync(v => v.SetProperty(x => x.PublishedBy, PersonalDataSubject.ErasedUserId), cancellationToken);
        await Jobs(subject.UserId).ExecuteDeleteAsync(cancellationToken);
        await Documents(subject.UserId).ExecuteDeleteAsync(cancellationToken);
    }

    // every tenant's: erasure removes the user, not a tenant's view of him
    private IQueryable<DynamicImportDocument> Documents(Guid userId) => db.Set<DynamicImportDocument>().IgnoreQueryFilters().Where(d => d.UserId == userId);

    private IQueryable<DynamicSchemaJob> Jobs(Guid userId) => db.Set<DynamicSchemaJob>().Where(j => j.UserId == userId);
}
