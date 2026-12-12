using Coworkee.Domain;
using Shop.Contracts;
using Shop.Contracts.Sales;
using Shop.Crm.Domain;

namespace Shop.Sales.Domain;

[Realtime(SalesPermissions.Orders.View)]
[ClientEntity]
public sealed class Order : AuditedEntity, IMultiTenant
{
    public string Number { get; set; } = string.Empty;

    [Nextended.Core.Facets.ProvideFacet(Label = "Customer", ValuePath = "CustomerId", LabelPath = "it.Customer.Name", ValueType = typeof(Guid))]
    public Guid CustomerId { get; set; }

    public Customer? Customer { get; set; }

    [Nextended.Core.Facets.ProvideFacet(Label = "Status")]
    public OrderStatus Status { get; set; } = OrderStatus.Open;

    public decimal Total { get; set; }

    public decimal? Weight { get; set; }

    public int? Count { get; set; }

    public DateOnly? Due { get; set; }

    public TimeOnly? Pickup { get; set; }

    public DateTimeOffset? ShippedAt { get; set; }

    public string Contact { get; set; } = string.Empty;

    public string? Mail { get; set; }

    public string? Site { get; set; }

    public string? Note { get; set; }

    public bool Gift { get; set; }

    public bool? Express { get; set; }

    public string? Code { get; set; }

    public string? Tag { get; set; }

    public List<Line> Lines { get; set; } = [];

    public Guid TenantId { get; set; }
}
