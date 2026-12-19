using Coworkee.Application.Messaging;
using Coworkee.AspNetCore.Http;
using Coworkee.Contracts.DynamicEntities;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Coworkee.DynamicEntities.ValueLists;

internal static class ValueListEndpoints
{
    /// <summary>
    /// <c>/api/v1/dynamic-value-lists</c> (lists and their values by the list's key) and <c>/api/v1/dynamic-constants</c>. Writes take
    /// <c>?concurrencyToken=</c> as read; a row changed since answers 409.
    /// </summary>
    public static void Map(WebApplication app)
    {
        var lists = app.MapCoworkeeApi("/api/v1/dynamic-value-lists").WithTags("Dynamic entities").RequireAuthorization();
        lists.MapGet("/", (IDispatcher d, CancellationToken ct) => d.SendAsync(new ListValueListsQuery(), ct).ToHttpResult());
        lists.MapPost("/", (ValueListRequest body, IDispatcher d, CancellationToken ct) => d.SendAsync(new CreateValueListCommand(body), ct).ToHttpResult());
        lists.MapPut("/{key}", (string key, uint? concurrencyToken, ValueListRequest body, IDispatcher d, CancellationToken ct) =>
            d.SendAsync(new UpdateValueListCommand(key, body, concurrencyToken), ct).ToHttpResult());
        lists.MapDelete("/{key}", (string key, IDispatcher d, CancellationToken ct) => d.SendAsync(new DeleteValueListCommand(key), ct).ToHttpResult());
        lists.MapGet("/{key}/values", (string key, IDispatcher d, CancellationToken ct) => d.SendAsync(new ListValuesQuery(key), ct).ToHttpResult());
        lists.MapPost("/{key}/values", (string key, ListValueRequest body, IDispatcher d, CancellationToken ct) => d.SendAsync(new CreateListValueCommand(key, body), ct).ToHttpResult());
        lists.MapPut("/{key}/values/{id:guid}", (string key, Guid id, uint? concurrencyToken, ListValueRequest body, IDispatcher d, CancellationToken ct) =>
            d.SendAsync(new UpdateListValueCommand(key, id, body, concurrencyToken), ct).ToHttpResult());
        lists.MapDelete("/{key}/values/{id:guid}", (string key, Guid id, IDispatcher d, CancellationToken ct) => d.SendAsync(new DeleteListValueCommand(key, id), ct).ToHttpResult());

        var constants = app.MapCoworkeeApi("/api/v1/dynamic-constants").WithTags("Dynamic entities").RequireAuthorization();
        constants.MapGet("/", (IDispatcher d, CancellationToken ct) => d.SendAsync(new ListConstantsQuery(), ct).ToHttpResult());
        constants.MapPost("/", (ConstantRequest body, IDispatcher d, CancellationToken ct) => d.SendAsync(new CreateConstantCommand(body), ct).ToHttpResult());
        constants.MapPut("/{id:guid}", (Guid id, uint? concurrencyToken, ConstantRequest body, IDispatcher d, CancellationToken ct) =>
            d.SendAsync(new UpdateConstantCommand(id, body, concurrencyToken), ct).ToHttpResult());
        constants.MapDelete("/{id:guid}", (Guid id, IDispatcher d, CancellationToken ct) => d.SendAsync(new DeleteConstantCommand(id), ct).ToHttpResult());
    }
}
