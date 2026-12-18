using Coworkee.Client.Blazor.Components.Fields;
using Coworkee.Client.Blazor.Localization;
using Coworkee.Contracts.DynamicEntities;
using Microsoft.AspNetCore.Components;

namespace Coworkee.Client.Blazor.DynamicEntities.Components;

/// <summary>What the server refused of a save, per value (the name of a property, or <c>NameCurrency</c>); the inputs of the dialog show it.</summary>
public sealed class DynamicEditErrors
{
    private Dictionary<string, string> _messages = new(StringComparer.OrdinalIgnoreCase);

    public event Action? Changed;

    public string? Of(string name) => _messages.GetValueOrDefault(name);

    public void Set(IEnumerable<KeyValuePair<string, string>> messages)
    {
        _messages = new(messages, StringComparer.OrdinalIgnoreCase);
        Changed?.Invoke();
    }

    /// <summary>The user changed the value: its message goes.</summary>
    public void Clear(string name)
    {
        if (_messages.Remove(name))
        {
            Changed?.Invoke();
        }
    }
}

/// <summary>
/// The input of one value of a record in the edit dialog: a <see cref="FieldInput"/> of the property's type, or a <see cref="ReferencePicker"/>.
/// Works as a MudEx <c>RenderWith</c> editor; it shows what the server said about its value (<see cref="Errors"/>).
/// </summary>
public partial class DynamicField
{
    private DynamicEditErrors? _followed;

    [Inject] private CoworkeeLocalizer L { get; set; } = null!;

    [Parameter] public object? Value { get; set; }

    [Parameter] public EventCallback<object?> ValueChanged { get; set; }

    [Parameter, EditorRequired] public DynamicPropertyDefinition Property { get; set; } = null!;

    /// <summary>The name of the value: the property's, or <c>NameCurrency</c> for the currency of money.</summary>
    [Parameter, EditorRequired] public string Name { get; set; } = string.Empty;

    [Parameter] public string Label { get; set; } = string.Empty;

    [Parameter] public bool ReadOnly { get; set; }

    [Parameter] public DynamicEditErrors? Errors { get; set; }

    private string? Error => Errors?.Of(Name);

    private string? HelperText => Name == Property.Name && DynamicTexts.Of(Property.Descriptions, L, string.Empty) is { Length: > 0 } description ? description : null;

    // a warning does not hold a save up: no marker
    private bool Required => Name == Property.Name && Property.Required == RequiredMode.Block;

    private int? MaxLength => Name != Property.Name ? DynamicClrTypes.CurrencyLength : Property.MaxLength ?? DynamicClrTypes.Length(Property.Type);

    private IReadOnlyList<(string Value, string Label)>? Choices =>
        Property.Type == DynamicPropertyType.Choice ? [.. (Property.Choices ?? []).Select(c => (c.Value, DynamicTexts.Of(c.Titles, L, c.Value)))] : null;

    private FieldInputKind Kind => Name != Property.Name ? FieldInputKind.Text : KindOf(Property.Type);

    public static FieldInputKind KindOf(DynamicPropertyType type) => type switch
    {
        DynamicPropertyType.LongText => FieldInputKind.MultilineText,
        DynamicPropertyType.Number or DynamicPropertyType.Money => FieldInputKind.Number,
        DynamicPropertyType.Integer => FieldInputKind.Integer,
        DynamicPropertyType.Date => FieldInputKind.Date,
        DynamicPropertyType.DateTime => FieldInputKind.DateTime,
        DynamicPropertyType.Boolean => FieldInputKind.Boolean,
        DynamicPropertyType.Choice => FieldInputKind.Choice,
        DynamicPropertyType.Email => FieldInputKind.Email,
        DynamicPropertyType.Url => FieldInputKind.Url,
        DynamicPropertyType.Phone => FieldInputKind.Phone,
        _ => FieldInputKind.Text,
    };

    protected override void OnParametersSet()
    {
        if (!ReferenceEquals(_followed, Errors))
        {
            Dispose();
            _followed = Errors;
            if (_followed is not null)
            {
                _followed.Changed += Refresh;
            }
        }
    }

    public void Dispose()
    {
        if (_followed is not null)
        {
            _followed.Changed -= Refresh;
        }
    }

    private void Refresh() => _ = InvokeAsync(StateHasChanged);

    private Task SetAsync(object? value)
    {
        Errors?.Clear(Name);
        return ValueChanged.InvokeAsync(value);
    }
}
