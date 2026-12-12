using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Coworkee.Contracts;

namespace Coworkee.Ai;

/// <summary>
/// Adds the page of a tool's result (<see cref="EntityPageAttribute"/> on the result type, else on the request) to what the model gets as <c>link</c>.
/// Placeholders are filled from the output the model gets, after the response filters, so a hidden property never reaches it through a link.
/// </summary>
internal static partial class AiResultLinks
{
    /// <summary><paramref name="output"/> is the result as the model gets it (shaped JSON, or a plain text without a result).</summary>
    public static string With(string output, Type? resultType, object request)
    {
        var template = resultType?.GetCustomAttribute<EntityPageAttribute>()?.Template ?? request.GetType().GetCustomAttribute<EntityPageAttribute>()?.Template;
        if (template is null)
        {
            return output;
        }

        JsonNode? parsed;
        try
        {
            parsed = resultType is null ? null : JsonNode.Parse(output);
        }
        catch (JsonException)
        {
            parsed = JsonValue.Create(output);
        }

        if (Link(template, parsed, request) is not { } link)
        {
            return output;
        }

        if (parsed is not JsonObject result)
        {
            result = new JsonObject { ["result"] = parsed ?? JsonValue.Create(output) };
        }

        result["link"] = link;
        return result.ToJsonString();
    }

    private static string? Link(string template, JsonNode? result, object request)
    {
        var missing = false;
        var link = Placeholder().Replace(template, match =>
        {
            var name = match.Groups[1].Value;
            // {Result} is the result itself (the id a create returns)
            var found = (string.Equals(name, "Result", StringComparison.OrdinalIgnoreCase) && result is JsonValue value ? Text(value) : null)
                ?? (result as JsonObject)?.FirstOrDefault(p => string.Equals(p.Key, name, StringComparison.OrdinalIgnoreCase)).Value switch
                {
                    JsonValue property => Text(property),
                    _ => null,
                }
                ?? Property(request, name);
            missing |= found is null;
            return Uri.EscapeDataString(found ?? string.Empty);
        });
        return missing ? null : link;
    }

    private static string? Text(JsonValue value) =>
        (value.GetValueKind() == JsonValueKind.String ? value.GetValue<string>() : value.ToJsonString()) is { Length: > 0 } text && value.GetValueKind() != JsonValueKind.Null ? text : null;

    private static string? Property(object source, string name) =>
        Convert.ToString(source.GetType().GetProperty(name, BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase)?.GetValue(source), System.Globalization.CultureInfo.InvariantCulture)
            is { Length: > 0 } found ? found : null;

    [GeneratedRegex(@"\{(\w+)\}")]
    private static partial Regex Placeholder();
}
