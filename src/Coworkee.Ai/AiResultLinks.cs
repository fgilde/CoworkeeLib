using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Coworkee.Contracts;

namespace Coworkee.Ai;

/// <summary>Adds the page of a tool's result (<see cref="EntityPageAttribute"/> on the result type, else on the request) to what the model gets as <c>link</c>.</summary>
internal static partial class AiResultLinks
{
    public static string With(string output, object? value, object request)
    {
        if (Link(value, request) is not { } link)
        {
            return output;
        }

        JsonNode? parsed;
        try
        {
            parsed = JsonNode.Parse(output);
        }
        catch (JsonException)
        {
            parsed = JsonValue.Create(output);
        }

        if (parsed is not JsonObject result)
        {
            result = new JsonObject { ["result"] = parsed };
        }

        result["link"] = link;
        return result.ToJsonString();
    }

    private static string? Link(object? value, object request)
    {
        var template = value?.GetType().GetCustomAttribute<EntityPageAttribute>()?.Template ?? request.GetType().GetCustomAttribute<EntityPageAttribute>()?.Template;
        if (template is null)
        {
            return null;
        }

        var missing = false;
        var link = Placeholder().Replace(template, match =>
        {
            var name = match.Groups[1].Value;
            // {Result} is the result itself (the id a create returns)
            var found = string.Equals(name, "Result", StringComparison.OrdinalIgnoreCase) && value is not null && Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture) is { Length: > 0 }
                ? value
                : Property(value, name) ?? Property(request, name);
            missing |= found is null;
            return Uri.EscapeDataString(Convert.ToString(found, System.Globalization.CultureInfo.InvariantCulture) ?? string.Empty);
        });
        return missing ? null : link;
    }

    private static object? Property(object? source, string name) =>
        source?.GetType().GetProperty(name, BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase)?.GetValue(source) is { } found
        && found.ToString() is { Length: > 0 } ? found : null;

    [GeneratedRegex(@"\{(\w+)\}")]
    private static partial Regex Placeholder();
}
