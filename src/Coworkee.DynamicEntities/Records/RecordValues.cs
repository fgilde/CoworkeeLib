using System.Text.Json;
using Coworkee.Contracts.DynamicEntities;
using Coworkee.DynamicEntities.Domain;

namespace Coworkee.DynamicEntities.Records;

/// <summary>The values of a record as JSON: how a request names them and how an answer shows them.</summary>
public static class RecordValues
{
    /// <summary>The most values a request names: every property of the largest schema, money with its currency.</summary>
    internal const int Most = 2 * Schemas.SaveDraftValidator.Properties;

    /// <summary>
    /// The value of <paramref name="property"/> from its JSON form: a text for the text types, a number (or its invariant text) for the number
    /// types, true/false, a date and a time as ISO text, a reference as the key of its record. null and the empty text are no value.
    /// </summary>
    /// <exception cref="FormatException">The JSON is no value of the property's type.</exception>
    /// <exception cref="ArgumentOutOfRangeException">Files: they are no value of the record.</exception>
    public static object? Read(DynamicPropertyDefinition property, JsonElement value)
    {
        var clr = DynamicClrTypes.Of(property.Type);
        var type = Nullable.GetUnderlyingType(clr) ?? clr;
        var number = type == typeof(decimal) || type == typeof(long);
        object? raw = value.ValueKind switch
        {
            JsonValueKind.Null or JsonValueKind.Undefined => null,
            JsonValueKind.String => value.GetString() is { Length: > 0 } text ? text : null,
            JsonValueKind.Number when number => value.GetDecimal(),
            JsonValueKind.True or JsonValueKind.False when type == typeof(bool) => value.GetBoolean(),
            _ => throw new FormatException($"{value.ValueKind} is no value of the property '{property.Name}' ({property.Type})."),
        };
        try
        {
            return DynamicRecord.Convert(raw, type);
        }
        catch (Exception e) when (e is InvalidCastException or OverflowException or ArgumentException)
        {
            throw new FormatException(e.Message, e);
        }
    }

    /// <summary>A value of a record in its JSON form, the one <see cref="Read"/> takes.</summary>
    public static JsonElement Write(object? value) => JsonSerializer.SerializeToElement(value);
}
