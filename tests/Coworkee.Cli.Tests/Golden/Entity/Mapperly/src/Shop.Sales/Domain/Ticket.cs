using Coworkee.Domain;
using Shop.Contracts.Sales;

namespace Shop.Sales.Domain;

[Realtime(SalesPermissions.Tickets.View)]
public sealed class Ticket : AuditedEntity, IMultiTenant
{
    public string Title { get; set; } = string.Empty;

    public string? Status { get; set; }

    public Guid TenantId { get; set; }
}
