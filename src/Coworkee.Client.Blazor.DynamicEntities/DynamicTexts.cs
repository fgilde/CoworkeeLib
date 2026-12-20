using Coworkee.Client.Blazor.Localization;
using Coworkee.Contracts.DynamicEntities;

namespace Coworkee.Client.Blazor.DynamicEntities;

/// <summary>The texts a schema brings (titles and descriptions per language code) in the user's language.</summary>
public static class DynamicTexts
{
    /// <summary>The text of the user's language ("de-AT", then "de"), else the English one, else <paramref name="fallback"/>.</summary>
    public static string Of(IReadOnlyDictionary<string, string> texts, CoworkeeLocalizer l, string fallback) =>
        new[] { l.Culture, l.Culture.Split('-')[0], CoworkeeLocalizer.English }.Select(texts.GetValueOrDefault).FirstOrDefault(t => !string.IsNullOrWhiteSpace(t)) ?? fallback;

    public static string Title(DynamicSchemaDescriptionDto schema, CoworkeeLocalizer l) => Of(schema.Titles, l, schema.EntitySet);

    public static string Title(DynamicPropertyDefinition property, CoworkeeLocalizer l) => Of(property.Titles, l, property.Name);

    /// <summary>The value list a property names, among those the schema brings.</summary>
    public static DynamicValueListDescriptionDto? List(DynamicSchemaDescriptionDto schema, DynamicPropertyDefinition property) =>
        property.ValueList is { } key ? schema.ValueLists.FirstOrDefault(v => string.Equals(v.Key, key, StringComparison.OrdinalIgnoreCase)) : null;

    /// <summary>The title of a value of a list in the user's language, else its label; null for no value, the key for one the list does not have.</summary>
    public static string? Value(DynamicValueListDescriptionDto? list, Guid? id, CoworkeeLocalizer l) =>
        id is not { } key ? null
        : list?.Values.FirstOrDefault(v => v.Id == key) is { } value ? Of(value.Titles, l, value.Label)
        : key.ToString();
}
