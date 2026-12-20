using System.ComponentModel;
using System.Text.Json;
using Coworkee.Application.Authorization;
using Coworkee.Application.Messaging;
using Coworkee.Contracts.ExternalApis;
using Coworkee.Core.Results;

namespace Coworkee.ExternalApis;

// External APIs through the dispatcher, so the REST API, the assistant, MCP and workflows (Elsa's SendCommand) reach them with the same checks.
// Managing needs ExternalApis.Manage; commands that carry or change credentials stay away from the assistant. Sending needs ExternalApis.Send and
// read on the set (checked by the sender, per record through the user's filters).

[RequiresPermission(ExternalApiPermissions.Manage)]
[AiTool(Exclude = true)]
public sealed record GetExternalApiConnectionsQuery : IQuery<Result<IReadOnlyList<ExternalApiConnectionDto>>>;

/// <summary>Creates a connection (<see cref="Id"/> null) or changes one.</summary>
[RequiresPermission(ExternalApiPermissions.Manage)]
[AiTool(Exclude = true)]
public sealed record SaveExternalApiConnectionCommand(Guid? Id, ExternalApiConnectionRequest Request) : ICommand<Result<ExternalApiConnectionDto>>;

[RequiresPermission(ExternalApiPermissions.Manage)]
[AiTool(Exclude = true)]
public sealed record DeleteExternalApiConnectionCommand(Guid Id) : ICommand<Result>;

[RequiresPermission(ExternalApiPermissions.Manage)]
[Description("The operations of the external API connections (of one connection if given).")]
public sealed record GetExternalApiOperationsQuery(Guid? ConnectionId = null) : IQuery<Result<IReadOnlyList<ExternalApiOperationDto>>>;

[RequiresPermission(ExternalApiPermissions.Manage)]
[AiTool(Exclude = true)]
public sealed record SaveExternalApiOperationCommand(Guid? Id, ExternalApiOperationRequest Request) : ICommand<Result<ExternalApiOperationDto>>;

[RequiresPermission(ExternalApiPermissions.Manage)]
[AiTool(Exclude = true)]
public sealed record DeleteExternalApiOperationCommand(Guid Id) : ICommand<Result>;

/// <summary>Adds the operations of an OpenAPI 3 or Swagger 2 document (JSON) to a connection, or updates those of the same key.</summary>
[RequiresPermission(ExternalApiPermissions.Manage)]
[AiTool(Exclude = true)]
public sealed record ImportExternalApiOperationsCommand(ExternalApiImportRequest Request) : ICommand<Result<ExternalApiImportResultDto>>;

[RequiresPermission(ExternalApiPermissions.Manage)]
[Description("The bindings of external API operations to entity sets (of one set if given).")]
public sealed record GetExternalApiBindingsQuery(string? EntitySet = null) : IQuery<Result<IReadOnlyList<ExternalApiBindingDto>>>;

[RequiresPermission(ExternalApiPermissions.Manage)]
[AiTool(Exclude = true)]
public sealed record SaveExternalApiBindingCommand(Guid? Id, ExternalApiBindingRequest Request) : ICommand<Result<ExternalApiBindingDto>>;

[RequiresPermission(ExternalApiPermissions.Manage)]
[AiTool(Exclude = true)]
public sealed record DeleteExternalApiBindingCommand(Guid Id) : ICommand<Result>;

[RequiresPermission(ExternalApiPermissions.Send)]
[AiTool("The external API actions the user may start on records of an entity set.")]
public sealed record GetExternalApiOffersQuery(string EntitySet) : IQuery<Result<IReadOnlyList<ExternalApiOfferDto>>>;

/// <summary>Sends records of the binding's set (those the user sees among <see cref="Ids"/>) to its operation; one job per call.</summary>
[RequiresPermission(ExternalApiPermissions.Send)]
[AiTool("Sends records of an entity set to an external API through one of its actions (a binding); answers the jobs, which run in the background.")]
public sealed record SendExternalApiCommand(Guid BindingId, IReadOnlyList<Guid> Ids) : ICommand<Result<IReadOnlyList<ExternalApiJobDto>>>;

