using Coworkee.DynamicEntities.Domain;
using Coworkee.Infrastructure.Persistence;
using Coworkee.Infrastructure.Auditing;
using Microsoft.EntityFrameworkCore;

namespace Coworkee.DynamicEntities.Persistence;

/// <summary>The tables that describe the schemas. The tables of the records (<c>dyn</c>) are not part of the app's model: they are created at publish.</summary>
internal sealed class DynamicEntitiesModelContributor : IModelContributor
{
    public const string Schema = "cw";

    private const int EnumLength = 20;

    public void Apply(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<DynamicSchema>(schema =>
        {
            schema.ToTable("DynamicSchemas", Schema);
            schema.Property(s => s.Key).HasMaxLength(DynamicSchema.KeyLength);
            schema.Property(s => s.EntitySet).HasMaxLength(DynamicSchema.KeyLength);
            schema.Property(s => s.Icon).HasMaxLength(DynamicSchema.IconLength);
            schema.Property(s => s.DisplayTemplate).HasMaxLength(DynamicSchema.DisplayTemplateLength);
            schema.Property(s => s.GroupingStyle).HasConversion<string>().HasMaxLength(EnumLength);
            schema.Property(s => s.PermissionMode).HasConversion<string>().HasMaxLength(EnumLength);
            schema.Property(s => s.Source).HasConversion<string>().HasMaxLength(EnumLength);
            schema.Property(s => s.Feature).HasMaxLength(DynamicSchema.FeatureLength);
            // a draft is saved again and again and is a whole definition each time: the audit trail says that it changed, not the two texts.
            // What a version says stays in the trail in full (it is written once, and a cosmetic change of it has no other history)
            schema.Property(s => s.Draft).IsSensitive();
            // unique for good: a schema is archived, never deleted, so no later schema gets the key of an earlier one, nor what was granted for it
            // (Dynamic.<Key>.* grants) or said about it (audit trail, topics)
            schema.HasIndex(s => s.Key).IsUnique();
            schema.HasIndex(s => s.EntitySet).IsUnique();
        });
        modelBuilder.Entity<DynamicSchemaVersion>(version =>
        {
            version.ToTable("DynamicSchemaVersions", Schema);
            version.Property(v => v.Note).HasMaxLength(DynamicSchemaVersion.NoteLength);
            version.HasIndex(v => new { v.SchemaId, v.Number }).IsUnique();
            version.HasOne<DynamicSchema>().WithMany().HasForeignKey(v => v.SchemaId).OnDelete(DeleteBehavior.Cascade);
        });
        modelBuilder.Entity<DynamicValueList>(list =>
        {
            list.ToTable("DynamicValueLists", Schema);
            list.Property(l => l.Key).HasMaxLength(DynamicValueList.KeyLength);
            list.Property(l => l.Source).HasConversion<string>().HasMaxLength(EnumLength);
            // a key is never given to a second list: properties of old versions still name it
            list.HasIndex(l => l.Key).IsUnique();
        });
        modelBuilder.Entity<DynamicListValue>(value =>
        {
            value.ToTable("DynamicListValues", Schema);
            value.Property(v => v.Label).HasMaxLength(DynamicListValue.LabelLength);
            value.HasIndex(v => new { v.ListId, v.Label }).IsUnique();
            value.HasOne<DynamicValueList>().WithMany().HasForeignKey(v => v.ListId).OnDelete(DeleteBehavior.Cascade);
        });
        modelBuilder.Entity<DynamicConstant>(constant =>
        {
            constant.ToTable("DynamicConstants", Schema);
            constant.Property(c => c.Name).HasMaxLength(DynamicConstant.NameLength);
            constant.Property(c => c.Description).HasMaxLength(DynamicConstant.DescriptionLength);
            constant.HasIndex(c => c.Name).IsUnique();
        });
        modelBuilder.Entity<DynamicMapping>(mapping =>
        {
            mapping.ToTable("DynamicMappings", Schema);
            mapping.Property(m => m.Title).HasMaxLength(DynamicMapping.TitleLength);
            mapping.Property(m => m.SourceSet).HasMaxLength(DynamicMapping.SetLength);
            mapping.Property(m => m.TargetSet).HasMaxLength(DynamicMapping.SetLength);
            mapping.Property(m => m.KeyTarget).HasMaxLength(DynamicMapping.SetLength);
            mapping.HasIndex(m => m.SourceSet);
        });
        modelBuilder.Entity<DynamicEntityState>(state =>
        {
            state.ToTable("DynamicEntityStates", Schema);
            state.Property(s => s.Id).ValueGeneratedNever();
        });
        modelBuilder.Entity<DynamicImportDocument>(document =>
        {
            document.ToTable("DynamicImportDocuments", Schema);
            document.Property(d => d.SchemaKey).HasMaxLength(DynamicSchema.KeyLength);
            document.Property(d => d.FileName).HasMaxLength(DynamicImportDocument.FileNameLength);
            document.Property(d => d.ContentType).HasMaxLength(DynamicImportDocument.ContentTypeLength);
            document.Property(d => d.Content).IsSensitive();
            document.HasIndex(d => new { d.TenantId, d.UserId, d.CreatedAt });
        });
        modelBuilder.Entity<DynamicReferenceImage>(image =>
        {
            image.ToTable("DynamicReferenceImages", Schema);
            image.Property(i => i.SchemaKey).HasMaxLength(DynamicSchema.KeyLength);
            image.Property(i => i.FileName).HasMaxLength(DynamicImportDocument.FileNameLength);
            image.Property(i => i.ContentType).HasMaxLength(DynamicImportDocument.ContentTypeLength);
            image.Property(i => i.Hint).HasMaxLength(DynamicReferenceImage.HintLength);
            image.Property(i => i.Content).IsSensitive();
            image.HasIndex(i => new { i.SchemaKey, i.PropertyId });
        });
        modelBuilder.Entity<DynamicSchemaJob>(job =>
        {
            job.ToTable("DynamicSchemaJobs", Schema);
            job.Property(j => j.Kind).HasConversion<string>().HasMaxLength(EnumLength);
            job.Property(j => j.SchemaKey).HasMaxLength(DynamicSchema.KeyLength);
            // a job that changed meanwhile is not overwritten
            job.Property(j => j.Status).HasConversion<string>().HasMaxLength(EnumLength).IsConcurrencyToken();
            job.Property(j => j.Message).HasMaxLength(DynamicSchemaJob.MessageLength);
            job.HasIndex(j => new { j.UserId, j.CreatedAt });
            job.HasIndex(j => new { j.SchemaKey, j.Status });
        });
    }
}
