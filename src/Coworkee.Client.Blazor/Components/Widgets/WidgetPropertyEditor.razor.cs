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
/// them as HTML. With <see cref="Sets"/> a parameter of format <see cref="WidgetFormats.ODataSet"/> picks one of them and one of format
/// <see cref="WidgetFormats.ODataColumns"/> picks properties of the chosen set, in the order they are picked. One of format
/// <see cref="WidgetFormats.Languages"/> picks languages switched on in the app, in the order they are picked.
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

    /// <summary>The OData sets the user may read with their properties (<see cref="WidgetsInfoDto.Columns"/>); null: sets and columns are typed.</summary>
    [Parameter] public IReadOnlyDictionary<string, IReadOnlyList<string>>? Sets { get; set; }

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
        Build();
    }

    private void Build()
    {
        var type = Types.GetOrAdd(string.Join('|', Widget.Parameters.Select(p => $"{p.Name}:{p.Type}")), _ => BuildType(Widget.Parameters));
        _model = Activator.CreateInstance(type)!;
        foreach (var parameter in Widget.Parameters)
        {
            Property(parameter).SetValue(_model, ToModel(parameter, _shown!.TryGetValue(parameter.Name, out var value) ? value : DefaultOf(parameter)));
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

            if (Sets is { } sets && parameter.Type == "string" && DataSource(parameter, property, sets))
            {
                continue;
            }

            if (parameter.Type == "string" && parameter.Format == WidgetFormats.Languages && L.Languages.Count > 0)
            {
                Languages(parameter, property);
                continue;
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

    // a set from those the user may read, columns from the chosen set's properties; a value no longer offered stays chosen, so nothing is lost unseen
    private bool DataSource(WidgetParameterDto parameter, ObjectEditPropertyMeta property, IReadOnlyDictionary<string, IReadOnlyList<string>> sets)
    {
        if (parameter.Format == WidgetFormats.ODataSet)
        {
            var current = Property(parameter).GetValue(_model) as string;
            property.RenderWith<MudExSelect<string>, string?>(s => s.Value, s =>
            {
                s.ItemCollection = [.. sets.Keys.Append(current).OfType<string>().Where(n => n.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase)];
                s.Clearable = parameter.Nullable;
            });
            return true;
        }

        if (WidgetFormats.ColumnsOf(parameter.Format) is not { } setAttribute)
        {
            return false;
        }

        var set = Widget.Parameters.FirstOrDefault(p => string.Equals(p.Attribute, setAttribute, StringComparison.OrdinalIgnoreCase)) is { } setParameter
            ? Property(setParameter).GetValue(_model) as string
            : null;
        var chosen = Names(Property(parameter).GetValue(_model) as string);
        var offered = set is not null && sets.TryGetValue(set, out var columns) ? columns : [];
        if (parameter.Format!.StartsWith(WidgetFormats.ODataGroups, StringComparison.Ordinal))
        {
            // groups of columns: a builder (name and columns per group) writing "Group A:Name,Price;Group B:Notes"; columns written before stay offered
            property.RenderWith<WidgetGroupsBuilder, string?>(b => b.Value, b =>
            {
                b.Offered = [.. offered.Concat(WidgetFormats.ParseGroups(Property(parameter).GetValue(_model) as string).SelectMany(g => g.Columns)).Distinct(StringComparer.Ordinal)];
                b.Disabled = string.IsNullOrEmpty(set);
            });
            return true;
        }

        property.RenderWith<MudExSelect<string>, string?, IEnumerable<string>?>(s => s.SelectedValues, s =>
        {
            s.MultiSelection = true;
            s.ValuePresenter = MudBlazor.Extensions.Options.ValuePresenter.Chip;
            s.ItemCollection = [.. offered.Concat(chosen).Distinct(StringComparer.Ordinal)];
            s.Disabled = string.IsNullOrEmpty(set);
        }, toFieldTypeConverter: text => Names(text), toPropertyTypeConverter: picked => Ordered(Property(parameter).GetValue(_model) as string, picked));
        return true;
    }

    // the app's languages, each in its own name; a code no longer switched on stays chosen, so nothing is lost unseen
    private void Languages(WidgetParameterDto parameter, ObjectEditPropertyMeta property)
    {
        var names = L.Languages.ToDictionary(l => l.Culture, l => l.Name, StringComparer.OrdinalIgnoreCase);
        var chosen = Names(Property(parameter).GetValue(_model) as string);
        property.RenderWith<MudExSelect<string>, string?, IEnumerable<string>?>(s => s.SelectedValues, s =>
        {
            s.MultiSelection = true;
            s.ValuePresenter = MudBlazor.Extensions.Options.ValuePresenter.Chip;
            s.ItemCollection = [.. L.Languages.Select(l => l.Culture).Concat(chosen).Distinct(StringComparer.OrdinalIgnoreCase)];
            s.ToStringFunc = culture => culture is not null && names.TryGetValue(culture, out var name) ? name : culture ?? string.Empty;
        }, toFieldTypeConverter: text => Names(text), toPropertyTypeConverter: picked => Ordered(Property(parameter).GetValue(_model) as string, picked));
    }
#pragma warning restore BL0005

    private static string[] Names(string? list) => list?.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries) ?? [];

    /// <summary>The picked columns as the attribute's list: those picked before keep their place, new ones go to the end; none gives null (every column).</summary>
    internal static string? Ordered(string? before, IEnumerable<string>? picked)
    {
        var now = (picked ?? []).ToList();
        var order = Names(before).Where(now.Contains).Concat(now.Where(n => !Names(before).Contains(n))).Distinct().ToList();
        return order.Count == 0 ? null : string.Join(',', order);
    }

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

        // another set: its columns are others, the chosen ones go and the pickers show the new set's. "" and none are the same set: typing in
        // another field rebuilds nothing (the form would lose the focus)
        bool SetChanged(WidgetParameterDto set) => set.Format == WidgetFormats.ODataSet
            && !string.Equals(Text(values[set.Name]), Text(_shown?.GetValueOrDefault(set.Name) ?? DefaultOf(set)), StringComparison.Ordinal);
        var setChanged = Sets is not null && Widget.Parameters.Any(SetChanged);
        if (setChanged)
        {
            foreach (var columns in Widget.Parameters.Where(p => WidgetFormats.ColumnsOf(p.Format) is { } set
                && Widget.Parameters.Any(s => string.Equals(s.Attribute, set, StringComparison.OrdinalIgnoreCase) && SetChanged(s))))
            {
                if (columns.Format!.StartsWith(WidgetFormats.ODataGroups, StringComparison.Ordinal))
                {
                    // groups keep what the new set still has: only columns it does not know go
                    var setName = Widget.Parameters.First(s => string.Equals(s.Attribute, WidgetFormats.ColumnsOf(columns.Format), StringComparison.OrdinalIgnoreCase));
                    var known = Text(values[setName.Name]) is { } chosen && Sets!.TryGetValue(chosen, out var offered) ? offered : [];
                    values[columns.Name] = WidgetFormats.FormatGroups(WidgetFormats.ParseGroups(Text(values[columns.Name]))
                        .Select(g => (g.Name, g.Columns.Where(c => known.Contains(c, StringComparer.Ordinal)))));
                }
                else
                {
                    values[columns.Name] = null;
                }
            }
        }

        _shown = values;
        if (setChanged)
        {
            Build();
        }

        await ValuesChanged.InvokeAsync(values);
    }

    private static string? Text(object? value) => value as string is { Length: > 0 } text ? text : null;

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
