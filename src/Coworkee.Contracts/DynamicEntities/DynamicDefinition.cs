using System.Text.Json;
using System.Text.Json.Serialization;

namespace Coworkee.Contracts.DynamicEntities;

[JsonConverter(typeof(DynamicEnumConverter<DynamicPropertyType>))]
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

    /// <summary>A value of a value list (<see cref="DynamicPropertyDefinition.ValueList"/>): the record stores the value's id, the label is looked up.</summary>
    ValueList,
    Reference,
    Files,
    Email,
    Url,
    Phone,

    /// <summary>A number per month within a period (<see cref="DynamicPropertyDefinition.TimeSeries"/>), stored as JSON <c>{"2026-01": 12.5}</c>.</summary>
    TimeSeries,
}

/// <summary>How the months of a time series become one value: in lists and where a formula reads the series outside another series.</summary>
[JsonConverter(typeof(DynamicEnumConverter<DynamicSeriesAggregate>))]
public enum DynamicSeriesAggregate
{
    Sum,
    Average,

    /// <summary>The value of the last month that has one.</summary>
    Last,
}

/// <summary>How the value of a property is found in documents; every member goes into the AI's description of the field.</summary>
public sealed record DynamicPropertyAi
{
    /// <summary>The import from documents extracts this property.</summary>
    public bool FromDocuments { get; init; }

    /// <summary>Where and how the value stands in a document, e.g. "top right, below the logo".</summary>
    public string? Description { get; init; }

    /// <summary>How the value is written, e.g. "two letters and seven digits".</summary>
    public string? FormatHint { get; init; }

    /// <summary>Other names documents use for it, e.g. "Inv. no.".</summary>
    public IReadOnlyList<string>? Aliases { get; init; }

    public IReadOnlyList<string>? Examples { get; init; }

    [JsonExtensionData]
    public DynamicExtraMembers? Extra { get; init; }
}

/// <summary>
/// The period of a time series: two paths to dates, of the record (<c>Start</c>) or of the record it belongs to (<c>owner.Start</c>). The series has
/// a value per month from the month of <see cref="From"/> to the month of <see cref="To"/>; without both dates it has none.
/// </summary>
public sealed record DynamicTimeSeries(string From, string To, [property: JsonConverter(typeof(DynamicEnumConverter<DynamicSeriesAggregate>))] DynamicSeriesAggregate Aggregate = DynamicSeriesAggregate.Sum)
{
    /// <summary>The most months a period has: 50 years.</summary>
    public const int MostMonths = 600;

    [JsonExtensionData]
    public DynamicExtraMembers? Extra { get; init; }
}

/// <summary>Whether a record without a value is saved: always, with a warning, or not.</summary>
[JsonConverter(typeof(DynamicEnumConverter<RequiredMode>))]
public enum RequiredMode
{
    No,
    Warn,
    Block,
}

[JsonConverter(typeof(DynamicEnumConverter<FacetMode>))]
public enum FacetMode
{
    Off,
    Values,
    Range,
}

/// <summary>How the edit dialog shows the groups of a schema.</summary>
[JsonConverter(typeof(DynamicEnumConverter<DynamicGroupingStyle>))]
public enum DynamicGroupingStyle
{
    Line,
    Tabs,
    Dock,
}

/// <summary>A schema has permissions of its own, or its records follow the permissions of the schema it belongs to.</summary>
[JsonConverter(typeof(DynamicEnumConverter<DynamicPermissionMode>))]
public enum DynamicPermissionMode
{
    Own,
    Owner,
}

[JsonConverter(typeof(DynamicEnumConverter<DynamicSchemaSource>))]
public enum DynamicSchemaSource
{
    Ui,
    Code,
}

/// <summary>
/// What a version (or the draft) of a schema says: its groups and its properties. A published version never changes. Members a newer library wrote
/// and this one does not know stay in <see cref="Extra"/> and are written back. Change a definition with <c>with</c>: the constructor starts a new
/// one, in the current format and without what a newer library wrote.
/// </summary>
public sealed record DynamicSchemaDefinition
{
    [JsonConstructor]
    public DynamicSchemaDefinition(IReadOnlyList<DynamicGroupDefinition>? groups = null, IReadOnlyList<DynamicPropertyDefinition>? properties = null) =>
        (Groups, Properties) = (groups ?? [], properties ?? []);

    public static DynamicSchemaDefinition Empty { get; } = new();

    /// <summary>The format of the text; a library writes <see cref="DynamicDefinitionJson.CurrentFormat"/> and never a definition of a higher one.</summary>
    [JsonPropertyOrder(-1)]
    public int Format { get; init; } = DynamicDefinitionJson.CurrentFormat;

    public IReadOnlyList<DynamicGroupDefinition> Groups { get; init; }

