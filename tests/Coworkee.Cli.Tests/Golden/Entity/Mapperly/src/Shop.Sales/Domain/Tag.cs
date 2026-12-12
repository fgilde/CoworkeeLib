using Coworkee.Domain;
using Shop.Contracts.Sales;

namespace Shop.Sales.Domain;

[Realtime(SalesPermissions.Tags.View)]
public sealed class Tag : AuditedEntity, IMultiTenant
{
    public int? Weight { get; set; }

    public Guid TenantId { get; set; }
}
