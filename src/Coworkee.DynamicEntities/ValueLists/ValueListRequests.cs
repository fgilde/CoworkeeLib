using Coworkee.Application.Authorization;
using Coworkee.Application.Messaging;
using Coworkee.Contracts.DynamicEntities;
using Coworkee.Core.Results;

namespace Coworkee.DynamicEntities.ValueLists;

// Value lists and constants belong to the installation, like the schemas: every request needs Schemas.Manage. The values a user picks in a record
// come with the descriptions of the schemas (ListSchemaDescriptionsQuery). ConcurrencyToken: as read; changed since is a conflict, null: not asked.

[RequiresPermission(DynamicEntitiesPermissions.Schemas.Manage)]
[HostOnly]
public sealed record ListValueListsQuery : IQuery<Result<IReadOnlyList<DynamicValueListDto>>>;

[RequiresPermission(DynamicEntitiesPermissions.Schemas.Manage)]
[HostOnly]
[AiTool(Exclude = true)]
public sealed record CreateValueListCommand(ValueListRequest Request) : ICommand<Result<DynamicValueListDto>>;

/// <summary>Titles and attributes; the key never changes. An attribute a formula reads cannot be removed.</summary>
[RequiresPermission(DynamicEntitiesPermissions.Schemas.Manage)]
[HostOnly]
[AiTool(Exclude = true)]
public sealed record UpdateValueListCommand(string Key, ValueListRequest Request, uint? ConcurrencyToken = null) : ICommand<Result<DynamicValueListDto>>;

/// <summary>Only a list no property of any version or draft names.</summary>
[RequiresPermission(DynamicEntitiesPermissions.Schemas.Manage)]
[HostOnly]
[AiTool(Exclude = true)]
public sealed record DeleteValueListCommand(string Key) : ICommand<Result>;

[RequiresPermission(DynamicEntitiesPermissions.Schemas.Manage)]
[HostOnly]
public sealed record ListValuesQuery(string Key) : IQuery<Result<IReadOnlyList<DynamicListValueDto>>>;

[RequiresPermission(DynamicEntitiesPermissions.Schemas.Manage)]
[HostOnly]
[AiTool(Exclude = true)]
public sealed record CreateListValueCommand(string Key, ListValueRequest Request) : ICommand<Result<DynamicListValueDto>>;

[RequiresPermission(DynamicEntitiesPermissions.Schemas.Manage)]
[HostOnly]
[AiTool(Exclude = true)]
public sealed record UpdateListValueCommand(string Key, Guid Id, ListValueRequest Request, uint? ConcurrencyToken = null) : ICommand<Result<DynamicListValueDto>>;

/// <summary>Only a value no record has; one that records have ends with <c>ValidTo</c> instead.</summary>
[RequiresPermission(DynamicEntitiesPermissions.Schemas.Manage)]
[HostOnly]
[AiTool(Exclude = true)]
public sealed record DeleteListValueCommand(string Key, Guid Id) : ICommand<Result>;

[RequiresPermission(DynamicEntitiesPermissions.Schemas.Manage)]
[HostOnly]
public sealed record ListConstantsQuery : IQuery<Result<IReadOnlyList<DynamicConstantDto>>>;

[RequiresPermission(DynamicEntitiesPermissions.Schemas.Manage)]
[HostOnly]
[AiTool(Exclude = true)]
public sealed record CreateConstantCommand(ConstantRequest Request) : ICommand<Result<DynamicConstantDto>>;

/// <summary>A constant a formula reads keeps its name.</summary>
[RequiresPermission(DynamicEntitiesPermissions.Schemas.Manage)]
[HostOnly]
[AiTool(Exclude = true)]
public sealed record UpdateConstantCommand(Guid Id, ConstantRequest Request, uint? ConcurrencyToken = null) : ICommand<Result<DynamicConstantDto>>;

/// <summary>Only a constant no formula of any version or draft reads.</summary>
[RequiresPermission(DynamicEntitiesPermissions.Schemas.Manage)]
[HostOnly]
[AiTool(Exclude = true)]
public sealed record DeleteConstantCommand(Guid Id) : ICommand<Result>;

/// <summary>Computes the formulas of every record of a published schema again, in every tenant, as a job; the answer is the job (one queued already, else a new one).</summary>
[RequiresPermission(DynamicEntitiesPermissions.Schemas.Manage)]
[HostOnly]
[AiTool(Exclude = true)]
public sealed record RecomputeSchemaCommand(string Key) : ICommand<Result<Guid>>;
