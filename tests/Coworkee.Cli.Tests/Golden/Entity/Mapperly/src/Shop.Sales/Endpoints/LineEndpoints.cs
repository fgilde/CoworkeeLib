using Coworkee.Application.Messaging;
using Coworkee.AspNetCore.Http;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Shop.Sales.Features.Lines;
using Shop.Contracts;
using Shop.Contracts.Sales;

namespace Shop.Sales.Endpoints;

internal static class LineEndpoints
{
    public static void MapLineEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapCoworkeeApi("/api/v1/lines").WithTags("Lines").RequireAuthorization();
        group.MapPost("/", (AddEditLineRequest body, IDispatcher d, CancellationToken ct) => d.SendAsync(new AddEditLineCommand(null, body), ct).ToHttpResult());
        group.MapPut("/{id:guid}", (Guid id, AddEditLineRequest body, IDispatcher d, CancellationToken ct) => d.SendAsync(new AddEditLineCommand(id, body), ct).ToHttpResult());
        group.MapPost("/delete", (IdsRequest body, IDispatcher d, CancellationToken ct) => d.SendAsync(new DeleteLinesCommand(body.Ids), ct).ToHttpResult());
    }
}
