using Coworkee.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Coworkee.Extraction;

internal sealed class ExtractionModelContributor : IModelContributor
{
    public void Apply(ModelBuilder modelBuilder) => modelBuilder.Entity<StoredExtraction>(extraction =>
    {
        extraction.ToTable("Extractions", "cw");
        extraction.Ignore(e => e.DomainEvents);
        extraction.Property(e => e.SourceKind).HasMaxLength(ExtractionLimits.Kind);
        extraction.Property(e => e.SourceId).HasMaxLength(ExtractionLimits.SourceId);
        extraction.Property(e => e.SchemaKey).HasMaxLength(ExtractionLimits.SchemaKey);
        extraction.Property(e => e.Status).HasConversion<string>().HasMaxLength(20);
        extraction.Property(e => e.FileName).HasMaxLength(ExtractionLimits.FileName);
        extraction.Property(e => e.Engine).HasMaxLength(ExtractionLimits.Engine);
        extraction.Property(e => e.Model).HasMaxLength(ExtractionLimits.Model);
        extraction.Property(e => e.Error).HasMaxLength(ExtractionLimits.Error);
        extraction.HasIndex(e => new { e.TenantId, e.SourceKind, e.SourceId, e.SchemaKey }).IsUnique();
        extraction.HasIndex(e => e.FinishedAt);
    });
}
