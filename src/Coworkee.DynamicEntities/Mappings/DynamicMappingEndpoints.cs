using Coworkee.Application.Messaging;
using Coworkee.AspNetCore.Http;
using Coworkee.Contracts.DynamicEntities;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Coworkee.DynamicEntities.Mappings;

internal static class DynamicMappingEndpoints
{
    /// <summary><c>/api/v1/dynamic-mappings</c>: the mappings, their editor's fields, preview and suggestion, and "view as" and "transfer to"; each one a request (<see cref="MappingHandlers"/>).</summary>
    public static void Map(WebApplication app)
    {
        var mappings = app.MapCoworkeeApi("/api/v1/dynamic-mappings").WithTags("Dynamic entities").RequireAuthorization();
        mappings.MapGet("/", (string? source, IDispatcher d, CancellationToken ct) => d.SendAsync(new ListDynamicMappingsQuery(source), ct).ToHttpResult());
        mappings.MapGet("/fields", (string source, string target, IDispatcher d, CancellationToken ct) => d.SendAsync(new GetDynamicMappingFieldsQuery(source, target), ct).ToHttpResult());
        mappings.MapPost("/preview", (DynamicMappingPreviewRequest body, IDispatcher d, CancellationToken ct) => d.SendAsync(new PreviewDynamicMappingQuery(body), ct).ToHttpResult());
        mappings.MapPost("/suggest", (DynamicMappingSuggestRequest body, IDispatcher d, CancellationToken ct) => d.SendAsync(new SuggestDynamicMappingRulesQuery(body), ct).ToHttpResult());
        mappings.MapGet("/{id:guid}", (Guid id, IDispatcher d, CancellationToken ct) => d.SendAsync(new GetDynamicMappingQuery(id), ct).ToHttpResult());
        mappings.MapPost("/", (DynamicMappingRequest body, IDispatcher d, CancellationToken ct) => d.SendAsync(new SaveDynamicMappingCommand(null, body), ct).ToHttpResult());
        mappings.MapPut("/{id:guid}", (Guid id, uint? concurrencyToken, DynamicMappingRequest body, IDispatcher d, CancellationToken ct) =>
            d.SendAsync(new SaveDynamicMappingCommand(id, body, concurrencyToken), ct).ToHttpResult());
        mappings.MapDelete("/{id:guid}", (Guid id, IDispatcher d, CancellationToken ct) => d.SendAsync(new DeleteDynamicMappingCommand(id), ct).ToHttpResult());
        mappings.MapPost("/{id:guid}/view", (Guid id, DynamicMappingRecordsRequest body, IDispatcher d, CancellationToken ct) =>
            d.SendAsync(new ViewDynamicMappingQuery(id, body.Ids), ct).ToHttpResult());
        mappings.MapPost("/{id:guid}/transfer", (Guid id, DynamicMappingRecordsRequest body, IDispatcher d, CancellationToken ct) =>
            d.SendAsync(new TransferDynamicMappingCommand(id, body.Ids), ct).ToHttpResult());
    }
}
