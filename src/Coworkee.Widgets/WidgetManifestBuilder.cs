using System.ComponentModel;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using Coworkee.Contracts.Widgets;
using Microsoft.AspNetCore.Components;

namespace Coworkee.Widgets;

/// <summary>The manifest of a registry: what the loader loads and, per widget, its attributes, events and CSS parts.</summary>
public static class WidgetManifestBuilder
{
    // defaults are read on the server, where reflection is allowed; enums by name like the attributes
    private static readonly JsonSerializerOptions Defaults = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    // css next to the loader (the widgets app's own file); MudBlazor's script at the API's root, where the API host serves the static files of the
    // widgets app's packages (_content/*), not under the widgets app's base path
    public static WidgetManifestDto Build(WidgetRegistry registry) =>
        new(["css/widgets.css"], ["/_content/MudBlazor/MudBlazor.min.js"], "cw-overlay", registry.All.Select(Widget).ToList());

    /// <summary>The parameters a page can set by attribute, with their manifest type (<c>string|number|boolean|enum|json</c>).</summary>
    internal static IEnumerable<(PropertyInfo Property, string Type)> Parameters(Type component) =>
        component.GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(p => p.CanWrite && p.GetCustomAttribute<ParameterAttribute>() is { CaptureUnmatchedValues: false } && !IsCallback(p.PropertyType))
            .Select(p => (p, TypeOf(p.PropertyType)));

    private static WidgetDto Widget(WidgetRegistration widget)
    {
        var instance = Activator.CreateInstance(widget.Component);
        var parameters = Parameters(widget.Component)
            .Select(p => Parameter(p.Property, p.Type, WidgetAttributes.Kebab(p.Property.Name), p.Property.GetValue(instance)))
            .ToList();
        var events = widget.Events
            .Select(e => new WidgetEventDto(WidgetEventName.Of(e), e.GetProperties(BindingFlags.Public | BindingFlags.Instance)
                .Select(f => Parameter(f, TypeOf(f.PropertyType), JsonNamingPolicy.CamelCase.ConvertName(f.Name), null))
                .ToList()))
            .ToList();
        var cssParts = widget.Component.GetCustomAttributes<WidgetCssPartAttribute>().Select(a => a.Name).ToList();
        return new WidgetDto(widget.Tag, widget.Title, widget.Group, widget.Description, widget.Auth.ToString(), widget.SubmitRequires.ToString(),
            parameters, events, cssParts);
    }

    private static WidgetParameterDto Parameter(PropertyInfo property, string type, string attribute, object? value)
    {
        var enumType = Nullable.GetUnderlyingType(property.PropertyType) ?? property.PropertyType;
        return new WidgetParameterDto(
            property.Name,
            attribute,
            type,
            new NullabilityInfoContext().Create(property).WriteState == NullabilityState.Nullable,
            property.GetCustomAttribute<DescriptionAttribute>()?.Description,
            value is null ? null : JsonSerializer.SerializeToElement(value, property.PropertyType, Defaults),
            type == "enum" ? Enum.GetNames(enumType) : null,
            type == "enum" ? [.. Enum.GetNames(enumType).Select(n => Convert.ToInt64(Enum.Parse(enumType, n), System.Globalization.CultureInfo.InvariantCulture))] : null,
            property.GetCustomAttribute<WidgetFormatAttribute>()?.Format ?? (enumType == typeof(Guid) ? WidgetFormats.Guid : null));
    }

    private static string TypeOf(Type type)
    {
        var t = Nullable.GetUnderlyingType(type) ?? type;
        return t switch
        {
            // a key is plain text in the attribute (product-id="1b4e…"), not a JSON string in quotes
            _ when t == typeof(string) || t == typeof(Guid) => "string",
            _ when t == typeof(bool) => "boolean",
            _ when t.IsEnum => "enum",
            _ when t == typeof(int) || t == typeof(long) || t == typeof(short) || t == typeof(byte) || t == typeof(double) || t == typeof(float)
                || t == typeof(decimal) || t == typeof(uint) || t == typeof(ulong) || t == typeof(ushort) || t == typeof(sbyte) => "number",
            _ => "json",
        };
    }

    private static bool IsCallback(Type type) =>
        typeof(Delegate).IsAssignableFrom(type) || type == typeof(EventCallback) || (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(EventCallback<>));
}
