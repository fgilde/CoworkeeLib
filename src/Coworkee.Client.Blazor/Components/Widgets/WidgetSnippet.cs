using System.Text;
using System.Text.Json;
using Coworkee.Contracts.Widgets;

namespace Coworkee.Client.Blazor.Components.Widgets;

/// <summary>
/// The HTML a page needs for a widget: the loader's script tag and the widget's element with the attributes whose values differ from the defaults,
/// written as the loader reads them (<see cref="WidgetAttributes"/>). The values are keyed by the parameters' names (<c>PageSize</c>).
/// </summary>
public static class WidgetSnippet
{
    /// <summary>The script tag of the loader at <paramref name="baseUrl"/> (the widgets' address) with the chosen key, culture and theme, then <see cref="Tag"/>.</summary>
    public static string Build(string baseUrl, WidgetDto widget, IReadOnlyDictionary<string, object?> values, string? key, string? culture, string? theme) =>
        Script(baseUrl, key, culture, theme) + "\n" + Tag(widget, values);

    /// <summary>The loader's script tag at <paramref name="baseUrl"/> (the widgets' address), with <c>data-*</c> only for the given key, culture and theme.</summary>
    public static string Script(string baseUrl, string? key = null, string? culture = null, string? theme = null)
    {
        var script = new StringBuilder("<script src=\"").Append(Encode($"{baseUrl.TrimEnd('/')}/cw.js", '"')).Append('"');
        foreach (var (name, value) in new[] { ("data-key", key), ("data-culture", culture), ("data-theme", theme) })
        {
            if (!string.IsNullOrEmpty(value))
            {
                script.Append(' ').Append(name).Append("=\"").Append(Encode(value, '"')).Append('"');
            }
        }

        return script.Append("></script>").ToString();
    }

    /// <summary>
    /// The widget's element with exactly the attributes that differ from their defaults: booleans by presence (<c>dense</c>, or <c>dense="false"</c>
    /// against a default of true), JSON in single quotes, other values HTML-encoded in double quotes.
    /// </summary>
    public static string Tag(WidgetDto widget, IReadOnlyDictionary<string, object?> values)
    {
        var element = new StringBuilder("<").Append(widget.Tag);
        foreach (var (parameter, value) in Changed(widget, values))
        {
            element.Append(' ').Append(parameter.Attribute);
            if (parameter.Type == "boolean")
            {
                if (value is not true)
                {
                    element.Append("=\"false\"");
                }

                continue;
            }

            var quote = parameter.Type == "json" ? '\'' : '"';
            element.Append('=').Append(quote).Append(Encode(WidgetAttributes.Format(parameter.Type, value) ?? string.Empty, quote)).Append(quote);
        }

        return element.Append("></").Append(widget.Tag).Append('>').ToString();
    }

    /// <summary>The changed values by attribute name, for the preview frame (its <c>attrs</c>), which formats them by the same rules.</summary>
    public static IReadOnlyDictionary<string, object?> Attributes(WidgetDto widget, IReadOnlyDictionary<string, object?> values) =>
        Changed(widget, values).ToDictionary(c => c.Parameter.Attribute, c => c.Value, StringComparer.Ordinal);

    // null is "use the default" (a cleared field), never a value of its own; equal when the loader would read the same: the formatted texts, so 25 and
    // 25.0, or a record and its JSON, are one value
    private static IEnumerable<(WidgetParameterDto Parameter, object? Value)> Changed(WidgetDto widget, IReadOnlyDictionary<string, object?> values) =>
        widget.Parameters
            .Where(p => values.TryGetValue(p.Name, out var value) && value is not null and not JsonElement { ValueKind: JsonValueKind.Null or JsonValueKind.Undefined })
            .Select(p => (Parameter: p, Value: values[p.Name]))
            .Where(c => Text(c.Parameter, c.Value) != Text(c.Parameter, c.Parameter.Default));

    private static string? Text(WidgetParameterDto parameter, object? value) => parameter.Type switch
    {
        // false is a value of its own only against a default of true; absent reads as false
        "boolean" => value is true or JsonElement { ValueKind: JsonValueKind.True } ? "true" : "false",
        "json" => WidgetAttributes.Format("json", value) is { } json ? Compact(json) : null,
        _ => WidgetAttributes.Format(parameter.Type, value),
    };

    private static string Compact(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            return JsonSerializer.Serialize(document.RootElement);
        }
        catch (JsonException)
        {
            return json;
        }
    }

    private static string Encode(string text, char quote) =>
        text.Replace("&", "&amp;", StringComparison.Ordinal).Replace("<", "&lt;", StringComparison.Ordinal).Replace(">", "&gt;", StringComparison.Ordinal)
            .Replace(quote.ToString(), quote == '"' ? "&quot;" : "&#39;", StringComparison.Ordinal);
}
