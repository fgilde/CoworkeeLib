namespace Shop.Contracts.Sales;

public sealed class AddEditOrderRequest
{
    public string Number { get; set; } = string.Empty;

    public Guid CustomerId { get; set; }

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
}
