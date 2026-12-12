namespace Shop.Contracts.Sales;

public sealed record TicketDto(Guid Id, string Title, string? Status);
