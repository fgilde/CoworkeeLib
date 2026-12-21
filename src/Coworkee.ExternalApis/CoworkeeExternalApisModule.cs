using System.Text.Json;
using Coworkee.Application.Authorization;
using Coworkee.Application.Messaging;
using Coworkee.AspNetCore;
using Coworkee.AspNetCore.Http;
using Coworkee.BackgroundJobs;
using Coworkee.Contracts.ExternalApis;
using Coworkee.Core.Modularity;
using Coworkee.Core.Results;
using Coworkee.Identity;
using Coworkee.Infrastructure.Persistence;
using Coworkee.Webhooks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Coworkee.ExternalApis;

/// <summary>Records sent to external APIs from code: <c>await externalApis.SendAsync("ofd.submit", records)</c>.</summary>
public interface IExternalApis
{
    /// <summary>
    /// Sends <paramref name="records"/> (objects serialized as JSON) to the operation <c>&lt;connection&gt;.&lt;operation&gt;</c> as the current user
    /// (ExternalApis.Send): parameters read the members of their name, the body is the object. Answers the jobs, which run in the background.
    /// </summary>
    Task<Result<IReadOnlyList<ExternalApiJobDto>>> SendAsync(string operation, IEnumerable<object> records, CancellationToken cancellationToken = default);

    /// <summary>Sends records of a set through a binding (its rules), as the "send" action of a list or record page does.</summary>
    Task<Result<IReadOnlyList<ExternalApiJobDto>>> SendAsync(Guid bindingId, IReadOnlyList<Guid> ids, CancellationToken cancellationToken = default);
}

internal sealed class ExternalApis(IDispatcher dispatcher) : IExternalApis
{
    public Task<Result<IReadOnlyList<ExternalApiJobDto>>> SendAsync(string operation, IEnumerable<object> records, CancellationToken cancellationToken = default) =>
        dispatcher.SendAsync(new SendExternalApiRecordsCommand(operation, [.. records.Select(r => JsonSerializer.SerializeToElement(r, r.GetType(), JsonSerializerOptions.Web))]), cancellationToken);

    public Task<Result<IReadOnlyList<ExternalApiJobDto>>> SendAsync(Guid bindingId, IReadOnlyList<Guid> ids, CancellationToken cancellationToken = default) =>
        dispatcher.SendAsync(new SendExternalApiCommand(bindingId, ids), cancellationToken);
}

/// <summary>
/// External APIs: connections (base address, sign-in, secrets protected), operations (from OpenAPI or by hand), bindings of operations to entity
/// sets, and jobs that call in the background with retries and status questions. Outgoing calls follow the webhooks' policy (OutgoingRequests).
/// </summary>
[DependsOn(typeof(CoworkeeIdentityModule), typeof(CoworkeeBackgroundJobsModule), typeof(OData.CoworkeeODataModule))]
public sealed class CoworkeeExternalApisModule : CoworkeeModule, IWebModule
{
    public override void ConfigureServices(ModuleServiceContext context)
    {
        var services = context.Services;
        services.AddOutgoingRequests();
        services.AddMemoryCache();
        services.AddOptions<ExternalApiOptions>().BindConfiguration(ExternalApiOptions.Section);
        services.AddMessagingFromAssembly(typeof(CoworkeeExternalApisModule).Assembly);
        services.AddSingleton<IModelContributor, ExternalApiModel>();
        services.AddSingleton<IPermissionDefinitionContributor, ExternalApiPermissionDefinitions>();
        services.AddSingleton<ExternalApiSecrets>();
        services.AddScoped<ExternalApiAdmin>();
        services.AddScoped<ExternalApiSender>();
        services.AddScoped<ExternalApiJobs>();
        services.AddScoped<OData.IEntitySetUsage, ExternalApiSetUsage>();
        // the import fetches with a connection's address and sign-in; the job system finds it here too
        services.AddScoped<ExternalApiJobRunner>();
        services.AddScoped<IExternalApis, ExternalApis>();
        services.AddHostedService<ExternalApiJobSweep>();
        services.TryAddSingleton(TimeProvider.System);
    }

