using System.Globalization;
using System.Text.Json;
using Coworkee.Client.Blazor.Api;
using Coworkee.Client.Blazor.Components.Data;
using Coworkee.Client.Blazor.DynamicEntities.Api;
using Coworkee.Client.Blazor.DynamicEntities.Components.Admin;
using Coworkee.Client.Blazor.Localization;
using Coworkee.Contracts.DynamicEntities;
using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace Coworkee.Client.Blazor.DynamicEntities.Pages.Admin;

/// <summary>
/// The value lists of the installation with their values, and the constants formulas read. Changes of other administrators show at once; a
/// changed attribute or constant computes the records that use it again (a job of each schema).
/// </summary>
public partial class ValueLists
{
    private IReadOnlyList<DynamicValueListDto>? _lists;
    private IReadOnlyList<DynamicConstantDto>? _constants;
    private DynamicValueListDto? _list;
    private IReadOnlyList<DynamicListValueDto>? _values;
    private int _tab;

    [Inject] private IDynamicEntitiesApi Api { get; set; } = null!;

    [Inject] private IDialogService Dialogs { get; set; } = null!;

    [Inject] private ISnackbar Snackbar { get; set; } = null!;

    [Inject] private CoworkeeLocalizer L { get; set; } = null!;

    protected override Task OnInitializedAsync() => LoadAsync();

    // also when another administrator changed something (realtime): the chosen list stays chosen while it exists
    private async Task LoadAsync()
    {
        await Snackbar.RunAsync(async () =>
        {
            _lists = [.. (await Api.GetValueListsAsync()).OrderBy(l => DynamicTexts.Of(l.Titles, L, l.Key), StringComparer.CurrentCultureIgnoreCase)];
            _constants = [.. (await Api.GetConstantsAsync()).OrderBy(c => c.Name, StringComparer.OrdinalIgnoreCase)];
        });
        (_lists, _constants) = (_lists ?? [], _constants ?? []);
        _list = _lists.FirstOrDefault(l => l.Key == _list?.Key) ?? _lists.FirstOrDefault();
        await LoadValuesAsync();
    }

    private async Task LoadValuesAsync()
    {
        _values = null;
        if (_list is { } list && !await Snackbar.RunAsync(async () => _values = [.. (await Api.GetListValuesAsync(list.Key)).OrderBy(v => v.Order).ThenBy(v => v.Label)]))
        {
            _values = [];
        }
    }

    private async Task SelectAsync(DynamicValueListDto list)
    {
        _list = list;
        await LoadValuesAsync();
    }

    private async Task AddListAsync()
    {
        if (await ValueListDialog.ShowAsync(Dialogs, L, null) is { } saved)
        {
            _list = saved;
            await LoadAsync();
        }
    }

    private async Task EditListAsync(DynamicValueListDto list)
    {
        if (await ValueListDialog.ShowAsync(Dialogs, L, list) is not null)
        {
            await LoadAsync();
        }
    }

    private async Task DeleteListAsync(DynamicValueListDto list)
    {
        if (await Dialogs.ConfirmAsync(L["Delete {0}?", DynamicTexts.Of(list.Titles, L, list.Key)], L["The list and its values are deleted."], L["Delete"], L["Cancel"],
                Icons.Material.Outlined.Delete)
            && await RunAsync(() => Api.DeleteValueListAsync(list.Key)))
        {
            await LoadAsync();
        }
    }

    private async Task AddValueAsync()
    {
        if (await ListValueDialog.ShowAsync(Dialogs, L, _list!, null, (_values ?? []).Select(v => v.Order + 1).DefaultIfEmpty().Max()) is not null)
        {
            await LoadAsync();
        }
    }

    private async Task EditValueAsync(DynamicListValueDto value)
    {
        if (await ListValueDialog.ShowAsync(Dialogs, L, _list!, value) is not null)
        {
            await LoadAsync();
        }
    }

    private async Task DeleteValueAsync(DynamicListValueDto value)
    {
        if (await Dialogs.ConfirmAsync(L["Delete {0}?", value.Label], L["Records that have the value keep it, but it can no longer be chosen."], L["Delete"], L["Cancel"],
                Icons.Material.Outlined.Delete)
            && await RunAsync(() => Api.DeleteListValueAsync(_list!.Key, value.Id)))
        {
            await LoadAsync();
        }
    }

    private async Task AddConstantAsync()
    {
        if (await ConstantDialog.ShowAsync(Dialogs, L, null) is not null)
        {
            await LoadAsync();
        }
    }

    private async Task EditConstantAsync(DynamicConstantDto constant)
    {
        if (await ConstantDialog.ShowAsync(Dialogs, L, constant) is not null)
        {
            await LoadAsync();
        }
    }

    private async Task DeleteConstantAsync(DynamicConstantDto constant)
    {
        if (await Dialogs.ConfirmAsync(L["Delete {0}?", constant.Name], L["Formulas that read it can no longer be computed."], L["Delete"], L["Cancel"], Icons.Material.Outlined.Delete)
            && await RunAsync(() => Api.DeleteConstantAsync(constant.Id)))
        {
            await LoadAsync();
        }
    }

    private async Task<bool> RunAsync(Func<Task> action)
    {
        try
        {
            await action();
            return true;
        }
        catch (ApiException exception)
        {
            Snackbar.Add(SchemaTexts.DescribeList(exception, L), Severity.Error);
            return false;
        }
    }

    private string Validity(DynamicListValueDto value) => (value.ValidFrom, value.ValidTo) switch
    {
        (null, null) => L["Always"],
        (var from, null) => L["from {0}", Day(from!.Value)],
        (null, var to) => L["until {0}", Day(to!.Value)],
        var (from, to) => $"{Day(from!.Value)} – {Day(to!.Value)}",
    };

    private static string Day(DateOnly day) => day.ToString("d", CultureInfo.CurrentCulture);

    // a plain attribute as it is, one per period as the value valid today
    private string? AttributeText(DynamicListAttribute attribute, DynamicListValueDto value) =>
        value.Attributes.TryGetValue(attribute.Name, out var json)
            ? attribute.PerPeriod ? Today(ListValueDialog.ReadPeriods(json)) : Text(json)
            : null;

    private string? Today(IReadOnlyList<DynamicPeriodValue> periods)
    {
        var today = DateOnly.FromDateTime(DateTime.Today);
        return periods.FirstOrDefault(p => (p.From is null || p.From <= today) && (p.To is null || p.To >= today)) is { } valid ? Text(valid.Value) : null;
    }

    private string? Text(JsonElement json) => json.ValueKind switch
    {
        JsonValueKind.String => json.GetString(),
        JsonValueKind.True => L["Yes"],
        JsonValueKind.False => L["No"],
        JsonValueKind.Number => json.GetDecimal().ToString(CultureInfo.CurrentCulture),
        _ => null,
    };
}
