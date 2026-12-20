using System.Text.Json;
using Coworkee.Client.Blazor.Api;
using Coworkee.Client.Blazor.Components.Data;
using Coworkee.Client.Blazor.Localization;
using Coworkee.Contracts;
using Coworkee.Contracts.DynamicEntities;
using Microsoft.AspNetCore.Components;
using MudBlazor;
using MudBlazor.Extensions;

namespace Coworkee.Client.Blazor.DynamicEntities.Components.Admin;

/// <summary>
/// A value of a value list: label, titles, aliases, validity, order and the list's attributes (one value, or one per period). It saves itself and
/// stays open with the server's message.
/// </summary>
public partial class ListValueDialog
{
    private string? _label;
    private IReadOnlyDictionary<string, string> _titles = new Dictionary<string, string>();
    private string? _aliases;
    private DateTime? _from;
    private DateTime? _to;
    private int _order;
    private Dictionary<string, JsonElement> _values = new(StringComparer.Ordinal);
    private string? _problem;
    private bool _saving;

    [CascadingParameter] private IMudDialogInstance Dialog { get; set; } = null!;

    [Inject] private CoworkeeLocalizer L { get; set; } = null!;

    [Inject] private Api.IDynamicEntitiesApi Api { get; set; } = null!;

    [Parameter, EditorRequired] public DynamicValueListDto List { get; set; } = null!;

    /// <summary>The value to change; null adds one.</summary>
    [Parameter] public DynamicListValueDto? Value { get; set; }

    /// <summary>The order of a new value.</summary>
    [Parameter] public int NextOrder { get; set; }

    private IReadOnlyList<DynamicListAttribute> Attributes => List.Attributes;

    /// <summary>Opens the dialog; the saved value, or null when it was cancelled.</summary>
    public static async Task<DynamicListValueDto?> ShowAsync(IDialogService dialogs, CoworkeeLocalizer l, DynamicValueListDto list, DynamicListValueDto? value, int nextOrder = 0)
    {
        var title = value is null ? l["New value"] : l["Edit {0}", DynamicTexts.Of(value.Titles, l, value.Label)];
        var parameters = new DialogParameters { [nameof(List)] = list, [nameof(Value)] = value, [nameof(NextOrder)] = nextOrder };
        var dialog = await dialogs.ShowExAsync<ListValueDialog>(title, parameters, await EditDialogExtensions.SideSheetAsync());
        return await dialog.Result is { Canceled: false, Data: DynamicListValueDto saved } ? saved : null;
    }

    /// <summary>The periods of an attribute's JSON value (an array of periods); none for anything else.</summary>
    public static IReadOnlyList<DynamicPeriodValue> ReadPeriods(JsonElement value)
    {
        try
        {
            return value.ValueKind == JsonValueKind.Array ? value.Deserialize<List<DynamicPeriodValue>>(CoworkeeJson.Web) ?? [] : [];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    protected override void OnInitialized()
    {
        _order = NextOrder;
        if (Value is { } value)
        {
            (_label, _titles, _aliases, _order) = (value.Label, value.Titles, string.Join(", ", value.Aliases), value.Order);
            (_from, _to) = (value.ValidFrom?.ToDateTime(TimeOnly.MinValue), value.ValidTo?.ToDateTime(TimeOnly.MinValue));
            _values = new(value.Attributes, StringComparer.Ordinal);
        }
    }

    private IReadOnlyList<DynamicPeriodValue> Periods(string attribute) => ReadPeriods(_values.GetValueOrDefault(attribute));

    private void SetPeriods(string attribute, IReadOnlyList<DynamicPeriodValue> periods) => _values[attribute] = JsonSerializer.SerializeToElement(periods, CoworkeeJson.Web);

    private async Task SaveAsync()
    {
        (_saving, _problem) = (true, null);
        try
        {
            var request = new ListValueRequest(
                _label!.Trim(), _titles, [.. (_aliases ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)],
                _from is { } from ? DateOnly.FromDateTime(from) : null, _to is { } to ? DateOnly.FromDateTime(to) : null, _order,
                // only the list's attributes, each with a value: no value is JSON null
                Attributes.ToDictionary(a => a.Name, a => _values.TryGetValue(a.Name, out var v) && v.ValueKind != JsonValueKind.Undefined ? v : AttributeInput.None));
            Dialog.Close(DialogResult.Ok(Value is null
                ? await Api.CreateListValueAsync(List.Key, request)
                : await Api.UpdateListValueAsync(List.Key, Value.Id, request, Value.ConcurrencyToken)));
        }
        catch (ApiException exception)
        {
            _problem = SchemaTexts.DescribeList(exception, L);
        }
        finally
        {
            _saving = false;
        }
    }
}
