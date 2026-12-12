using Coworkee.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Shop.Sales.Domain;

namespace Shop.Sales.Persistence;

internal sealed class TicketModelContributor : IModelContributor
{
    public void Apply(ModelBuilder modelBuilder) => modelBuilder.Entity<Ticket>(entity =>
    {
        entity.ToTable("Tickets", "app");
        entity.Property(e => e.Title).HasMaxLength(200);
        entity.Property(e => e.Status).HasMaxLength(50);
    });
}