    public void ConfigureApplication(WebApplication app)
    {
        var api = app.MapCoworkeeApi("/api/v1/external-apis").WithTags("External APIs").RequireAuthorization();
        api.MapGet("/connections", (IDispatcher d, CancellationToken ct) => d.SendAsync(new GetExternalApiConnectionsQuery(), ct).ToHttpResult());
        api.MapPost("/connections", (ExternalApiConnectionRequest body, IDispatcher d, CancellationToken ct) => d.SendAsync(new SaveExternalApiConnectionCommand(null, body), ct).ToHttpResult());
        api.MapPut("/connections/{id:guid}", (Guid id, ExternalApiConnectionRequest body, IDispatcher d, CancellationToken ct) =>
            d.SendAsync(new SaveExternalApiConnectionCommand(id, body), ct).ToHttpResult());
        api.MapDelete("/connections/{id:guid}", (Guid id, IDispatcher d, CancellationToken ct) => d.SendAsync(new DeleteExternalApiConnectionCommand(id), ct).ToHttpResult());
        api.MapGet("/operations", (Guid? connectionId, IDispatcher d, CancellationToken ct) => d.SendAsync(new GetExternalApiOperationsQuery(connectionId), ct).ToHttpResult());
        api.MapPost("/operations", (ExternalApiOperationRequest body, IDispatcher d, CancellationToken ct) => d.SendAsync(new SaveExternalApiOperationCommand(null, body), ct).ToHttpResult());
        api.MapPut("/operations/{id:guid}", (Guid id, ExternalApiOperationRequest body, IDispatcher d, CancellationToken ct) =>
            d.SendAsync(new SaveExternalApiOperationCommand(id, body), ct).ToHttpResult());
        api.MapDelete("/operations/{id:guid}", (Guid id, IDispatcher d, CancellationToken ct) => d.SendAsync(new DeleteExternalApiOperationCommand(id), ct).ToHttpResult());
        api.MapPost("/operations/import", (ExternalApiImportRequest body, IDispatcher d, CancellationToken ct) => d.SendAsync(new ImportExternalApiOperationsCommand(body), ct).ToHttpResult());
        api.MapGet("/bindings", (string? entitySet, IDispatcher d, CancellationToken ct) => d.SendAsync(new GetExternalApiBindingsQuery(entitySet), ct).ToHttpResult());
        api.MapPost("/bindings", (ExternalApiBindingRequest body, IDispatcher d, CancellationToken ct) => d.SendAsync(new SaveExternalApiBindingCommand(null, body), ct).ToHttpResult());
        api.MapPut("/bindings/{id:guid}", (Guid id, ExternalApiBindingRequest body, IDispatcher d, CancellationToken ct) =>
            d.SendAsync(new SaveExternalApiBindingCommand(id, body), ct).ToHttpResult());
        api.MapDelete("/bindings/{id:guid}", (Guid id, IDispatcher d, CancellationToken ct) => d.SendAsync(new DeleteExternalApiBindingCommand(id), ct).ToHttpResult());
        api.MapGet("/offers/{entitySet}", (string entitySet, IDispatcher d, CancellationToken ct) => d.SendAsync(new GetExternalApiOffersQuery(entitySet), ct).ToHttpResult());
        api.MapPost("/bindings/{id:guid}/send", (Guid id, IReadOnlyList<Guid> ids, IDispatcher d, CancellationToken ct) => d.SendAsync(new SendExternalApiCommand(id, ids), ct).ToHttpResult());
        api.MapGet("/jobs", (string? entitySet, Guid? recordId, int? take, IDispatcher d, CancellationToken ct) =>
            d.SendAsync(new GetExternalApiJobsQuery(entitySet, recordId, take ?? 50), ct).ToHttpResult());
        api.MapGet("/jobs/{id:guid}", (Guid id, IDispatcher d, CancellationToken ct) => d.SendAsync(new GetExternalApiJobQuery(id), ct).ToHttpResult());
        api.MapPost("/jobs/{id:guid}/retry", (Guid id, IDispatcher d, CancellationToken ct) => d.SendAsync(new RetryExternalApiJobCommand(id), ct).ToHttpResult());
        api.MapPost("/jobs/{id:guid}/explain", (Guid id, IDispatcher d, CancellationToken ct) => d.SendAsync(new ExplainExternalApiJobCommand(id), ct).ToHttpResult());
        api.MapPost("/jobs/{id:guid}/follow-up/{operationId:guid}", (Guid id, Guid operationId, IDispatcher d, CancellationToken ct) =>
            d.SendAsync(new StartExternalApiFollowUpCommand(id, operationId), ct).ToHttpResult());
    }
}
