using System.Collections.Concurrent;
using System.Globalization;
using System.Reflection;
using System.Text.Json;
using Coworkee.Client.Blazor.Components.Editors;
using Coworkee.Client.Blazor.Localization;
using Coworkee.Contracts.Widgets;
using Microsoft.AspNetCore.Components;
using MudBlazor;
using MudBlazor.Extensions.Components;
using MudBlazor.Extensions.Components.ObjectEdit;
using MudBlazor.Extensions.Components.ObjectEdit.Options;
using Nextended.Core.Helper;

namespace Coworkee.Client.Blazor.Components.Widgets;

/// <summary>
/// The attributes of a widget (its manifest parameters) in a MudExObjectEdit: a type built at runtime with a property per parameter, edited as text,
/// number, switch, select of the choices or JSON editor, labelled with the parameter's name and described by its description. <see cref="Values"/> are
/// keyed by the parameters' names and hold string, double?, bool, the choice's name or a <see cref="JsonElement"/>; <see cref="WidgetSnippet"/> writes
/// them as HTML.
/// </summary>
public partial class WidgetPropertyEditor
{
    private static readonly ConcurrentDictionary<string, Type> Types = new(StringComparer.Ordinal);
    private static readonly PropertyResetSettings NoReset = new() { AllowReset = false };

    private WidgetDto? _widget;
    private IReadOnlyDictionary<string, object?>? _shown;
    private object? _model;
    private ObjectEditMeta<object>? _meta;
    private int _revision;

    [Inject] private CoworkeeLocalizer L { get; set; } = null!;

    [Parameter, EditorRequired] public WidgetDto Widget { get; set; } = null!;

    /// <summary>The values by parameter name; a parameter without a value starts at its default.</summary>
    [Parameter] public IReadOnlyDictionary<string, object?> Values { get; set; } = new Dictionary<string, object?>();

    /// <summary>Every edit, with the values of all parameters.</summary>
    [Parameter] public EventCallback<IReadOnlyDictionary<string, object?>> ValuesChanged { get; set; }

    /// <summary>
    /// The values of an existing element's attributes (names as the manifest writes them, case-insensitive), read by the loader's rules; parameters
    /// without an attribute get their defaults, a malformed JSON attribute too.
    /// </summary>
    public static IReadOnlyDictionary<string, object?> FromAttributes(WidgetDto widget, IReadOnlyDictionary<string, string?> attributes)
    {
        var byName = new Dictionary<string, string?>(attributes, StringComparer.OrdinalIgnoreCase);
        var values = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (var parameter in widget.Parameters)
        {
            values[parameter.Name] = byName.TryGetValue(parameter.Attribute, out var text) && TryParse(parameter, text, out var parsed) ? parsed : DefaultOf(parameter);
        }

        return values;
    }

    // the manifest default of a parameter as an editor value
    private static object? DefaultOf(WidgetParameterDto parameter) => parameter.Default switch
    {
        null or { ValueKind: JsonValueKind.Null or JsonValueKind.Undefined } => parameter.Type == "boolean" ? false : null,
        { } json when parameter.Type == "json" => json,
        { ValueKind: JsonValueKind.True } => true,
        { ValueKind: JsonValueKind.False } => false,
        { ValueKind: JsonValueKind.Number } number => number.GetDouble(),
        { ValueKind: JsonValueKind.String } text => text.GetString(),
        { } other => other.GetRawText(),
    };

    // false: the attribute says nothing the loader would use (a malformed number, an unknown choice, broken JSON)
    private static bool TryParse(WidgetParameterDto parameter, string? text, out object? value)
    {
        switch (parameter.Type)
        {
            case "boolean":
                value = WidgetAttributes.ParseBoolean(true, text);
                return true;
            case "number":
                value = WidgetAttributes.ParseNumber(text);
                return value is not null;
            case "enum":
                value = WidgetAttributes.MatchChoice(text, parameter.Choices ?? []);
                return value is not null;
            case "json":
                return TryJson(text, out value);
            default:
                value = text;
                return true;
        }
    }

