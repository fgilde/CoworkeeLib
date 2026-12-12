using Coworkee.Application.Messaging;
using Coworkee.AspNetCore.Http;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Shop.Sales.Features.Orders;
using Shop.Contracts;
using Shop.Contracts.Sales;

namespace Shop.Sales.Endpoints;

internal static class OrderEndpoints
{
    public static void MapOrderEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapCoworkeeApi("/api/v1/orders").WithTags("Orders").RequireAuthorization();
        group.MapPost("/", (AddEditOrderRequest body, IDispatcher d, CancellationToken ct) => d.SendAsync(new AddEditOrderCommand(null, body), ct).ToHttpResult());
        group.MapPut("/{id:guid}", (Guid id, AddEditOrderRequest body, IDispatcher d, CancellationToken ct) => d.SendAsync(new AddEditOrderCommand(id, body), ct).ToHttpResult());
        group.MapPost("/delete", (IdsRequest body, IDispatcher d, CancellationToken ct) => d.SendAsync(new DeleteOrdersCommand(body.Ids), ct).ToHttpResult());
    }
}
