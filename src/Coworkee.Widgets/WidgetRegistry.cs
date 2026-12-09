using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using System.Text.RegularExpressions;

namespace Coworkee.Widgets;

/// <summary>The widgets of an app: each one becomes a custom element; the server builds the manifest from the same registry.</summary>
public sealed partial class WidgetRegistry
{
    private readonly List<WidgetRegistration> _all = [];
    private IJsonTypeInfoResolver _resolver = CoworkeeWidgetsJson.Default;
    private JsonSerializerOptions? _json;

    public IReadOnlyList<WidgetRegistration> All => _all;

    /// <summary>Serializes events and JSON attributes: the app's context (<see cref="UseJson"/>) combined with the library's.</summary>
    public JsonSerializerOptions JsonOptions => _json ??= new(JsonSerializerDefaults.Web) { TypeInfoResolver = _resolver };

    /// <summary>
    /// Whether <paramref name="tag"/> can name a widget: ASCII lower case letters, digits and hyphens, a letter first and a hyphen inside
    /// (<c>cw-shipment-list</c>). Pages are read with the same grammar, so no other name can hide a tag in an attribute value.
    /// </summary>
    public static bool IsTag(string? tag) => tag is not null && TagName().IsMatch(tag);

    /// <summary>Registers <typeparamref name="TComponent"/> as custom element <paramref name="tag"/> (<see cref="IsTag"/>, e.g. <c>cw-shipment-list</c>).</summary>
    public WidgetRegistry Add<[DynamicallyAccessedMembers(WidgetRegistration.ComponentMembers)] TComponent>(string tag, Action<WidgetOptionsBuilder>? configure = null)
        where TComponent : CoworkeeWidget
    {
        if (!IsTag(tag))
            throw new ArgumentException($"The tag '{tag}' of a custom element needs lower case ASCII letters, digits and a hyphen, a letter first, e.g. cw-list.", nameof(tag));
        if (_all.Exists(w => string.Equals(w.Tag, tag, StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException($"The widget tag '{tag}' is registered twice.");

        var options = new WidgetOptionsBuilder();
        configure?.Invoke(options);
        _all.Add(options.Build(tag, typeof(TComponent)));
        return this;
    }

    /// <summary>
    /// The app's source-generated JSON context for its event records and JSON parameters, so they survive trimming. It is combined with the
    /// library's context, so the library's own events stay serializable.
    /// </summary>
    public WidgetRegistry UseJson(IJsonTypeInfoResolver resolver)
    {
        _resolver = JsonTypeInfoResolver.Combine(resolver, CoworkeeWidgetsJson.Default);
        _json = null;
        return this;
    }

    // no IgnoreCase: it lets the Kelvin sign pass for k
    [GeneratedRegex("^[a-z][a-z0-9]*-[a-z0-9-]*$")]
    private static partial Regex TagName();
}
