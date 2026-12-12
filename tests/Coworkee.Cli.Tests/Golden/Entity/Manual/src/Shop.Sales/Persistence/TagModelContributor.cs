using Coworkee.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Shop.Sales.Domain;

namespace Shop.Sales.Persistence;

internal sealed class TagModelContributor : IModelContributor
{
    public void Apply(ModelBuilder modelBuilder) => modelBuilder.Entity<Tag>(entity =>
    {
        entity.ToTable("Tags", "app");
    });
}
