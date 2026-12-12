using Coworkee.Application.Messaging;
using Coworkee.AspNetCore.Http;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Shop.Sales.Features.Tags;
using Shop.Contracts;
using Shop.Contracts.Sales;

namespace Shop.Sales.Endpoints;

internal static class TagEndpoints
{
    public static void MapTagEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapCoworkeeApi("/api/v1/tags").WithTags("Tags").RequireAuthorization();
        group.MapPost("/", (AddEditTagRequest body, IDispatcher d, CancellationToken ct) => d.SendAsync(new AddEditTagCommand(null, body), ct).ToHttpResult());
        group.MapPut("/{id:guid}", (Guid id, AddEditTagRequest body, IDispatcher d, CancellationToken ct) => d.SendAsync(new AddEditTagCommand(id, body), ct).ToHttpResult());
        group.MapPost("/delete", (IdsRequest body, IDispatcher d, CancellationToken ct) => d.SendAsync(new DeleteTagsCommand(body.Ids), ct).ToHttpResult());
    }
}
