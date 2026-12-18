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
}