    public IReadOnlyList<DynamicPropertyDefinition> Properties { get; init; }

    /// <summary>Written by a newer library: it can be read and shown, but not saved, published, changed or exported by this one.</summary>
    [JsonIgnore]
    public bool IsNewer => Format > DynamicDefinitionJson.CurrentFormat;

    [JsonExtensionData]
    public DynamicExtraMembers? Extra { get; init; }
}

/// <summary>
/// The members of a definition this library does not know, by name in ordinal order, so the text stays the same when it is written back. Filled when the
/// text is read and never changed after that: copies made with <c>with</c> share it. A key named like a member the record has is refused when the
/// definition is read or written.
/// </summary>
public sealed class DynamicExtraMembers : SortedDictionary<string, JsonElement>
{
    public DynamicExtraMembers()
        : base(StringComparer.Ordinal)
    {
    }
}

/// <param name="Titles">Title per language code; "en" is the fallback.</param>
public sealed record DynamicGroupDefinition(string Name, IReadOnlyDictionary<string, string> Titles, int Order)
{
    [JsonExtensionData]
    public DynamicExtraMembers? Extra { get; init; }
}

public sealed record DynamicChoice(string Value, IReadOnlyDictionary<string, string> Titles)
{
    [JsonExtensionData]
    public DynamicExtraMembers? Extra { get; init; }
}

/// <param name="Target">The key of a schema or the name of a compiled entity set.</param>
/// <param name="BelongsTo">The record belongs to the record it refers to; one reference per schema at most.</param>
public sealed record DynamicReference(string Target, bool BelongsTo = false)
{
    [JsonExtensionData]
    public DynamicExtraMembers? Extra { get; init; }
}

/// <param name="Id">Stays the same when the property is renamed or retyped.</param>
/// <remarks>The converters on the enum members also hold where an app's own enum converter would take over (request bodies).</remarks>
public sealed record DynamicPropertyDefinition(Guid Id, string Name, [property: JsonConverter(typeof(DynamicEnumConverter<DynamicPropertyType>))] DynamicPropertyType Type)
{
    private static readonly IReadOnlyDictionary<string, string> NoTexts = new Dictionary<string, string>();

    public IReadOnlyDictionary<string, string> Titles { get; init; } = NoTexts;

    public IReadOnlyDictionary<string, string> Descriptions { get; init; } = NoTexts;

    /// <summary>The name of its group; null shows it outside the groups.</summary>
    public string? Group { get; init; }

    public int Order { get; init; }

    [JsonConverter(typeof(DynamicEnumConverter<RequiredMode>))]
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

    [JsonConverter(typeof(DynamicEnumConverter<FacetMode>))]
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

    /// <summary>The formula that computes the value before every save (Coworkee.Formulas); the property is read-only then.</summary>
    public string? Formula { get; init; }

    /// <summary>The key of the value list of a <see cref="DynamicPropertyType.ValueList"/> property.</summary>
    public string? ValueList { get; init; }

    /// <summary>The period and the aggregate of a <see cref="DynamicPropertyType.TimeSeries"/> property.</summary>
    public DynamicTimeSeries? TimeSeries { get; init; }

    /// <summary>How the value is found in documents: the import from documents extracts the properties marked <see cref="DynamicPropertyAi.FromDocuments"/>.</summary>
    public DynamicPropertyAi? Ai { get; init; }

    [JsonExtensionData]
    public DynamicExtraMembers? Extra { get; init; }
}

/// <summary>A column of a schema's table. The table holds the columns of all published versions.</summary>
/// <param name="Name">
/// The name in the table: the property's name when the column was added (made unique), kept when the property is renamed. A property with more than one
/// value has one column record; the names in the table follow from it (<see cref="DynamicNames.Columns(DynamicColumn)"/>).
/// </param>
/// <param name="SinceVersion">The version that added it.</param>
/// <param name="MaxLength">The length the column has in the table. Always written, also when null: every member without a default must be in the text.</param>
/// <param name="Target">A reference column: what it refers to. Another target is another column.</param>
/// <param name="BelongsTo">A reference column: its records belong to the record they refer to; the value is in the record's <c>OwnerId</c>, the table has no column of its own for it.</param>
public sealed record DynamicColumn(Guid Id, Guid PropertyId, string Name, [property: JsonConverter(typeof(DynamicEnumConverter<DynamicPropertyType>))] DynamicPropertyType Type, [property: JsonIgnore(Condition = JsonIgnoreCondition.Never)] int? MaxLength, int SinceVersion, string? Target = null, bool BelongsTo = false)
{
    /// <summary>The column list is written again at every publish: what a newer library added stays.</summary>
    [JsonExtensionData]
    public DynamicExtraMembers? Extra { get; init; }
}
