using System.Text.Json;
using System.Text.Json.Serialization;

namespace Coworkee.Contracts.DynamicEntities;

[JsonConverter(typeof(DynamicEnumConverter<DynamicAttributeType>))]
public enum DynamicAttributeType
{
    Text,
    Number,
    Date,
    Boolean,
}

/// <summary>An attribute every value of a value list has (a rate, a code), read by formulas as <c>{Property.Name}</c>.</summary>
/// <param name="Name">A capital letter, then letters and digits, like a property; <c>Label</c> is the value's own label.</param>
/// <param name="PerPeriod">The attribute has a value per period (<see cref="DynamicPeriodValue"/>) instead of one value.</param>
/// <param name="TargetProperty">A property a save fills with the attribute's value when a record gets another value of the list (and the save does not change that property itself).</param>
/// <param name="MatchKey">The attribute identifies a value when values are matched (import).</param>
public sealed record DynamicListAttribute(
    string Name, [property: JsonConverter(typeof(DynamicEnumConverter<DynamicAttributeType>))] DynamicAttributeType Type, IReadOnlyDictionary<string, string>? Titles = null,
    bool PerPeriod = false, string? TargetProperty = null, bool MatchKey = false);

/// <summary>A value that holds from <see cref="From"/> to <see cref="To"/> (both days included; null: open). <see cref="Value"/> is a JSON number, text, date text or true/false.</summary>
public sealed record DynamicPeriodValue(DateOnly? From, DateOnly? To, JsonElement Value);

/// <param name="Key">The name a property names the list by (<c>DynamicPropertyDefinition.ValueList</c>); it never changes.</param>
/// <param name="Source">Ui, or Code for a list declared in code (its declared values cannot be removed).</param>
public sealed record DynamicValueListDto(
    Guid Id, string Key, IReadOnlyDictionary<string, string> Titles, IReadOnlyList<DynamicListAttribute> Attributes, DynamicSchemaSource Source, int ValueCount,
    IReadOnlyList<string> UsedBy, uint ConcurrencyToken);

public sealed record ValueListRequest(string Key, IReadOnlyDictionary<string, string> Titles, IReadOnlyList<DynamicListAttribute> Attributes);

/// <summary>A value of a value list. A record stores its <see cref="Id"/>; <see cref="Label"/> can change without touching a record.</summary>
/// <param name="Attributes">By attribute name: the value (a plain attribute) or a JSON array of <see cref="DynamicPeriodValue"/> (one per period).</param>
public sealed record DynamicListValueDto(
    Guid Id, string Label, IReadOnlyDictionary<string, string> Titles, IReadOnlyList<string> Aliases, DateOnly? ValidFrom, DateOnly? ValidTo, int Order,
    IReadOnlyDictionary<string, JsonElement> Attributes, uint ConcurrencyToken);

public sealed record ListValueRequest(
    string Label, IReadOnlyDictionary<string, string>? Titles = null, IReadOnlyList<string>? Aliases = null, DateOnly? ValidFrom = null, DateOnly? ValidTo = null,
    int Order = 0, IReadOnlyDictionary<string, JsonElement>? Attributes = null);

/// <summary>A constant formulas read with <c>const("Name")</c>, with a value per period.</summary>
public sealed record DynamicConstantDto(Guid Id, string Name, string? Description, IReadOnlyList<DynamicPeriodValue> Values, uint ConcurrencyToken);

public sealed record ConstantRequest(string Name, string? Description, IReadOnlyList<DynamicPeriodValue> Values);

/// <summary>A value list as a client lists and edits records with it: its values without their attributes (those stay on the server).</summary>
public sealed record DynamicValueListDescriptionDto(string Key, IReadOnlyDictionary<string, string> Titles, IReadOnlyList<DynamicListValueDescriptionDto> Values);

public sealed record DynamicListValueDescriptionDto(Guid Id, string Label, IReadOnlyDictionary<string, string> Titles, DateOnly? ValidFrom, DateOnly? ValidTo);

/// <summary>The values of a record before it is saved: what the edit dialog sends to see the computed values.</summary>
/// <param name="Id">The record being changed; null: a new one.</param>
/// <param name="OwnerId">A new record: the record it belongs to.</param>
public sealed record DynamicComputeRequest(IReadOnlyDictionary<string, JsonElement> Values, Guid? Id = null, Guid? OwnerId = null);

/// <summary>
/// What the formulas and time series of the record give with the values sent: per computed property its value (as a record's values are written), the
/// months each time series has (<c>yyyy-MM</c>), and what a formula could not compute, at its property.
/// </summary>
public sealed record DynamicComputeDto(IReadOnlyDictionary<string, JsonElement> Values, IReadOnlyDictionary<string, IReadOnlyList<string>> Months, IReadOnlyList<DynamicProblemDto> Problems);