    private static bool TryJson(string? text, out object? value)
    {
        value = null;
        if (string.IsNullOrWhiteSpace(text))
        {
            return true;
        }

        try
        {
            using var document = JsonDocument.Parse(text);
            value = document.RootElement.Clone();
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    protected override void OnParametersSet()
    {
        // the values handed back after an edit are the ones this editor holds: no rebuild, the focus stays
        if (ReferenceEquals(_widget, Widget) && ReferenceEquals(_shown, Values))
        {
            return;
        }

        _widget = Widget;
        _shown = Values;
        var type = Types.GetOrAdd(string.Join('|', Widget.Parameters.Select(p => $"{p.Name}:{p.Type}")), _ => BuildType(Widget.Parameters));
        _model = Activator.CreateInstance(type)!;
        foreach (var parameter in Widget.Parameters)
        {
            Property(parameter).SetValue(_model, ToModel(parameter, Values.TryGetValue(parameter.Name, out var value) ? value : DefaultOf(parameter)));
        }

        _meta = _model.ObjectEditMeta(Configure);
        _revision++;
    }

#pragma warning disable BL0005 // MudEx configures the rendered editors through these instances
    private void Configure(ObjectEditMeta<object> meta)
    {
        meta.WrapEachInMudItem(i => i.xs = 12);
        foreach (var parameter in Widget.Parameters)
        {
            // PageSize as "Page size", translated when the app's texts have it
            var label = L[Localization.PropertyLabels.Humanize(parameter.Name)];
            var property = meta.Property(parameter.Name)!.WithLabel(label).WithResetOptions(NoReset);
            if (parameter.Description is { Length: > 0 } description)
            {
                property.WithDescription(description);
            }

            switch (parameter.Type)
            {
                case "boolean":
                    property.RenderWith<MudSwitch<bool>, bool>(s => s.Value, s =>
                    {
                        s.Label = label;
                        s.Color = Color.Primary;
                    });
                    break;
                case "enum":
                    var choices = parameter.Choices ?? [];
                    var nullable = parameter.Nullable;
                    property.RenderWith<MudExSelect<string>, string?>(s => s.Value, s =>
                    {
                        s.ItemCollection = [.. nullable ? [string.Empty] : Array.Empty<string>(), .. choices];
                        s.ToStringFunc = choice => string.IsNullOrEmpty(choice) ? L["None"] : choice;
                    });
                    break;
                case "json":
                    property.RenderWith<CodeEditor, string?>(e => e.Value, e =>
                    {
                        e.Language = "json";
                        e.Label = label;
                        e.Height = "160px";
                    });
                    break;
            }
        }
    }
#pragma warning restore BL0005

    private async Task ChangedAsync()
    {
        var values = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (var parameter in Widget.Parameters)
        {
            var edited = Property(parameter).GetValue(_model);
            values[parameter.Name] = parameter.Type switch
            {
                // JSON that does not parse yet (typing) keeps the last value that did
                "json" => TryJson(edited as string, out var json) ? json : _shown?.GetValueOrDefault(parameter.Name),
                "string" or "enum" => edited is string { Length: > 0 } text ? text : null,
                _ => edited,
            };
        }

        _shown = values;
        await ValuesChanged.InvokeAsync(values);
    }

    private PropertyInfo Property(WidgetParameterDto parameter) => _model!.GetType().GetProperty(parameter.Name)!;

    private static object? ToModel(WidgetParameterDto parameter, object? value) => parameter.Type switch
    {
        "boolean" => value is true,
        "number" => value is null ? null : Convert.ToDouble(value, CultureInfo.InvariantCulture),
        "json" => WidgetAttributes.Format("json", value),
        _ => value?.ToString(),
    };

    private static Type BuildType(IEnumerable<WidgetParameterDto> parameters)
    {
        var builder = new TypeExtender($"Widget_{Guid.NewGuid():N}");
        foreach (var parameter in parameters)
        {
            builder.AddProperty(parameter.Name, parameter.Type switch
            {
                "boolean" => typeof(bool),
                "number" => typeof(double?),
                _ => typeof(string),
            });
        }

        return builder.FetchType();
    }
}
