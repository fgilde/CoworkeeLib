using System.ComponentModel;
using Coworkee.Application.Authorization;
using Coworkee.Application.Messaging;
using Coworkee.Contracts.Data;
using Coworkee.Contracts.DynamicEntities;
using Coworkee.Core.Results;

namespace Coworkee.DynamicEntities.Mappings;

// The mappings through the dispatcher, so the REST API, the assistant and MCP reach them with the same checks: managing needs Mappings.Manage;
// listing, viewing and transferring check read on the source (and import on the target) in DynamicMappings, per mapping.

[NoPermissionRequired("Lists only the mappings whose source set the user may read (checked per mapping).")]
[AiTool("The mappings whose source set the user may read, of one source set if given (rules only for who manages mappings).")]
public sealed record ListDynamicMappingsQuery(string? SourceSet = null) : IQuery<Result<IReadOnlyList<DynamicMappingDto>>>;

[RequiresPermission(DynamicEntitiesPermissions.Mappings.Manage)]
[HostOnly]
public sealed record GetDynamicMappingQuery(Guid Id) : IQuery<Result<DynamicMappingDto>>;

/// <summary>Creates a mapping (<see cref="Id"/> null) or changes one; ConcurrencyToken as read, null: not asked.</summary>
[RequiresPermission(DynamicEntitiesPermissions.Mappings.Manage)]
[HostOnly]
[Description("Creates or changes a mapping between two entity sets: a formula per target field.")]
public sealed record SaveDynamicMappingCommand(Guid? Id, DynamicMappingRequest Request, uint? ConcurrencyToken = null) : ICommand<Result<DynamicMappingDto>>;

[RequiresPermission(DynamicEntitiesPermissions.Mappings.Manage)]
[HostOnly]
public sealed record DeleteDynamicMappingCommand(Guid Id) : ICommand<Result>;

[RequiresPermission(DynamicEntitiesPermissions.Mappings.Manage)]
[HostOnly]
public sealed record GetDynamicMappingFieldsQuery(string SourceSet, string TargetSet) : IQuery<Result<DynamicMappingFieldsDto>>;

[RequiresPermission(DynamicEntitiesPermissions.Mappings.Manage)]
[HostOnly]
public sealed record PreviewDynamicMappingQuery(DynamicMappingPreviewRequest Request) : IQuery<Result<IReadOnlyList<DynamicMappedRecordDto>>>;

[RequiresPermission(DynamicEntitiesPermissions.Mappings.Manage)]
[HostOnly]
[AiTool(Exclude = true)]
public sealed record SuggestDynamicMappingRulesQuery(DynamicMappingSuggestRequest Request) : IQuery<Result<IReadOnlyList<MappingRule>>>;

[NoPermissionRequired("Read on the source set is checked per mapping, the records through the user's filters.")]
[AiTool("Records of a mapping's source computed as its target, read-only (the given ids, else the first the user sees).")]
public sealed record ViewDynamicMappingQuery(Guid Id, IReadOnlyList<Guid>? Ids = null) : IQuery<Result<DynamicMappingViewDto>>;

[NoPermissionRequired("Read on the source and import on the target set are checked per mapping.")]
[AiTool("Transfers records of a mapping's source into its target through the import (a job with progress and undo).")]
public sealed record TransferDynamicMappingCommand(Guid Id, IReadOnlyList<Guid>? Ids = null) : ICommand<Result<DataTransferJobDto>>;

internal sealed class MappingHandlers(DynamicMappings mappings)
    : IHandler<ListDynamicMappingsQuery, Result<IReadOnlyList<DynamicMappingDto>>>,
      IHandler<GetDynamicMappingQuery, Result<DynamicMappingDto>>,
      IHandler<SaveDynamicMappingCommand, Result<DynamicMappingDto>>,
      IHandler<DeleteDynamicMappingCommand, Result>,
      IHandler<GetDynamicMappingFieldsQuery, Result<DynamicMappingFieldsDto>>,
      IHandler<PreviewDynamicMappingQuery, Result<IReadOnlyList<DynamicMappedRecordDto>>>,
      IHandler<SuggestDynamicMappingRulesQuery, Result<IReadOnlyList<MappingRule>>>,
      IHandler<ViewDynamicMappingQuery, Result<DynamicMappingViewDto>>,
      IHandler<TransferDynamicMappingCommand, Result<DataTransferJobDto>>
{
    public async Task<Result<IReadOnlyList<DynamicMappingDto>>> HandleAsync(ListDynamicMappingsQuery query, CancellationToken cancellationToken) =>
        Result<IReadOnlyList<DynamicMappingDto>>.Success(await mappings.ListAsync(query.SourceSet, cancellationToken));

    public Task<Result<DynamicMappingDto>> HandleAsync(GetDynamicMappingQuery query, CancellationToken cancellationToken) => mappings.GetAsync(query.Id, cancellationToken);

    public Task<Result<DynamicMappingDto>> HandleAsync(SaveDynamicMappingCommand command, CancellationToken cancellationToken) =>
        mappings.SaveAsync(command.Id, command.Request, command.ConcurrencyToken, cancellationToken);

    public Task<Result> HandleAsync(DeleteDynamicMappingCommand command, CancellationToken cancellationToken) => mappings.DeleteAsync(command.Id, cancellationToken);

    public Task<Result<DynamicMappingFieldsDto>> HandleAsync(GetDynamicMappingFieldsQuery query, CancellationToken cancellationToken) =>
        mappings.FieldsAsync(query.SourceSet, query.TargetSet, cancellationToken);

    public Task<Result<IReadOnlyList<DynamicMappedRecordDto>>> HandleAsync(PreviewDynamicMappingQuery query, CancellationToken cancellationToken) =>
        mappings.PreviewAsync(query.Request, cancellationToken);

    public Task<Result<IReadOnlyList<MappingRule>>> HandleAsync(SuggestDynamicMappingRulesQuery query, CancellationToken cancellationToken) =>
        mappings.SuggestAsync(query.Request, cancellationToken);

    public Task<Result<DynamicMappingViewDto>> HandleAsync(ViewDynamicMappingQuery query, CancellationToken cancellationToken) =>
        mappings.ViewAsync(query.Id, query.Ids, cancellationToken);

    public Task<Result<DataTransferJobDto>> HandleAsync(TransferDynamicMappingCommand command, CancellationToken cancellationToken) =>
        mappings.TransferAsync(command.Id, command.Ids, cancellationToken);
}
