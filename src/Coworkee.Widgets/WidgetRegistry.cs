using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace Coworkee.Widgets;

/// <summary>The widgets of an app: each one becomes a custom element; the server builds the manifest from the same registry.</summary>
public sealed class WidgetRegistry
{
    private readonly List<WidgetRegistration> _all = [];
    private IJsonTypeInfoResolver _resolver = CoworkeeWidgetsJson.Default;
    private JsonSerializerOptions? _json;

    public IReadOnlyList<WidgetRegistration> All => _all;

    /// <summary>Serializes events and JSON attributes: the app's context (<see cref="UseJson"/>) combined with the library's.</summary>
    public JsonSerializerOptions JsonOptions => _json ??= new(JsonSerializerDefaults.Web) { TypeInfoResolver = _resolver };

    /// <summary>Registers <typeparamref name="TComponent"/> as custom element <paramref name="tag"/>, which needs a hyphen (<c>cw-shipment-list</c>).</summary>
    public WidgetRegistry Add<[DynamicallyAccessedMembers(WidgetRegistration.ComponentMembers)] TComponent>(string tag, Action<WidgetOptionsBuilder>? configure = null)
        where TComponent : CoworkeeWidget
    {
        if (string.IsNullOrWhiteSpace(tag) || !tag.Contains('-', StringComparison.Ordinal))
            throw new ArgumentException($"The tag '{tag}' of a custom element needs a hyphen, e.g. cw-{tag}.", nameof(tag));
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
}
