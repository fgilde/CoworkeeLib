using System.Globalization;
using System.Text.Json;
using Coworkee.Contracts.Widgets;

namespace Coworkee.Widgets;

/// <summary>The loader's <c>parse</c> in .NET: the attributes of a widget element as component parameters, for widgets rendered by the app.</summary>
public static class WidgetAttributeMapper
{
    /// <summary>
    /// Parameters of the attributes present (kebab-cased names, case-insensitive); unknown attributes are ignored. <c>Error</c> names a
    /// malformed JSON attribute or one whose type the JSON options cannot read; it is left out. The parameters never hold a key the component
    /// lacks, and a broken attribute never throws.
    /// </summary>
    public static (IReadOnlyDictionary<string, object?> Parameters, string? Error) ToParameters(WidgetRegistration widget,
        IReadOnlyDictionary<string, string?> attributes, JsonSerializerOptions json)
    {
        var byName = new Dictionary<string, string?>(attributes, StringComparer.OrdinalIgnoreCase);
        var parameters = new Dictionary<string, object?>(StringComparer.Ordinal);
        string? error = null;
        foreach (var (property, type) in WidgetManifestBuilder.Parameters(widget.Component))
        {
            var attribute = WidgetAttributes.Kebab(property.Name);
            if (!byName.TryGetValue(attribute, out var value)) continue;

            var target = Nullable.GetUnderlyingType(property.PropertyType) ?? property.PropertyType;
            var nullable = !property.PropertyType.IsValueType || target != property.PropertyType;
            object? parsed;
            switch (type)
            {
                case "boolean":
                    parsed = WidgetAttributes.ParseBoolean(true, value);
                    break;
                case "number":
                    parsed = Number(WidgetAttributes.ParseNumber(value), target);
                    break;
                case "enum":
                    parsed = WidgetAttributes.MatchChoice(value, Enum.GetNames(target)) is { } name ? Enum.Parse(target, name) : null;
                    break;
                case "json":
                    // a type the JSON context does not know (NotSupportedException) is as broken as malformed JSON: the attribute is left out, the page renders
                    if (string.IsNullOrWhiteSpace(value))
                    {
                        parsed = null;
                        break;
                    }

                    try
                    {
                        if (!json.TryGetTypeInfo(property.PropertyType, out var info))
                        {
                            error ??= attribute;
                            continue;
                        }

                        parsed = JsonSerializer.Deserialize(value, info);
                    }
                    catch (Exception exception) when (exception is JsonException or NotSupportedException)
                    {
                        error ??= attribute;
                        continue;
                    }

                    break;
                case "string" when target == typeof(Guid):
                    if (string.IsNullOrWhiteSpace(value))
                    {
                        parsed = null;
                        break;
                    }

                    if (!Guid.TryParse(value, out var key))
                    {
                        error ??= attribute;
                        continue;
                    }

                    parsed = key;
                    break;
                default:
                    parsed = value;
                    break;
            }

            if (parsed is not null || nullable) parameters[property.Name] = parsed;
        }

        return (parameters, error);
    }

    private static object? Number(double? number, Type target)
    {
        try
        {
            return number is null ? null : Convert.ChangeType(number.Value, target, CultureInfo.InvariantCulture);
        }
        catch (OverflowException)
        {
            return null;
        }
    }
}
