using Coworkee.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Shop.Sales.Domain;

namespace Shop.Sales.Persistence;

internal sealed class OrderModelContributor : IModelContributor
{
    public void Apply(ModelBuilder modelBuilder) => modelBuilder.Entity<Order>(entity =>
    {
        entity.ToTable("Orders", "app");
        entity.Property(e => e.Number).HasMaxLength(50);
        entity.HasIndex(e => new { e.TenantId, e.Number }).IsUnique();
        entity.HasOne(e => e.Customer).WithMany().HasForeignKey(e => e.CustomerId).OnDelete(DeleteBehavior.Cascade);
        entity.Property(e => e.Total).HasPrecision(18, 2);
        entity.Property(e => e.Weight).HasPrecision(12, 3);
        entity.Property(e => e.Contact).HasMaxLength(256);
        entity.Property(e => e.Mail).HasMaxLength(256);
        entity.Property(e => e.Site).HasMaxLength(2000);
        entity.Property(e => e.Code).HasMaxLength(10);
        entity.HasIndex(e => new { e.TenantId, e.Code }).IsUnique();
    });
}
