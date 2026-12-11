using Coworkee.Cms.Domain;
using Coworkee.Contracts.Cms;
using Coworkee.Infrastructure.Auditing;
using Coworkee.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Coworkee.Cms.Persistence;

internal sealed class CmsModelContributor : IModelContributor
{
    public void Apply(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<CmsPage>(page =>
        {
            page.ToTable("CmsPages", "cw");
            page.Property(p => p.Slug).HasMaxLength(SaveCmsPageRequest.SlugLength);
            page.Property(p => p.Title).HasMaxLength(SaveCmsPageRequest.TitleLength);
            page.Property(p => p.Format).HasConversion<string>().HasMaxLength(20);
            // the versions keep the history; the audit trail does not copy whole pages
            page.Property(p => p.Content).HasMaxLength(SaveCmsPageRequest.ContentLength).IsNotAudited();
            page.Property(p => p.RenderedHtml).IsNotAudited();
            page.Property(p => p.Icon).HasMaxLength(SaveCmsPageRequest.IconLength);
            page.Property(p => p.Access).HasConversion<string>().HasMaxLength(20);
            // JSON arrays of at most MaxAllowedIpRanges and MaxAllowedDomains entries (the validator)
            page.PrimitiveCollection(p => p.AllowedIpRanges).ElementType().HasMaxLength(SaveCmsPageRequest.AllowedEntryLength);
            page.PrimitiveCollection(p => p.AllowedDomains).ElementType().HasMaxLength(SaveCmsPageRequest.AllowedEntryLength);
            // two saves in the same instant: the later one fails instead of numbering a second version alike (CmsPageHandlers answers 409)
            page.Property(p => p.Version).IsConcurrencyToken();
            // one JSON column; the versions keep the history (owned collections are not audited)
            page.OwnsMany(p => p.Translations, translations => translations.ToJson());
            // the lists of visible pages read only these (SQLite cannot pick fields out of a JSON collection in a query)
            page.OwnsMany(p => p.TranslatedTitles, titles => titles.ToJson());
            page.HasIndex(p => new { p.TenantId, p.Slug }).IsUnique();
        });

        modelBuilder.Entity<CmsPageVersion>(version =>
        {
            version.ToTable("CmsPageVersions", "cw");
            version.Property(v => v.Title).HasMaxLength(SaveCmsPageRequest.TitleLength);
            version.Property(v => v.Format).HasConversion<string>().HasMaxLength(20);
            version.Property(v => v.Content).HasMaxLength(SaveCmsPageRequest.ContentLength).IsNotAudited();
            version.OwnsMany(v => v.Translations, translations =>
            {
                translations.ToJson();
                translations.Ignore(t => t.RenderedHtml);
            });
            version.HasIndex(v => new { v.PageId, v.Number }).IsUnique();
            version.HasOne<CmsPage>().WithMany().HasForeignKey(v => v.PageId).OnDelete(DeleteBehavior.Cascade);
        });
    }
}
