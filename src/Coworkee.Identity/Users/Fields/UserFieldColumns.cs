using System.Globalization;
using System.Text.Json.Nodes;
using Coworkee.Contracts.Identity;
using Coworkee.Identity.Domain;
using Coworkee.OData.Transfer;

namespace Coworkee.Identity.Users.Fields;

/// <summary>
/// One export and import column per active user field of the app (the built-ins have columns of their own) in place of <see cref="User.Properties"/>:
/// numbers, dates and yes/no typed, countries as codes, consents as the readable text an import restores. The import's checks are the admin's
/// (<see cref="UserFieldEditor.Import"/>).
/// </summary>
internal sealed class UserFieldColumns(UserFieldCatalog catalog) : IODataDynamicColumns
{
    public Type EntityType => typeof(User);

    public IReadOnlyList<string> Replaces { get; } = [nameof(User.Properties)];

    public async Task<IReadOnlyList<ODataDynamicColumn>> ColumnsAsync(CancellationToken cancellationToken) =>
    [
        .. (await catalog.GetAsync(cancellationToken)).Active.Where(f => f.Source != UserFieldSource.BuiltIn)
            .Select(f => new ODataDynamicColumn(f.Key, f.Label, TypeOf(f), user => Export(f, Value((User)user, f.Key)), nameof(UserImportRow.Properties), value => Import(f, value))),
    ];

    private static Type TypeOf(UserFieldDefinition field) => field.Type switch
    {
        UserFieldType.Number => typeof(decimal?),
        UserFieldType.Date => typeof(DateOnly?),
        UserFieldType.Boolean => typeof(bool?),
        _ => typeof(string),
    };

    // ponytail: parses the JSON once per cell; cache per row if exports of many fields get slow
    private static JsonNode? Value(User user, string key) => user.Properties is null ? null : UserFieldValues.Parse(user.Properties)[key];

    private static object? Export(UserFieldDefinition field, JsonNode? value)
    {
        if (value is null)
        {
            return null;
        }

        if (field.Type == UserFieldType.Consent)
        {
            return UserFieldValues.Consent(value) is { } consent ? UserFieldValues.ConsentText(consent) : null;
        }

        var text = UserFieldValues.ToText(field, value);
        return field.Type switch
        {
            UserFieldType.Number when decimal.TryParse(text, NumberStyles.Number, CultureInfo.InvariantCulture, out var number) => number,
            UserFieldType.Date when DateOnly.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) => date,
            UserFieldType.Boolean => text == "true",
            _ => text,
        };
    }

    private static (JsonNode? Value, string? Error) Import(UserFieldDefinition field, object? value)
    {
        var label = UserFieldValues.PlainLabel(field.Label);
        switch (value)
        {
            case null or string { Length: 0 }:
                // an empty consent cell keeps the stored consent; any other empty cell clears the value
                return field.Type == UserFieldType.Consent ? (ODataDynamicColumns.Leave, null) : (null, null);
            case decimal number:
                return (JsonValue.Create(number), null);
            case DateOnly date:
                return (JsonValue.Create(date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)), null);
            case bool flag:
                return (JsonValue.Create(flag), null);
        }

        var text = value.ToString()!.Trim();
        if (text.Length == 0)
        {
            return Import(field, null);
        }

        return field.Type switch
        {
            UserFieldType.Consent => UserFieldValues.TryParseConsentText(text, out var consent) && consent is not null
                ? (UserFieldValues.ToJson(consent), null)
                : (null, UserFieldRules.ConsentImportMessage),
            UserFieldType.Country => Country(text) is { } code
                ? (JsonValue.Create(code), null)
                : (null, string.Format(CultureInfo.InvariantCulture, "Choose a country for {0}.", label)),
            _ => (JsonValue.Create(text), null),
        };
    }

    // a code, or a name in English, in the country's own language or in the import's
    private static string? Country(string text)
    {
        if (CountryList.Contains(text.ToUpperInvariant()))
        {
            return text.ToUpperInvariant();
        }

        foreach (var code in CountryList.Codes)
        {
            if (Names(code).Any(name => string.Equals(name, text, StringComparison.CurrentCultureIgnoreCase)))
            {
                return code;
            }
        }

        return null;
    }

    private static IEnumerable<string> Names(string code)
    {
        RegionInfo? region = null;
        try
        {
            region = new RegionInfo(code);
        }
        catch (ArgumentException)
        {
            // a code .NET does not know (e.g. XK on some systems): its names come from the list only
        }

        if (region is not null)
        {
            yield return region.EnglishName;
            yield return region.NativeName;
        }

        yield return UserFieldValues.CountryName(code, CultureInfo.CurrentCulture);
        yield return UserFieldValues.CountryName(code, CultureInfo.CurrentUICulture);
    }
}
