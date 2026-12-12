using Coworkee.Domain;
using Shop.Contracts.Sales;

namespace Shop.Sales.Domain;

[Realtime(SalesPermissions.Lines.View)]
public sealed class Line : AuditedEntity, IMultiTenant
{
    public string Product { get; set; } = string.Empty;

    public Guid? OrderId { get; set; }

    public Order? Order { get; set; }

    public Guid TenantId { get; set; }
}
