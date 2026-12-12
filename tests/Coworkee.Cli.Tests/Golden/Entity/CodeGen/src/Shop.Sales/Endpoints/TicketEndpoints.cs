using Coworkee.Application.Messaging;
using Coworkee.AspNetCore.Http;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Shop.Sales.Features.Tickets;
using Shop.Contracts;
using Shop.Contracts.Sales;

namespace Shop.Sales.Endpoints;

internal static class TicketEndpoints
{
    public static void MapTicketEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapCoworkeeApi("/api/v1/tickets").WithTags("Tickets").RequireAuthorization();
        group.MapPost("/", (AddEditTicketRequest body, IDispatcher d, CancellationToken ct) => d.SendAsync(new AddEditTicketCommand(null, body), ct).ToHttpResult());
        group.MapPut("/{id:guid}", (Guid id, AddEditTicketRequest body, IDispatcher d, CancellationToken ct) => d.SendAsync(new AddEditTicketCommand(id, body), ct).ToHttpResult());
        group.MapPost("/delete", (IdsRequest body, IDispatcher d, CancellationToken ct) => d.SendAsync(new DeleteTicketsCommand(body.Ids), ct).ToHttpResult());
    }
}
