using Coworkee.AspNetCore.Http;
using Coworkee.Contracts.DynamicEntities;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Coworkee.DynamicEntities.Mappings;

internal static class DynamicMappingEndpoints
{
    /// <summary><c>/api/v1/dynamic-mappings</c>: the mappings, their editor's fields, preview and suggestion, and "view as" and "transfer to".</summary>
    public static void Map(WebApplication app)
    {
        var mappings = app.MapCoworkeeApi("/api/v1/dynamic-mappings").WithTags("Dynamic entities").RequireAuthorization();
        mappings.MapGet("/", async (string? source, DynamicMappings m, CancellationToken ct) => TypedResults.Ok(await m.ListAsync(source, ct)));
        mappings.MapGet("/fields", (string source, string target, DynamicMappings m, CancellationToken ct) => m.FieldsAsync(source, target, ct).ToHttpResult());
        mappings.MapPost("/preview", (DynamicMappingPreviewRequest body, DynamicMappings m, CancellationToken ct) => m.PreviewAsync(body, ct).ToHttpResult());
        mappings.MapPost("/suggest", (DynamicMappingSuggestRequest body, DynamicMappings m, CancellationToken ct) => m.SuggestAsync(body, ct).ToHttpResult());
        mappings.MapGet("/{id:guid}", (Guid id, DynamicMappings m, CancellationToken ct) => m.GetAsync(id, ct).ToHttpResult());
        mappings.MapPost("/", (DynamicMappingRequest body, DynamicMappings m, CancellationToken ct) => m.SaveAsync(null, body, null, ct).ToHttpResult());
        mappings.MapPut("/{id:guid}", (Guid id, uint? concurrencyToken, DynamicMappingRequest body, DynamicMappings m, CancellationToken ct) =>
            m.SaveAsync(id, body, concurrencyToken, ct).ToHttpResult());
        mappings.MapDelete("/{id:guid}", (Guid id, DynamicMappings m, CancellationToken ct) => m.DeleteAsync(id, ct).ToHttpResult());
        mappings.MapPost("/{id:guid}/view", (Guid id, DynamicMappingRecordsRequest body, DynamicMappings m, CancellationToken ct) => m.ViewAsync(id, body.Ids, ct).ToHttpResult());
        mappings.MapPost("/{id:guid}/transfer", (Guid id, DynamicMappingRecordsRequest body, DynamicMappings m, CancellationToken ct) =>
            m.TransferAsync(id, body.Ids, ct).ToHttpResult());
    }
}
