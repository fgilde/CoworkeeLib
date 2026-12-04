using Coworkee.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Coworkee.ExtendedAttributes;

internal sealed class ExtendedAttributeModelContributor : IModelContributor
{
    public void Apply(ModelBuilder modelBuilder) =>
        modelBuilder.Entity<ExtendedAttribute>(attribute =>
        {
            attribute.ToTable("ExtendedAttributes", "cw");
            attribute.Property(a => a.EntityType).HasMaxLength(100);
            attribute.Property(a => a.Key).HasMaxLength(100);
            attribute.Property(a => a.Group).HasMaxLength(100);
            attribute.Property(a => a.Description).HasMaxLength(500);
            attribute.Property(a => a.ExternalId).HasMaxLength(200);
            // without it SQL Server keeps decimal(18,2) and cuts every value to two places
            attribute.Property(a => a.Decimal).HasPrecision(38, 18);
            attribute.Property(a => a.Type).HasConversion<string>().HasMaxLength(20);
            attribute.HasIndex(a => new { a.TenantId, a.EntityType, a.EntityId, a.Key }).IsUnique();
        });
}