/// <summary>Sends JSON objects to the operation <c>&lt;connection&gt;.&lt;operation&gt;</c> (code, workflows): parameters read members of their name, the body is the object.</summary>
[RequiresPermission(ExternalApiPermissions.Send)]
[AiTool(Exclude = true)]
public sealed record SendExternalApiRecordsCommand(string Operation, IReadOnlyList<JsonElement> Records) : ICommand<Result<IReadOnlyList<ExternalApiJobDto>>>;

/// <summary>The jobs the user may follow (his own; all for who manages external APIs), newest first.</summary>
[RequiresPermission(ExternalApiPermissions.Send)]
[AiTool("The latest jobs of external API calls the user may follow, of one set or record if given.")]
public sealed record GetExternalApiJobsQuery(string? EntitySet = null, Guid? RecordId = null, int Take = 50) : IQuery<Result<IReadOnlyList<ExternalApiJobDto>>>;

[RequiresPermission(ExternalApiPermissions.Send)]
[AiTool("A job of an external API call with its request and response log.")]
public sealed record GetExternalApiJobQuery(Guid Id) : IQuery<Result<ExternalApiJobDetailDto>>;

[RequiresPermission(ExternalApiPermissions.Send)]
[AiTool("Sends a failed external API job again.")]
public sealed record RetryExternalApiJobCommand(Guid Id) : ICommand<Result<ExternalApiJobDto>>;

/// <summary>Starts an operation that follows the job's (it succeeded): <c>id</c> is the job's result id, other parameters read its result.</summary>
[RequiresPermission(ExternalApiPermissions.Send)]
[AiTool("Starts a follow-up action of a succeeded external API job.")]
public sealed record StartExternalApiFollowUpCommand(Guid JobId, Guid OperationId) : ICommand<Result<IReadOnlyList<ExternalApiJobDto>>>;

[RequiresPermission(ExternalApiPermissions.Send)]
[AiTool(Exclude = true)]
public sealed record ExplainExternalApiJobCommand(Guid Id) : ICommand<Result<string>>;

