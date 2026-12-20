using System.Text.Json;

namespace Coworkee.Contracts.DynamicEntities;

/// <summary>What an administrator says about a schema beside its definition. <see cref="Key"/> and <see cref="EntitySet"/> are fixed once a version is published.</summary>
/// <param name="TenantIds">The tenants that have the schema; null: all.</param>
public sealed record SchemaRequest(
    string Key,
    string EntitySet,
    IReadOnlyDictionary<string, string> Titles,
    string? Icon = null,
    string? DisplayTemplate = null,
    DynamicGroupingStyle GroupingStyle = DynamicGroupingStyle.Line,
    DynamicPermissionMode PermissionMode = DynamicPermissionMode.Own,
    bool Webhooks = true,
    bool Documents = true,
    bool LocalCopies = false,
    bool Search = true,
    bool History = true,
    JsonElement? ListDefaults = null,
    IReadOnlyList<Guid>? TenantIds = null,
    string? Feature = null);

/// <param name="Convert">The ids of the properties with a new type whose values are converted into their new column.</param>
public sealed record PublishSchemaRequest(string? Note = null, IReadOnlyList<Guid>? Convert = null);

public sealed record RemoveColumnsRequest(IReadOnlyList<Guid> ColumnIds);

/// <summary>A schema with its versions (oldest first) and the columns its table has.</summary>
public sealed record DynamicSchemaDetailDto(DynamicSchemaDto Schema, IReadOnlyList<DynamicSchemaVersionDto> Versions, IReadOnlyList<DynamicColumn> Columns);

/// <param name="Name">What the problem is about: a property, a group, or a member of the schema.</param>
public sealed record DynamicProblemDto(string Code, string Message, string? Name = null);

/// <summary>A value that does not become a value of the new type.</summary>
public sealed record DynamicUnconvertibleDto(Guid RecordId, string Value);

/// <param name="Total">The records that have a value, of every tenant.</param>
/// <param name="Convertible">How many of them become a value of the new type.</param>
/// <param name="Samples">The first values of the caller's tenant that do not.</param>
public sealed record DynamicConversionPreviewDto(
    Guid PropertyId, string Name, DynamicPropertyType From, DynamicPropertyType To, int Total, int Convertible, IReadOnlyList<DynamicUnconvertibleDto> Samples);

/// <summary>What publishing the draft would do.</summary>
/// <param name="NewColumns">The columns the table gets.</param>
/// <param name="Conversions">Per property with a new type: how many of its values can be converted.</param>
/// <param name="Records">The records of the schema, of every tenant, deleted ones included.</param>
/// <param name="Problems">Why the draft cannot be published; then the rest is empty.</param>
public sealed record PublishPreviewDto(
    DynamicDiff Diff, IReadOnlyList<string> NewColumns, IReadOnlyList<DynamicConversionPreviewDto> Conversions, long Records, IReadOnlyList<DynamicProblemDto> Problems);

/// <summary>A column no version uses.</summary>
/// <param name="Records">The records that have a value in it: what removing it loses.</param>
public sealed record UnusedColumnDto(Guid Id, string Name, DynamicPropertyType Type, long Records);

/// <summary>Schemas as a file: each with all its versions and its draft, to bring them to another installation.</summary>
/// <param name="Skipped">The schemas that were asked for and are not in the file, each with the reason.</param>
public sealed record DynamicSchemaExport(int Format, IReadOnlyList<DynamicSchemaExportItem> Schemas, IReadOnlyList<DynamicProblemDto>? Skipped = null)
{
    public const int CurrentFormat = 1;
}

/// <param name="Draft">The definition being edited, as <see cref="DynamicDefinitionJson.Serialize"/> writes it.</param>
public sealed record DynamicSchemaExportItem(SchemaRequest Schema, IReadOnlyList<DynamicSchemaExportVersion> Versions, JsonElement? Draft = null);

/// <param name="Definition">The definition as <see cref="DynamicDefinitionJson.Serialize"/> writes it.</param>
public sealed record DynamicSchemaExportVersion(int Number, JsonElement Definition, DateTimeOffset PublishedAt, string? Note = null);

public enum DynamicSchemaImportOutcome
{
    /// <summary>The schema did not exist: it has all versions of the file now.</summary>
    Created,

    /// <summary>The versions the installation lacked were added.</summary>
    Appended,

    /// <summary>The schema went another way here: the current definition of the file is its draft now, nothing was published.</summary>
    Draft,
    Unchanged,
    Failed,
}

/// <param name="Versions">How many versions were added.</param>
public sealed record DynamicSchemaImportResult(string Key, DynamicSchemaImportOutcome Outcome, int Versions = 0, DynamicProblemDto? Problem = null);

/// <summary>What changed. From <see cref="TitleChanged"/> on a change is cosmetic: it needs no new version.</summary>
public enum DynamicChangeKind
{
    Added,
    Removed,
    Renamed,
    Retyped,
    RequiredChanged,

    /// <summary>Everything else that changes what a value may be or where it shows: default, unique, range, length, pattern, choices, facet, search, index, permissions, and members this library does not know.</summary>
    RuleChanged,

    /// <summary>The target of a reference or its "belongs to".</summary>
    RelationChanged,
    FormulaChanged,
    TitleChanged,
    DescriptionChanged,
    OrderChanged,

    /// <summary>The group of a property, or a group itself (then without a property id, named by the group).</summary>
    GroupChanged,

    /// <summary>Whether the property is a column of the list.</summary>
    ListDefaultChanged,
    AiHintChanged,
}

/// <param name="PropertyId">Empty for a change of a group or of the definition itself.</param>
/// <param name="Name">The name the property has now (a removed one: had).</param>
/// <param name="From">What it was: a name, a type, or the JSON of the member; null: nothing.</param>
/// <param name="Cosmetic">Applies to the draft and the current version at once.</param>
public sealed record DynamicChange(DynamicChangeKind Kind, Guid PropertyId, string Name, string? From, string? To, bool Cosmetic);

/// <param name="First">There was no version before: publishing the first one is never cosmetic, whatever it holds.</param>
public sealed record DynamicDiff(IReadOnlyList<DynamicChange> Changes, bool First = false)
{
    /// <summary>No change needs a new version (also: no change at all).</summary>
    public bool Cosmetic => !First && Changes.All(change => change.Cosmetic);
}
