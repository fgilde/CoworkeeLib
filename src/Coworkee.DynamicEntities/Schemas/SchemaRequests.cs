using Coworkee.Application.Authorization;
using Coworkee.Application.Messaging;
using Coworkee.Contracts.DynamicEntities;
using Coworkee.Core.Results;

namespace Coworkee.DynamicEntities.Schemas;

// Every request needs Schemas.Manage. The queries are offered to the assistant like every guarded query; the commands are not: a schema is
// changed by an administrator who sees the preview.
// ConcurrencyToken: the DynamicSchemaDto.ConcurrencyToken the caller read; a schema changed since is a conflict. Null: not asked.

/// <summary>Every schema of the installation, archived ones included (<see cref="DynamicSchemaDto.ArchivedAt"/>), with the number of its records.</summary>
[RequiresPermission(DynamicEntitiesPermissions.Schemas.Manage)]
[HostOnly]
public sealed record ListSchemasQuery : IQuery<Result<IReadOnlyList<DynamicSchemaDto>>>;

/// <summary>A schema with its draft, its versions and its columns.</summary>
[RequiresPermission(DynamicEntitiesPermissions.Schemas.Manage)]
[HostOnly]
public sealed record GetSchemaQuery(string Key) : IQuery<Result<DynamicSchemaDetailDto>>;

/// <summary>A new schema with an empty draft and no version: it is no entity set until it is published.</summary>
[RequiresPermission(DynamicEntitiesPermissions.Schemas.Manage)]
[HostOnly]
[AiTool(Exclude = true)]
public sealed record CreateSchemaCommand(SchemaRequest Request) : ICommand<Result<DynamicSchemaDto>>;

/// <summary>What is said about a schema beside its definition; applied at once. Key and entity set are fixed after the first publish.</summary>
[RequiresPermission(DynamicEntitiesPermissions.Schemas.Manage)]
[HostOnly]
[AiTool(Exclude = true)]
public sealed record UpdateSchemaCommand(string Key, SchemaRequest Request, uint? ConcurrencyToken = null) : ICommand<Result<DynamicSchemaDto>>;

/// <summary>
/// Saves the draft. A draft that changes nothing a record's value depends on (titles, order, groups) is the current version's definition at once,
/// and no draft is left.
/// </summary>
[RequiresPermission(DynamicEntitiesPermissions.Schemas.Manage)]
[HostOnly]
[AiTool(Exclude = true)]
public sealed record SaveDraftCommand(string Key, DynamicSchemaDefinition Draft, uint? ConcurrencyToken = null) : ICommand<Result<DynamicSchemaDto>>;

[RequiresPermission(DynamicEntitiesPermissions.Schemas.Manage)]
[HostOnly]
[AiTool(Exclude = true)]
public sealed record DiscardDraftCommand(string Key, uint? ConcurrencyToken = null) : ICommand<Result<DynamicSchemaDto>>;

/// <summary>What publishing the draft would do: the changes, the new columns, what can be converted, how many records there are.</summary>
[RequiresPermission(DynamicEntitiesPermissions.Schemas.Manage)]
[HostOnly]
public sealed record PreviewPublishQuery(string Key) : IQuery<Result<PublishPreviewDto>>;

/// <summary>Makes the draft the next version. <paramref name="Convert"/>: the properties with a new type whose values a job converts afterwards.</summary>
[RequiresPermission(DynamicEntitiesPermissions.Schemas.Manage)]
[HostOnly]
[AiTool(Exclude = true)]
public sealed record PublishSchemaCommand(string Key, string? Note, IReadOnlyList<Guid> Convert, uint? ConcurrencyToken = null) : ICommand<Result<DynamicSchemaVersionDto>>;

/// <summary>The schema stops being an entity set; its table, its records and its versions stay.</summary>
[RequiresPermission(DynamicEntitiesPermissions.Schemas.Manage)]
[HostOnly]
[AiTool(Exclude = true)]
public sealed record ArchiveSchemaCommand(string Key, uint? ConcurrencyToken = null) : ICommand<Result<DynamicSchemaDto>>;

[RequiresPermission(DynamicEntitiesPermissions.Schemas.Manage)]
[HostOnly]
[AiTool(Exclude = true)]
public sealed record RestoreSchemaCommand(string Key, uint? ConcurrencyToken = null) : ICommand<Result<DynamicSchemaDto>>;

/// <summary>The columns no version of the schema uses, each with the number of records that have a value there.</summary>
[RequiresPermission(DynamicEntitiesPermissions.Schemas.Manage)]
[HostOnly]
public sealed record UnusedColumnsQuery(string Key) : IQuery<Result<IReadOnlyList<UnusedColumnDto>>>;

/// <summary>Drops columns of <see cref="UnusedColumnsQuery"/> with their values. Nothing else ever removes a column.</summary>
[RequiresPermission(DynamicEntitiesPermissions.Schemas.Manage)]
[HostOnly]
[AiTool(Exclude = true)]
public sealed record RemoveColumnsCommand(string Key, IReadOnlyList<Guid> ColumnIds) : ICommand<Result>;

/// <summary>The schemas with all versions and drafts as a file; no keys: all.</summary>
[RequiresPermission(DynamicEntitiesPermissions.Schemas.Manage)]
[HostOnly]
public sealed record ExportSchemasQuery(IReadOnlyList<string> Keys) : IQuery<Result<DynamicSchemaExport>>;

/// <summary>
/// Takes the schemas of an export. A schema that is new gets all its versions; one that exists gets the versions it lacks when its own are the
/// start of the file's, else the file's current definition becomes its draft and nothing is published.
/// </summary>
[RequiresPermission(DynamicEntitiesPermissions.Schemas.Manage)]
[HostOnly]
[AiTool(Exclude = true)]
public sealed record ImportSchemasCommand(string Json) : ICommand<Result<IReadOnlyList<DynamicSchemaImportResult>>>;

/// <summary>The jobs on the records of schemas that were started in the caller's tenant, newest first.</summary>
[RequiresPermission(DynamicEntitiesPermissions.Schemas.Manage)]
public sealed record ListSchemaJobsQuery(string? Key = null) : IQuery<Result<IReadOnlyList<DynamicSchemaJobDto>>>;

/// <summary>A job of the caller's tenant: one the caller started (a raise of a record), or any for who manages the schemas.</summary>
[NoPermissionRequired("Who started a job follows it; any other job needs the permission to manage the schemas, which the handler asks for.")]
public sealed record GetSchemaJobQuery(Guid Id) : IQuery<Result<DynamicSchemaJobDto>>;
