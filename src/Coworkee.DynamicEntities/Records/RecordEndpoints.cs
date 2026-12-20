using System.Text.Json;
using Coworkee.Application.Messaging;
using Coworkee.AspNetCore.Http;
using Coworkee.Contracts.DynamicEntities;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Coworkee.DynamicEntities.Records;

internal static class RecordEndpoints
{
    /// <summary>
    /// The records of a set under <c>/api/v1/dynamic/{set}</c> (the entity set or the key of the schema); the list is the OData set. A save
    /// answers with the record as it is stored, its warnings included. <c>/api/v1/dynamic/lookup/{target}</c>: the records a reference can name.
    /// </summary>
    public static void Map(WebApplication app)
    {
        var api = app.MapCoworkeeApi("/api/v1/dynamic/{set}").WithTags("Dynamic entities").RequireAuthorization();
        api.MapPost("/", async (string set, DynamicRecordRequest body, IDispatcher d, CancellationToken ct) =>
        {
            var created = await d.SendAsync(new CreateDynamicRecordCommand(set, body.Values, body.OwnerId), ct);
            return created.IsSuccess ? await SavedAsync(d, set, created.Value, ct) : created.Error!.ToProblem();
        }).Produces<DynamicRecordDto>();
        // what the formulas give with the values of an open dialog; nothing is saved
        api.MapPost("/compute", (string set, DynamicComputeRequest body, IDispatcher d, CancellationToken ct) => d.SendAsync(new ComputeDynamicRecordQuery(set, body), ct).ToHttpResult());
        api.MapGet("/{id:guid}", (string set, Guid id, IDispatcher d, CancellationToken ct) => d.SendAsync(new GetDynamicRecordQuery(set, id), ct).ToHttpResult());
        api.MapPut("/{id:guid}", async (string set, Guid id, uint? concurrencyToken, DynamicRecordRequest body, IDispatcher d, CancellationToken ct) =>
        {
            var updated = await d.SendAsync(new UpdateDynamicRecordCommand(set, id, body.Values, concurrencyToken), ct);
            return updated.IsSuccess ? await SavedAsync(d, set, id, ct) : updated.Error!.ToProblem();
        }).Produces<DynamicRecordDto>();
        api.MapDelete("/{id:guid}", (string set, Guid id, IDispatcher d, CancellationToken ct) => d.SendAsync(new DeleteDynamicRecordCommand(set, id), ct).ToHttpResult());
        api.MapGet("/{id:guid}/raise-preview", (string set, Guid id, int? toVersion, IDispatcher d, CancellationToken ct) =>
            d.SendAsync(new PreviewRaiseQuery(set, id, toVersion), ct).ToHttpResult());
        // the answer is the key of the job: GET /api/v1/dynamic-schemas/jobs/{id} follows it
        api.MapPost("/{id:guid}/raise", (string set, Guid id, int? toVersion, IDispatcher d, CancellationToken ct) =>
            d.SendAsync(new RaiseRecordVersionCommand(set, id, toVersion), ct).ToHttpResult());
        api.MapGet("/{id:guid}/related", (string set, Guid id, IDispatcher d, CancellationToken ct) => d.SendAsync(new RelatedRecordsQuery(set, id), ct).ToHttpResult());

        // the literal route wins over {set}; no schema is named Lookup (DynamicDefinitionRules.RouteNames)
        app.MapCoworkeeApi("/api/v1/dynamic/lookup").WithTags("Dynamic entities").RequireAuthorization()
            .MapGet("/{target}", (string target, Guid[]? ids, string? search, int? top, IDispatcher d, CancellationToken ct) =>
                d.SendAsync(new LookupReferenceQuery(target, ids, search, top ?? LookupReferenceQuery.DefaultTop), ct).ToHttpResult());
    }

    // a record its own data filter hides from who saved it is saved all the same: then the answer is its key alone
    private static async Task<IResult> SavedAsync(IDispatcher dispatcher, string set, Guid id, CancellationToken cancellationToken) =>
        TypedResults.Ok(await dispatcher.SendAsync(new GetDynamicRecordQuery(set, id), cancellationToken) is { IsSuccess: true } read
            ? read.Value
            : new DynamicRecordDto(id, 0, 0, null, null, new Dictionary<string, JsonElement>(), []));
}
