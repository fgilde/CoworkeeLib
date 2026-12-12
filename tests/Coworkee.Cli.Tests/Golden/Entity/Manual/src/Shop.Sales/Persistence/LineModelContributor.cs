using Coworkee.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Shop.Sales.Domain;

namespace Shop.Sales.Persistence;

internal sealed class LineModelContributor : IModelContributor
{
    public void Apply(ModelBuilder modelBuilder) => modelBuilder.Entity<Line>(entity =>
    {
        entity.ToTable("Lines", "app");
        entity.Property(e => e.Product).HasMaxLength(100);
        entity.HasOne(e => e.Order).WithMany(t => t.Lines).HasForeignKey(e => e.OrderId).OnDelete(DeleteBehavior.Restrict);
    });
}
