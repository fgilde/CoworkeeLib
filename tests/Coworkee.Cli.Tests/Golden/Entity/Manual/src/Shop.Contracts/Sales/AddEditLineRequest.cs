namespace Shop.Contracts.Sales;

public sealed class AddEditLineRequest
{
    public string Product { get; set; } = string.Empty;

    public Guid? OrderId { get; set; }
}