internal sealed class ExternalApiHandlers(ExternalApiAdmin admin, ExternalApiSender sender, ExternalApiJobs jobs)
    : IHandler<GetExternalApiConnectionsQuery, Result<IReadOnlyList<ExternalApiConnectionDto>>>,
      IHandler<SaveExternalApiConnectionCommand, Result<ExternalApiConnectionDto>>,
      IHandler<DeleteExternalApiConnectionCommand, Result>,
      IHandler<GetExternalApiOperationsQuery, Result<IReadOnlyList<ExternalApiOperationDto>>>,
      IHandler<SaveExternalApiOperationCommand, Result<ExternalApiOperationDto>>,
      IHandler<DeleteExternalApiOperationCommand, Result>,
      IHandler<ImportExternalApiOperationsCommand, Result<ExternalApiImportResultDto>>,
      IHandler<GetExternalApiBindingsQuery, Result<IReadOnlyList<ExternalApiBindingDto>>>,
      IHandler<SaveExternalApiBindingCommand, Result<ExternalApiBindingDto>>,
      IHandler<DeleteExternalApiBindingCommand, Result>,
      IHandler<GetExternalApiOffersQuery, Result<IReadOnlyList<ExternalApiOfferDto>>>,
      IHandler<SendExternalApiCommand, Result<IReadOnlyList<ExternalApiJobDto>>>,
      IHandler<SendExternalApiRecordsCommand, Result<IReadOnlyList<ExternalApiJobDto>>>,
      IHandler<GetExternalApiJobsQuery, Result<IReadOnlyList<ExternalApiJobDto>>>,
      IHandler<GetExternalApiJobQuery, Result<ExternalApiJobDetailDto>>,
      IHandler<RetryExternalApiJobCommand, Result<ExternalApiJobDto>>,
      IHandler<StartExternalApiFollowUpCommand, Result<IReadOnlyList<ExternalApiJobDto>>>,
      IHandler<ExplainExternalApiJobCommand, Result<string>>
{
    public async Task<Result<IReadOnlyList<ExternalApiConnectionDto>>> HandleAsync(GetExternalApiConnectionsQuery query, CancellationToken cancellationToken) =>
        Result<IReadOnlyList<ExternalApiConnectionDto>>.Success(await admin.ConnectionsAsync(cancellationToken));

    public Task<Result<ExternalApiConnectionDto>> HandleAsync(SaveExternalApiConnectionCommand command, CancellationToken cancellationToken) =>
        admin.SaveConnectionAsync(command.Id, command.Request, cancellationToken);

    public Task<Result> HandleAsync(DeleteExternalApiConnectionCommand command, CancellationToken cancellationToken) => admin.DeleteConnectionAsync(command.Id, cancellationToken);

    public async Task<Result<IReadOnlyList<ExternalApiOperationDto>>> HandleAsync(GetExternalApiOperationsQuery query, CancellationToken cancellationToken) =>
        Result<IReadOnlyList<ExternalApiOperationDto>>.Success(await admin.OperationsAsync(query.ConnectionId, cancellationToken));

    public Task<Result<ExternalApiOperationDto>> HandleAsync(SaveExternalApiOperationCommand command, CancellationToken cancellationToken) =>
        admin.SaveOperationAsync(command.Id, command.Request, cancellationToken);

    public Task<Result> HandleAsync(DeleteExternalApiOperationCommand command, CancellationToken cancellationToken) => admin.DeleteOperationAsync(command.Id, cancellationToken);

    public Task<Result<ExternalApiImportResultDto>> HandleAsync(ImportExternalApiOperationsCommand command, CancellationToken cancellationToken) =>
        admin.ImportAsync(command.Request, cancellationToken);

    public async Task<Result<IReadOnlyList<ExternalApiBindingDto>>> HandleAsync(GetExternalApiBindingsQuery query, CancellationToken cancellationToken) =>
        Result<IReadOnlyList<ExternalApiBindingDto>>.Success(await admin.BindingsAsync(query.EntitySet, cancellationToken));

    public Task<Result<ExternalApiBindingDto>> HandleAsync(SaveExternalApiBindingCommand command, CancellationToken cancellationToken) =>
        admin.SaveBindingAsync(command.Id, command.Request, cancellationToken);

    public Task<Result> HandleAsync(DeleteExternalApiBindingCommand command, CancellationToken cancellationToken) => admin.DeleteBindingAsync(command.Id, cancellationToken);

    public Task<Result<IReadOnlyList<ExternalApiOfferDto>>> HandleAsync(GetExternalApiOffersQuery query, CancellationToken cancellationToken) =>
        sender.OffersAsync(query.EntitySet, cancellationToken);

    public Task<Result<IReadOnlyList<ExternalApiJobDto>>> HandleAsync(SendExternalApiCommand command, CancellationToken cancellationToken) =>
        sender.SendAsync(command.BindingId, command.Ids, cancellationToken);

    public Task<Result<IReadOnlyList<ExternalApiJobDto>>> HandleAsync(SendExternalApiRecordsCommand command, CancellationToken cancellationToken) =>
        sender.SendRecordsAsync(command.Operation, command.Records, cancellationToken);

    public async Task<Result<IReadOnlyList<ExternalApiJobDto>>> HandleAsync(GetExternalApiJobsQuery query, CancellationToken cancellationToken) =>
        Result<IReadOnlyList<ExternalApiJobDto>>.Success(await jobs.ListAsync(query.EntitySet, query.RecordId, query.Take, cancellationToken));

    public Task<Result<ExternalApiJobDetailDto>> HandleAsync(GetExternalApiJobQuery query, CancellationToken cancellationToken) => jobs.GetAsync(query.Id, cancellationToken);

    public Task<Result<ExternalApiJobDto>> HandleAsync(RetryExternalApiJobCommand command, CancellationToken cancellationToken) => jobs.RetryAsync(command.Id, cancellationToken);

    public Task<Result<IReadOnlyList<ExternalApiJobDto>>> HandleAsync(StartExternalApiFollowUpCommand command, CancellationToken cancellationToken) =>
        jobs.FollowUpAsync(command.JobId, command.OperationId, cancellationToken);

    public Task<Result<string>> HandleAsync(ExplainExternalApiJobCommand command, CancellationToken cancellationToken) => jobs.ExplainAsync(command.Id, cancellationToken);
}
