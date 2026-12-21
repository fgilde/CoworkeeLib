using System.Text.Json;
using System.Text.Json.Serialization;

namespace Coworkee.Contracts.DynamicEntities;

/// <summary>A schema as its administrators see it.</summary>
/// <param name="Draft">The definition being edited; null when nothing changed since the current version.</param>
/// <param name="CurrentVersion">0: never published.</param>
/// <param name="TenantIds">The tenants that have the schema; null: all.</param>
/// <param name="ConcurrencyToken">The state the reader saw; a change sends it back and is refused when someone else changed the schema meanwhile.</param>
/// <param name="Records">How many records it has; null when not counted.</param>
public sealed record DynamicSchemaDto(
    Guid Id,
    string Key,
    string EntitySet,
    IReadOnlyDictionary<string, string> Titles,
    string? Icon,
    string? DisplayTemplate,
    DynamicGroupingStyle GroupingStyle,
    DynamicPermissionMode PermissionMode,
    DynamicSchemaSource Source,
    bool Webhooks,
    bool Documents,
    bool LocalCopies,
    bool Search,
    bool History,
    JsonElement? ListDefaults,
    IReadOnlyList<Guid>? TenantIds,
    string? Feature,
    DynamicSchemaDefinition? Draft,
    int CurrentVersion,
    DateTimeOffset? ArchivedAt,
    DateTimeOffset CreatedAt,
    DateTimeOffset? ModifiedAt,
    uint ConcurrencyToken,
    long? Records = null);

public sealed record DynamicSchemaVersionDto(int Number, DynamicSchemaDefinition Definition, DateTimeOffset PublishedAt, Guid? PublishedBy, string? Note);

/// <summary>The permission names that guard the records of a schema: its own, or those of the schema it belongs to.</summary>
public sealed record DynamicSchemaPermissionsDto(string View, string Create, string Edit, string Delete, string Import, string Export);

/// <param name="Members">Property id to the name of the member that holds its value in a record of this version; a property without a value of its own (files) has none.</param>
public sealed record DynamicSchemaVersionDescriptionDto(int Number, DynamicSchemaDefinition Definition, IReadOnlyDictionary<Guid, string> Members);

/// <summary>What a client needs to show and edit the records of a published schema, and to build their row type.</summary>
public sealed record DynamicSchemaDescriptionDto(
    string Key,
    string EntitySet,
    IReadOnlyDictionary<string, string> Titles,
    string? Icon,
    string? DisplayTemplate,
    DynamicGroupingStyle GroupingStyle,
    DynamicSchemaPermissionsDto Permissions,
    bool Documents,
    bool LocalCopies,
    bool History,
    JsonElement? ListDefaults,
    int CurrentVersion,
    IReadOnlyList<DynamicSchemaVersionDescriptionDto> Versions,
    IReadOnlyList<DynamicColumn> Columns,
    IReadOnlyList<DynamicReferrerDto>? ReferredBy = null)
{
    /// <summary>The value lists the properties of the versions name, with their values.</summary>
    public IReadOnlyList<DynamicValueListDescriptionDto> ValueLists { get; init; } = [];
}

/// <summary>A set whose records refer to those of a schema through <paramref name="Property"/> (current version), among the sets the reader may see.</summary>
public sealed record DynamicReferrerDto(string Set, string Property, bool BelongsTo);

[JsonConverter(typeof(DynamicEnumConverter<DynamicSchemaJobKind>))]
public enum DynamicSchemaJobKind
{
    /// <summary>Records move to a newer version.</summary>
    Raise,

    /// <summary>The values of a retyped property are converted into its new column.</summary>
    Convert,
    RemoveColumns,

    /// <summary>The formulas and displays of every record of the schema are computed again (a value list, a constant changed, or by hand).</summary>
    Recompute,

    /// <summary>An archived schema goes for good: its table with the records of every tenant, their files, its versions.</summary>
    Delete,
}

/// <summary>
/// What deleting an archived schema for good takes with it (of every tenant), and what keeps it: <see cref="Blockers"/> by code
/// (<c>dynamic.not_archived</c>, <c>dynamic.declared_in_code</c>, <c>dynamic.referenced</c>, <c>dynamic.mapped</c>, <c>dynamic.used</c>,
/// <c>dynamic.job_running</c>) with the name of what blocks. Empty blockers: it can be deleted.
/// </summary>
/// <param name="ChildRecords">Records of schemas that belong to records of this one.</param>
public sealed record DynamicSchemaDeletionDto(string Key, long Records, long Files, long ChildRecords, IReadOnlyList<DynamicProblemDto> Blockers);

[JsonConverter(typeof(DynamicEnumConverter<DynamicSchemaJobStatus>))]
public enum DynamicSchemaJobStatus
{
    Queued,
    Running,
    Completed,
    Failed,
}

public sealed record DynamicSchemaJobDto(
    Guid Id,
    DynamicSchemaJobKind Kind,
    string SchemaKey,
    DynamicSchemaJobStatus Status,
    int Total,
    int Processed,
    int Failed,
    string? Message,
    DateTimeOffset CreatedAt,
    DateTimeOffset? StartedAt,
    DateTimeOffset? FinishedAt);
