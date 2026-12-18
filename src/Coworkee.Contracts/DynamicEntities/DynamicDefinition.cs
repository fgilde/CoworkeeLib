using System.Text.Json;
using System.Text.Json.Serialization;

namespace Coworkee.Contracts.DynamicEntities;

[JsonConverter(typeof(JsonStringEnumConverter<DynamicPropertyType>))]
public enum DynamicPropertyType
{
    Text,
    LongText,
    Number,
    Integer,
    Money,
    Date,
    DateTime,
    Boolean,
    Choice,

    /// <summary>A value of a value list. Stored in the definition; a schema with such a property cannot be published yet.</summary>
    ValueList,
    Reference,
    Files,
    Email,
    Url,
    Phone,
}

/// <summary>Whether a record without a value is saved: always, with a warning, or not.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<RequiredMode>))]
public enum RequiredMode
{
    No,
    Warn,
    Block,
}

[JsonConverter(typeof(JsonStringEnumConverter<FacetMode>))]
public enum FacetMode
{
    Off,
    Values,
    Range,
}

/// <summary>How the edit dialog shows the groups of a schema.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<DynamicGroupingStyle>))]
public enum DynamicGroupingStyle
{
    Line,
    Tabs,
    Dock,
}

/// <summary>A schema has permissions of its own, or its records follow the permissions of the schema it belongs to.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<DynamicPermissionMode>))]
public enum DynamicPermissionMode
{
    Own,
    Owner,
}

[JsonConverter(typeof(JsonStringEnumConverter<DynamicSchemaSource>))]
public enum DynamicSchemaSource
{
    Ui,
    Code,
}

/// <summary>What a version (or the draft) of a schema says: its groups and its properties. A published version never changes.</summary>
public sealed record DynamicSchemaDefinition(IReadOnlyList<DynamicGroupDefinition> Groups, IReadOnlyList<DynamicPropertyDefinition> Properties)
{
    public static DynamicSchemaDefinition Empty { get; } = new([], []);
}

/// <param name="Titles">Title per language code; "en" is the fallback.</param>
public sealed record DynamicGroupDefinition(string Name, IReadOnlyDictionary<string, string> Titles, int Order);

public sealed record DynamicChoice(string Value, IReadOnlyDictionary<string, string> Titles);

/// <param name="Target">The key of a schema or the name of a compiled entity set.</param>
/// <param name="BelongsTo">The record belongs to the record it refers to; one reference per schema at most.</param>
public sealed record DynamicReference(string Target, bool BelongsTo = false);

/// <param name="Id">Stays the same when the property is renamed or retyped.</param>
public sealed record DynamicPropertyDefinition(Guid Id, string Name, DynamicPropertyType Type)
{
    private static readonly IReadOnlyDictionary<string, string> NoTexts = new Dictionary<string, string>();

    public IReadOnlyDictionary<string, string> Titles { get; init; } = NoTexts;

    public IReadOnlyDictionary<string, string> Descriptions { get; init; } = NoTexts;

    /// <summary>The name of its group; null shows it outside the groups.</summary>
    public string? Group { get; init; }

    public int Order { get; init; }

    public RequiredMode Required { get; init; }

    /// <summary>The value of a new record, in the JSON form of a record's value.</summary>
    public JsonElement? Default { get; init; }

    public bool Unique { get; init; }

    public decimal? Min { get; init; }

    public decimal? Max { get; init; }

    public int? MaxLength { get; init; }

    public string? Pattern { get; init; }

    public bool ShowInList { get; init; } = true;

    public bool ShowInDialog { get; init; } = true;

    public FacetMode Facet { get; init; }

    public bool Searchable { get; init; }

    public bool Indexed { get; init; }

    /// <summary>Masked in the audit trail.</summary>
    public bool Sensitive { get; init; }

    /// <summary>A permission a reader needs to see the value; null: the schema's view permission is enough.</summary>
    public string? ReadPermission { get; init; }

    public string? WritePermission { get; init; }

    public IReadOnlyList<DynamicChoice>? Choices { get; init; }

    public DynamicReference? Reference { get; init; }

    /// <summary>The column that holds the values; set when the version is published.</summary>
    public Guid? ColumnId { get; init; }

    /// <summary>Stored only: a property with a formula is read-only and stays empty until formulas are computed.</summary>
    public string? Formula { get; init; }

    /// <summary>Stored only: the value list of a <see cref="DynamicPropertyType.ValueList"/> property.</summary>
    public Guid? ValueListId { get; init; }

    /// <summary>Stored only.</summary>
    public JsonElement? TimeSeries { get; init; }

    /// <summary>Stored only: how the value is found in documents.</summary>
    public JsonElement? Ai { get; init; }
}

/// <summary>A column of a schema's table. The table holds the columns of all published versions.</summary>
/// <param name="Name">The physical name: the property's name when the column was added, kept when the property is renamed.</param>
/// <param name="SinceVersion">The version that added it.</param>
public sealed record DynamicColumn(Guid Id, Guid PropertyId, string Name, DynamicPropertyType Type, int? MaxLength, int SinceVersion);
