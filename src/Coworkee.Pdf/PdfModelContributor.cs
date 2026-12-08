using Coworkee.Contracts.Pdf;
using Coworkee.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Coworkee.Pdf;

internal sealed class PdfModelContributor : IModelContributor
{
    public void Apply(ModelBuilder modelBuilder) => modelBuilder.Entity<PdfTemplate>(template =>
    {
        template.ToTable("PdfTemplates", "cw");
        template.Ignore(t => t.Page);
        template.Ignore(t => t.RealtimeSignals);
        template.Property(t => t.Key).HasMaxLength(SavePdfTemplateRequest.KeyLength);
        template.Property(t => t.DisplayName).HasMaxLength(SavePdfTemplateRequest.DisplayNameLength);
        template.Property(t => t.Kind).HasConversion<string>().HasMaxLength(20);
        template.Property(t => t.EntitySet).HasMaxLength(SavePdfTemplateRequest.EntitySetLength);
        template.Property(t => t.Body).HasMaxLength(SavePdfTemplateRequest.BodyLength);
        template.Property(t => t.Header).HasMaxLength(SavePdfTemplateRequest.HeaderLength);
        template.Property(t => t.Footer).HasMaxLength(SavePdfTemplateRequest.HeaderLength);
        template.Property(t => t.Paper).HasConversion<string>().HasMaxLength(20);
        template.Property(t => t.SampleData).HasMaxLength(SavePdfTemplateRequest.SampleDataLength);
        template.HasIndex(t => new { t.TenantId, t.Key }).IsUnique();
    });
}
