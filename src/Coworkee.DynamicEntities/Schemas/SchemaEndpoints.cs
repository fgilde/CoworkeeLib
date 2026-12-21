using Coworkee.Application.Messaging;
using Coworkee.AspNetCore.Http;
using Coworkee.Contracts.DynamicEntities;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Coworkee.DynamicEntities.Schemas;

internal static class SchemaEndpoints
{
    /// <summary>
    /// The schema administration under <c>/api/v1/dynamic-schemas</c>. Every write takes <c>?concurrencyToken=</c>: the
    /// <see cref="DynamicSchemaDto.ConcurrencyToken"/> the caller read; a schema changed since answers 409.
    /// </summary>
    public static void Map(WebApplication app)
    {
        var api = app.MapCoworkeeApi("/api/v1/dynamic-schemas").WithTags("Dynamic entities").RequireAuthorization();
        api.MapGet("/", (IDispatcher d, CancellationToken ct) => d.SendAsync(new ListSchemasQuery(), ct).ToHttpResult());
        api.MapPost("/", (SchemaRequest body, IDispatcher d, CancellationToken ct) => d.SendAsync(new CreateSchemaCommand(body), ct).ToHttpResult());
        api.MapGet("/export", (string[]? keys, IDispatcher d, CancellationToken ct) => d.SendAsync(new ExportSchemasQuery(keys ?? []), ct).ToHttpResult());
        api.MapPost("/import", async (HttpRequest request, IDispatcher d, CancellationToken ct) =>
        {
            // the file as it is: its format is asked before anything of it is read as a schema
            using var reader = new StreamReader(request.Body);
            return await d.SendAsync(new ImportSchemasCommand(await reader.ReadToEndAsync(ct)), ct).ToHttpResult();
        });
        api.MapGet("/jobs", (string? key, IDispatcher d, CancellationToken ct) => d.SendAsync(new ListSchemaJobsQuery(key), ct).ToHttpResult());
        api.MapGet("/jobs/{id:guid}", (Guid id, IDispatcher d, CancellationToken ct) => d.SendAsync(new GetSchemaJobQuery(id), ct).ToHttpResult());
        api.MapGet("/{key}", (string key, IDispatcher d, CancellationToken ct) => d.SendAsync(new GetSchemaQuery(key), ct).ToHttpResult());
        api.MapPut("/{key}", (string key, uint? concurrencyToken, SchemaRequest body, IDispatcher d, CancellationToken ct) =>
            d.SendAsync(new UpdateSchemaCommand(key, body, concurrencyToken), ct).ToHttpResult());
        api.MapPut("/{key}/draft", (string key, uint? concurrencyToken, DynamicSchemaDefinition body, IDispatcher d, CancellationToken ct) =>
            d.SendAsync(new SaveDraftCommand(key, body, concurrencyToken), ct).ToHttpResult());
        api.MapDelete("/{key}/draft", (string key, uint? concurrencyToken, IDispatcher d, CancellationToken ct) =>
            d.SendAsync(new DiscardDraftCommand(key, concurrencyToken), ct).ToHttpResult());
        api.MapGet("/{key}/publish-preview", (string key, IDispatcher d, CancellationToken ct) => d.SendAsync(new PreviewPublishQuery(key), ct).ToHttpResult());
        api.MapPost("/{key}/publish", (string key, uint? concurrencyToken, PublishSchemaRequest? body, IDispatcher d, CancellationToken ct) =>
            d.SendAsync(new PublishSchemaCommand(key, body?.Note, body?.Convert ?? [], concurrencyToken), ct).ToHttpResult());
        api.MapPost("/{key}/archive", (string key, uint? concurrencyToken, IDispatcher d, CancellationToken ct) =>
            d.SendAsync(new ArchiveSchemaCommand(key, concurrencyToken), ct).ToHttpResult());
        api.MapPost("/{key}/restore", (string key, uint? concurrencyToken, IDispatcher d, CancellationToken ct) =>
            d.SendAsync(new RestoreSchemaCommand(key, concurrencyToken), ct).ToHttpResult());
        api.MapGet("/{key}/deletion", (string key, IDispatcher d, CancellationToken ct) => d.SendAsync(new DeleteSchemaPreviewQuery(key), ct).ToHttpResult());
        // the answers are the key of the job: GET /api/v1/dynamic-schemas/jobs/{id} follows it
        api.MapDelete("/{key}", (string key, string? confirm, IDispatcher d, CancellationToken ct) =>
            d.SendAsync(new DeleteSchemaCommand(key, confirm ?? string.Empty), ct).ToHttpResult());
        api.MapPost("/{key}/recompute", (string key, IDispatcher d, CancellationToken ct) => d.SendAsync(new ValueLists.RecomputeSchemaCommand(key), ct).ToHttpResult());
        api.MapGet("/{key}/unused-columns", (string key, IDispatcher d, CancellationToken ct) => d.SendAsync(new UnusedColumnsQuery(key), ct).ToHttpResult());
        api.MapPost("/{key}/unused-columns", (string key, RemoveColumnsRequest body, IDispatcher d, CancellationToken ct) =>
            d.SendAsync(new RemoveColumnsCommand(key, body.ColumnIds), ct).ToHttpResult());
    }
}
