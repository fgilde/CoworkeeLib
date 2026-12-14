using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Coworkee.Contracts.Identity;

/// <summary>
/// The values of the user fields: a JSON object by key, stored as its text in <c>User.Properties</c> (null without values). Text types, Choice and Country
/// (ISO code) are strings, Number a number, Date a "yyyy-MM-dd" string, Boolean true/false, Consent <c>{"accepted":bool,"at":"...Z","version":n}</c>.
/// </summary>
public static partial class UserFieldValues
{
    private const string DateFormat = "yyyy-MM-dd";

    /// <summary>The values in <paramref name="json"/>; empty for null or anything that is no JSON object.</summary>
    public static JsonObject Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return [];
        }

        try
        {
            return JsonNode.Parse(json) as JsonObject ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    /// <summary>The text to store; null when there are no values.</summary>
    public static string? Serialize(JsonObject values) => values.Count == 0 ? null : values.ToJsonString();

    /// <summary><paramref name="stored"/> with the values of <paramref name="incoming"/>: a null value removes its key, keys not named stay.</summary>
    public static JsonObject Merge(JsonObject stored, JsonObject incoming)
    {
        var merged = (JsonObject)stored.DeepClone();
        foreach (var (key, value) in incoming)
        {
            if (value is null)
            {
                merged.Remove(key);
            }
            else
            {
                merged[key] = value.DeepClone();
            }
        }

        return merged;
    }

    /// <summary>
    /// The value of a form's text, read invariant: blank is null (Boolean and Consent: false), a number with a dot, a date as yyyy-MM-dd,
    /// "true" or "on" ticks a box. False when the text does not fit the type; <paramref name="value"/> is then the text, so the rules name the problem.
    /// </summary>
    public static bool TryFromText(UserFieldDefinition field, string? text, out JsonNode? value)
    {
        var trimmed = text?.Trim();
        if (field.Type is UserFieldType.Boolean or UserFieldType.Consent)
        {
            var ticked = trimmed is not null && (trimmed.Equals("true", StringComparison.OrdinalIgnoreCase) || trimmed.Equals("on", StringComparison.OrdinalIgnoreCase));
            value = JsonValue.Create(ticked);
            return ticked || string.IsNullOrEmpty(trimmed) || trimmed.Equals("false", StringComparison.OrdinalIgnoreCase);
        }

        if (string.IsNullOrEmpty(trimmed))
        {
            value = null;
            return true;
        }

        switch (field.Type)
        {
            case UserFieldType.Number when decimal.TryParse(trimmed, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var number):
                value = JsonValue.Create(number);
                return true;
            case UserFieldType.Date when DateOnly.TryParseExact(trimmed, DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date):
                value = JsonValue.Create(date.ToString(DateFormat, CultureInfo.InvariantCulture));
                return true;
            case UserFieldType.Number or UserFieldType.Date:
                value = JsonValue.Create(trimmed);
                return false;
            default:
                value = JsonValue.Create(trimmed);
                return true;
        }
    }

    /// <summary>The value as a form shows it (invariant; boxes "true" or "false"); null for no value.</summary>
    public static string? ToText(UserFieldDefinition field, JsonNode? value) => value switch
    {
        null => null,
        _ when field.Type == UserFieldType.Consent => Consent(value)?.Accepted == true || IsTrue(value) ? "true" : "false",
        JsonValue v when v.TryGetValue<bool>(out var flag) => flag ? "true" : "false",
        JsonValue v when v.TryGetValue<decimal>(out var number) => number.ToString(CultureInfo.InvariantCulture),
        JsonValue v when v.TryGetValue<string>(out var text) => text,
        _ => value.ToJsonString(),
    };

    /// <summary>The value for people: choices by their translated label, countries by name, yes/no, consents accepted or not, dates and numbers in <paramref name="culture"/>.</summary>
    public static string Display(UserFieldDefinition field, JsonNode? value, CultureInfo culture, Func<string, string> translate)
    {
        if (value is null)
        {
            return string.Empty;
        }

        switch (field.Type)
        {
            case UserFieldType.Consent:
                return translate(Consent(value)?.Accepted == true || IsTrue(value) ? "Accepted" : "Not accepted");
            case UserFieldType.Boolean:
                return translate(IsTrue(value) ? "Yes" : "No");
        }

        var text = ToText(field, value) ?? string.Empty;
        return field.Type switch
        {
            UserFieldType.Choice => field.Choices.FirstOrDefault(c => c.Value == text) is { } choice ? translate(choice.Label) : text,
            UserFieldType.Country => CountryName(text, culture),
            UserFieldType.Date when DateOnly.TryParseExact(text, DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) => date.ToString("d", culture),
            UserFieldType.Number when decimal.TryParse(text, NumberStyles.Number, CultureInfo.InvariantCulture, out var number) => number.ToString(culture),
            _ => text,
        };
    }

    /// <summary>The name of a country in <paramref name="culture"/>; the code when it is none.</summary>
    public static string CountryName(string code, CultureInfo culture)
    {
        if (!CountryList.Contains(code))
        {
            return code;
        }

        // RegionInfo names a country in the UI culture
        var previous = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = culture;
            return new RegionInfo(code).DisplayName;
        }
        catch (ArgumentException)
        {
            return code;
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }

    /// <summary>The consent stored in <paramref name="value"/>; null when it is none.</summary>
    public static ConsentValue? Consent(JsonNode? value)
    {
        try
        {
            return value is JsonObject consent
                && consent["accepted"] is JsonValue accepted && accepted.TryGetValue<bool>(out var yes)
                && consent["at"] is JsonValue at && at.TryGetValue<string>(out var atText)
                && DateTimeOffset.TryParse(atText, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var when)
                && consent["version"] is JsonValue version && version.TryGetValue<int>(out var number)
                ? new ConsentValue(yes, when.ToUniversalTime(), number)
                : null;
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }

    /// <summary>The stored form of a consent: accepted or not, when (UTC, to the second) and the version of the text.</summary>
    public static JsonNode Stamp(bool accepted, int version, DateTimeOffset now) => ToJson(new ConsentValue(accepted, now, version));

    /// <summary>The stored form of <paramref name="consent"/>.</summary>
    public static JsonNode ToJson(ConsentValue consent) => new JsonObject
    {
        ["accepted"] = consent.Accepted,
        ["at"] = consent.At.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture),
        ["version"] = consent.Version,
    };

    /// <summary>A consent as exports write it, to the second as stored: "Accepted on 2026-12-13 10:15:30 UTC, version 2" or "Not accepted on …".</summary>
    public static string ConsentText(ConsentValue consent) => string.Create(CultureInfo.InvariantCulture,
        $"{(consent.Accepted ? "Accepted" : "Not accepted")} on {consent.At.UtcDateTime:yyyy-MM-dd HH:mm:ss} UTC, version {consent.Version}");

    /// <summary>Reads <see cref="ConsentText"/> (any case, seconds optional); blank reads as no consent. False for any other text.</summary>
    public static bool TryParseConsentText(string? text, out ConsentValue? consent)
    {
        consent = null;
        if (string.IsNullOrWhiteSpace(text))
        {
            return true;
        }

        var match = ConsentTextRule().Match(text.Trim());
        if (!match.Success
            || !DateTime.TryParseExact(match.Groups["at"].Value, ["yyyy-MM-dd HH:mm:ss", "yyyy-MM-dd HH:mm"], CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var at)
            || !int.TryParse(match.Groups["version"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var version))
        {
            return false;
        }

        consent = new ConsentValue(match.Groups["state"].Value.Equals("accepted", StringComparison.OrdinalIgnoreCase), new DateTimeOffset(at, TimeSpan.Zero), version);
        return true;
    }

    /// <summary>The label without its link brackets.</summary>
    public static string PlainLabel(string label) => label.Replace("[", string.Empty, StringComparison.Ordinal).Replace("]", string.Empty, StringComparison.Ordinal);

    /// <summary>The label around its link text in square brackets; without brackets the whole label and no link.</summary>
    public static (string Before, string? Link, string After) SplitLink(string label)
    {
        var open = label.IndexOf('[', StringComparison.Ordinal);
        var close = open < 0 ? -1 : label.IndexOf(']', open + 1);
        return close < 0 ? (label, null, string.Empty) : (label[..open], label[(open + 1)..close], label[(close + 1)..]);
    }

    internal static bool IsTrue(JsonNode? value) => value is JsonValue v && v.TryGetValue<bool>(out var flag) && flag;

    [GeneratedRegex(@"^(?<state>accepted|not accepted) on (?<at>\d{4}-\d{2}-\d{2} \d{2}:\d{2}(:\d{2})?) UTC, version (?<version>\d{1,9})$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ConsentTextRule();
}
