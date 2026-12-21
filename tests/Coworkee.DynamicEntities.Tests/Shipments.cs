using Coworkee.Application.Authorization;
using Coworkee.Domain;
using Coworkee.Infrastructure.Persistence;
using Coworkee.OData;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Coworkee.DynamicEntities.Tests;

/// <summary>
/// A compiled aggregate like a shipment of a forwarding app: two references to ports, a collection of containers that has no set of its own, an
/// enum, tags shared by many shipments (many-to-many, a join table without a class). Ports are a set of their own with a permission and a row filter
/// (a port with the code <see cref="HiddenPort"/> is no one's to see); tags too (the tag <see cref="HiddenTag"/>).
/// </summary>
public static class Shipments
{
    public const string View = "Shipments.View";

    public const string PortsView = "Ports.View";

    public const string HiddenPort = "XXSEC";

    public const string HiddenTag = "secret";

    public static void Add(IServiceCollection services)
    {
        services.AddSingleton<IModelContributor, ShipmentModel>();
        services.AddSingleton<IPermissionDefinitionContributor, ShipmentPermissions>();
        services.AddODataEntity<Shipment>("Shipments", View);
        services.AddODataEntity<Port>("Ports", PortsView);
        services.AddScoped<IODataEntityFilter<Port>, PortRowFilter>();
        services.AddODataEntity<ShipmentTag>("ShipmentTags", View);
        services.AddScoped<IODataEntityFilter<ShipmentTag>, TagRowFilter>();
    }

    private sealed class ShipmentModel : IModelContributor
    {
        public void Apply(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<Port>(port => port.ToTable("Ports"));
            modelBuilder.Entity<Shipment>(shipment =>
            {
                shipment.ToTable("Shipments");
                shipment.HasOne(s => s.PortOfLoading).WithMany().HasForeignKey(s => s.PortOfLoadingId).OnDelete(DeleteBehavior.Restrict);
                shipment.HasOne(s => s.PortOfDischarge).WithMany().HasForeignKey(s => s.PortOfDischargeId).OnDelete(DeleteBehavior.Restrict);
                shipment.HasMany(s => s.Containers).WithOne().HasForeignKey(c => c.ShipmentId);
                shipment.Property(s => s.Mode).HasConversion<string>().HasMaxLength(10);
                shipment.HasMany(s => s.Tags).WithMany().UsingEntity("ShipmentTagLinks");
            });
            modelBuilder.Entity<ShipmentTag>(tag => tag.ToTable("ShipmentTags"));
            modelBuilder.Entity<ShipmentContainer>(container =>
            {
                container.ToTable("ShipmentContainers");
                container.Property(c => c.Weight).HasPrecision(18, 2);
            });
        }
    }

    private sealed class ShipmentPermissions : IPermissionDefinitionContributor
    {
        public void Define(PermissionDefinitionContext context) =>
            context.Group("Shipments", "Shipments").Add(View, "View shipments").Add(PortsView, "View ports");
    }

    private sealed class PortRowFilter : IODataEntityFilter<Port>
    {
        public Task<IQueryable<Port>> ApplyAsync(IQueryable<Port> query, CancellationToken cancellationToken) => Task.FromResult(query.Where(p => p.UnLoCode != HiddenPort));
    }

    private sealed class TagRowFilter : IODataEntityFilter<ShipmentTag>
    {
        public Task<IQueryable<ShipmentTag>> ApplyAsync(IQueryable<ShipmentTag> query, CancellationToken cancellationToken) => Task.FromResult(query.Where(t => t.Name != HiddenTag));
    }
}

public enum ShipmentMode
{
    Sea,
    Air,
    Road,
}

public sealed class Port : Entity, IMultiTenant
{
    public Guid TenantId { get; set; }

    public required string UnLoCode { get; set; }

    public required string Name { get; set; }
}

public sealed class Shipment : Entity, IMultiTenant
{
    public Guid TenantId { get; set; }

    public required string Number { get; set; }

    public ShipmentMode Mode { get; set; }

    public Guid? PortOfLoadingId { get; set; }

    public Port? PortOfLoading { get; set; }

    public Guid? PortOfDischargeId { get; set; }

    public Port? PortOfDischarge { get; set; }

    public List<ShipmentContainer> Containers { get; set; } = [];

    public List<ShipmentTag> Tags { get; set; } = [];
}

/// <summary>Shared by many shipments (many-to-many): a set of its own.</summary>
public sealed class ShipmentTag : Entity, IMultiTenant
{
    public Guid TenantId { get; set; }

    public required string Name { get; set; }

    public int Priority { get; set; }
}

/// <summary>Part of its shipment: no set of its own.</summary>
public sealed class ShipmentContainer : Entity
{
    public Guid ShipmentId { get; set; }

    public required string Number { get; set; }

    public decimal Weight { get; set; }
}
