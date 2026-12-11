using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text;
using Coworkee.Contracts.Widgets;
using Microsoft.Extensions.Localization;

namespace Coworkee.Widgets.Library;

/// <summary>Reading OData rows for the library widgets: query strings, keys, labels and values as text.</summary>
internal static class LibraryWidgetData
{
    /// <summary>A read that failed on the way or on the server.</summary>
    public const string Failed = "The data could not be loaded.";

    /// <summary>
    /// The text for a read the API refused because of the attributes: 404, no set of that name (<c>{0}</c>); 400, a column, filter or order the set does
    /// not have. Null for any other status.
    /// </summary>
    public static string? Refusal(System.Net.HttpStatusCode status) => status switch
    {
        System.Net.HttpStatusCode.NotFound => "There is no data set {0}.",
        System.Net.HttpStatusCode.BadRequest => "The data set {0} has no such column, or the filter or order is not valid.",
        _ => null,
    };

    /// <summary>A list of the page (<c>"Name, Price"</c>) as names.</summary>
    public static string[] Names(string? list) => list?.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries) ?? [];

    /// <summary><c>?a=1&amp;b=2</c> of the options with a value, each value escaped; empty without any.</summary>
    public static string Query(params (string Name, string? Value)[] options) =>
        options.Where(o => !string.IsNullOrEmpty(o.Value)).Select(o => o.Name + "=" + Uri.EscapeDataString(o.Value!)).ToList() is { Count: > 0 } parts
            ? "?" + string.Join('&', parts)
            : "";

    /// <summary>The key in an OData address: numbers and GUIDs as they are, any other text quoted.</summary>
    // ponytail: the kind of key is read from the text, so a text key of digits only ("00123") goes out as a number; carry the JSON kind of the
    // row's Id along when a set with such keys needs cw-record
    public static string KeyLiteral(string id) =>
        long.TryParse(id, NumberStyles.Integer, CultureInfo.InvariantCulture, out _) ? Uri.EscapeDataString(id)
        : Guid.TryParse(id, out var guid) ? guid.ToString() // OData wants the plain form, also for {…} or (…) written in the attribute
        : "'" + Uri.EscapeDataString(id.Replace("'", "''", StringComparison.Ordinal)) + "'";

    /// <summary>The row's key: its <c>Id</c> property; null when the row has none (not among the selected columns).</summary>
    public static string? Key(JsonElement row)
    {
        foreach (var name in (string[])["Id", "id", "ID"])
            if (row.ValueKind == JsonValueKind.Object && row.TryGetProperty(name, out var id))
                return id.ValueKind switch { JsonValueKind.String => id.GetString(), JsonValueKind.Number => id.GetRawText(), _ => null };
        return null;
    }

    /// <summary>The properties of a row, without the OData annotations (<c>@odata.etag</c>).</summary>
    public static string[] Properties(JsonElement row) =>
        row.ValueKind == JsonValueKind.Object ? [.. row.EnumerateObject().Select(p => p.Name).Where(n => !n.Contains('@', StringComparison.Ordinal))] : [];

    /// <summary><c>UnitPrice</c> as <c>Unit price</c>, translated when the app's texts have it.</summary>
    public static string Label(string name, IStringLocalizer l) => l[Words(name)].Value;

    /// <summary>A value as text in <paramref name="culture"/>: times in the browser's zone, numbers with its decimal separator, yes/no.</summary>
    public static string Format(JsonElement row, string name, CultureInfo culture, IStringLocalizer l)
    {
        if (row.ValueKind != JsonValueKind.Object || !row.TryGetProperty(name, out var value)) return "";
        return value.ValueKind switch
        {
            JsonValueKind.String when value.GetString() is { Length: > 10 } text && text[10] == 'T'
                && DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var at) => at.ToLocalTime().ToString("g", culture),
            JsonValueKind.String => value.GetString() ?? "",
            // without the trailing zeros of a column's scale (129.0000) and without group separators, which would split codes and years
            JsonValueKind.Number => value.TryGetDecimal(out var number) ? number.ToString("0.############################", culture) : value.GetRawText(),
            JsonValueKind.True => l["Yes"].Value,
            JsonValueKind.False => l["No"].Value,
            JsonValueKind.Null or JsonValueKind.Undefined => "",
            _ => value.GetRawText(),
        };
    }

    /// <summary>
    /// Each OData set with its entity type name (the realtime topic of its rows) from <c>GET api/v1/widgets</c>; null when the call fails.
    /// </summary>
    public static async Task<IReadOnlyDictionary<string, string>?> SetsAsync(HttpClient api)
    {
        try
        {
            var info = await api.GetFromJsonAsync("api/v1/widgets", CoworkeeWidgetsJson.Default.JsonElement);
            if (!info.TryGetProperty(JsonNamingPolicy.CamelCase.ConvertName(nameof(WidgetsInfoDto.Sets)), out var sets) || sets.ValueKind != JsonValueKind.Object) return null;
            return sets.EnumerateObject().Where(s => s.Value.ValueKind == JsonValueKind.String)
                .ToDictionary(s => s.Name, s => s.Value.GetString()!, StringComparer.OrdinalIgnoreCase);
        }
        catch (Exception exception) when (exception is HttpRequestException or JsonException or NotSupportedException or InvalidOperationException)
        {
            return null;
        }
    }

    // an upper-case letter that starts a word inside a name, not in an abbreviation (OrderID stays); a loop, not a Regex: that assembly costs the
    // widgets 37 KB of download
    private static string Words(string name)
    {
        var text = new StringBuilder(name.Length + 4);
        for (var i = 0; i < name.Length; i++)
        {
            var word = i > 0 && i + 1 < name.Length && char.IsAsciiLetterUpper(name[i]) && (char.IsAsciiLetterLower(name[i - 1]) || char.IsAsciiDigit(name[i - 1]))
                && char.IsAsciiLetterLower(name[i + 1]);
            text.Append(word ? " " + char.ToLowerInvariant(name[i]) : name[i]);
        }

        return text.ToString();
    }
}
