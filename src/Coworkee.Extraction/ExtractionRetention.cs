using Coworkee.Application.Retention;
using Coworkee.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Coworkee.Extraction;

/// <summary>Finished extractions older than the retention, with their corrections; kept unless an administrator sets days (or <see cref="DocumentExtractionOptions.KeepDays"/>).</summary>
internal sealed class ExtractionRetention(CoworkeeDbContext db, IOptions<DocumentExtractionOptions> options) : IRetentionTarget
{
    public string Key => "document-extractions";

    public string Title => "Document extractions";

    public string? Description => "Data extracted from documents, with its corrections.";

    public int? DefaultDays => options.Value.KeepDays > 0 ? options.Value.KeepDays : null;

    public Task<long> CountAsync(DateTimeOffset before, CancellationToken cancellationToken) => Older(before).LongCountAsync(cancellationToken);

    public Task<long> DeleteAsync(DateTimeOffset before, CancellationToken cancellationToken) =>
        Older(before).OrderBy(e => e.FinishedAt).ExecuteDeleteInBatchesAsync(cancellationToken);

    private IQueryable<StoredExtraction> Older(DateTimeOffset before) =>
        db.Set<StoredExtraction>().IgnoreQueryFilters().Where(e => e.FinishedAt != null && e.FinishedAt < before);
}
