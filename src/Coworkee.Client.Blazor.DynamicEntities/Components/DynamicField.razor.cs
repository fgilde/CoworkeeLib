using System.Globalization;
using System.Text.Json;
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
/// The values of the edit dialog as the formulas see them: every change of a value asks the server (debounced) what the formulas and time series of
/// the record give with the values typed so far; the fields of computed properties show the answer, those of time series its months.
/// </summary>
public sealed class DynamicCompute(IReadOnlyDictionary<string, JsonElement> values, Func<IReadOnlyDictionary<string, JsonElement>, CancellationToken, Task<DynamicComputeDto>> compute)
{
    /// <summary>How long the dialog waits after a change before it asks: typing on asks once.</summary>
    public static readonly TimeSpan Delay = TimeSpan.FromMilliseconds(400);

    private readonly Dictionary<string, JsonElement> _values = new(values, StringComparer.OrdinalIgnoreCase);
    private CancellationTokenSource? _pending;

    public event Action? Changed;

    /// <summary>The server's last answer; null before the first one.</summary>
    public DynamicComputeDto? Last { get; private set; }

    public JsonElement? Value(string name) => Last?.Values.TryGetValue(name, out var value) == true ? value : null;

    public IReadOnlyList<string>? Months(string name) => Last?.Months.GetValueOrDefault(name);

    /// <summary>What a formula could not compute, at its property.</summary>
    public string? Problem(string name) => Last?.Problems.FirstOrDefault(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase))?.Message;

    /// <summary>A value was changed: asked after <see cref="Delay"/>, a later change asks instead.</summary>
    public Task SetAsync(string name, object? value)
    {
        _values[name] = JsonSerializer.SerializeToElement(value, Contracts.CoworkeeJson.Web);
        return AskAsync(Delay);
    }

    /// <summary>Asks the server; what it refuses (no connection, a value it cannot read) leaves the last answer, the save tells.</summary>
    public async Task AskAsync(TimeSpan delay)
    {
        _pending?.Cancel();
        var pending = _pending = new CancellationTokenSource();
        try
        {
            await Task.Delay(delay, pending.Token);
            var answer = await compute(_values, pending.Token);
            if (ReferenceEquals(pending, _pending))
            {
                Last = answer;
                Changed?.Invoke();
            }
        }
        catch (OperationCanceledException)
        {
            // a later change asks
        }
        catch (Coworkee.Client.Blazor.Api.ApiException)
        {
            // the save says what is wrong
        }
    }
}

/// <summary>
/// The input of one value of a record in the edit dialog: a <see cref="FieldInput"/> of the property's type, a <see cref="ReferencePicker"/>, the values
/// of a value list or the months of a time series. Works as a MudEx <c>RenderWith</c> editor; it shows what the server said about its value
/// (<see cref="Errors"/>) and, for a computed property, what the formula gives with the values typed so far (<see cref="Compute"/>).
/// </summary>
public partial class DynamicField
{
    private DynamicEditErrors? _followed;
    private DynamicCompute? _computeFollowed;

    [Inject] private CoworkeeLocalizer L { get; set; } = null!;

    [Parameter] public object? Value { get; set; }

    [Parameter] public EventCallback<object?> ValueChanged { get; set; }

    [Parameter, EditorRequired] public DynamicPropertyDefinition Property { get; set; } = null!;

    /// <summary>The name of the value: the property's, or <c>NameCurrency</c> for the currency of money.</summary>
    [Parameter, EditorRequired] public string Name { get; set; } = string.Empty;

    [Parameter] public string Label { get; set; } = string.Empty;

    [Parameter] public bool ReadOnly { get; set; }

    [Parameter] public DynamicEditErrors? Errors { get; set; }

    /// <summary>The values of a value list property: its list among those of the schema.</summary>
    [Parameter] public DynamicValueListDescriptionDto? ValueList { get; set; }

    [Parameter] public DynamicCompute? Compute { get; set; }

    private bool Computed => Name == Property.Name && Property.Formula is { Length: > 0 };

    private string? Error => Errors?.Of(Name) ?? (Computed && Compute?.Problem(Name) is { } problem ? L[problem] : null);

    // a computed property shows what its formula gives with the values typed so far
    private object? Shown => Computed && Compute?.Value(Name) is { } computed ? Read(computed) : Value;

    private object? Read(JsonElement json)
    {
        try
        {
            return json.ValueKind == JsonValueKind.Null ? null : Property.Type switch
            {
                DynamicPropertyType.Number or DynamicPropertyType.Money => json.GetDecimal(),
                DynamicPropertyType.Integer => json.GetInt64(),
                DynamicPropertyType.Date => DateOnly.Parse(json.GetString()!, CultureInfo.InvariantCulture),
                DynamicPropertyType.DateTime => json.GetDateTimeOffset(),
                DynamicPropertyType.Boolean => json.GetBoolean(),
                DynamicPropertyType.Reference or DynamicPropertyType.ValueList => json.GetGuid(),
                _ => json.ValueKind == JsonValueKind.String ? json.GetString() : json.GetRawText(),
            };
        }
        catch (Exception e) when (e is FormatException or InvalidOperationException)
        {
            return Value;
        }
    }

    // the values valid today, and the one the record has even when it expired
    private IReadOnlyList<(string Value, string Label)> Values
    {
        get
        {
            var today = DateOnly.FromDateTime(DateTime.Today);
            return [.. (ValueList?.Values ?? []).Where(v => (v.ValidFrom is null || v.ValidFrom <= today) && (v.ValidTo is null || v.ValidTo >= today) || Equals(v.Id, Shown))
                .Select(v => (v.Id.ToString(), DynamicTexts.Of(v.Titles, L, v.Label)))];
        }
    }

    // the months of the period: as computed with the values typed so far, else those the value has
    private IReadOnlyList<string>? Months => Compute?.Months(Name);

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
        if (!ReferenceEquals(_followed, Errors) || !ReferenceEquals(_computeFollowed, Compute))
        {
            Dispose();
            (_followed, _computeFollowed) = (Errors, Compute);
            if (_followed is not null)
            {
                _followed.Changed += Refresh;
            }

            if (_computeFollowed is not null)
            {
                _computeFollowed.Changed += Refresh;
            }
        }
    }

    public void Dispose()
    {
        if (_followed is not null)
        {
            _followed.Changed -= Refresh;
        }

        if (_computeFollowed is not null)
        {
            _computeFollowed.Changed -= Refresh;
        }
    }

    private void Refresh() => _ = InvokeAsync(StateHasChanged);

    private async Task SetAsync(object? value)
    {
        Errors?.Clear(Name);
        await ValueChanged.InvokeAsync(value);
        if (Compute is { } compute)
        {
            // not awaited: the field is free while the dialog waits for more typing
            _ = compute.SetAsync(Name, value);
        }
    }
}
