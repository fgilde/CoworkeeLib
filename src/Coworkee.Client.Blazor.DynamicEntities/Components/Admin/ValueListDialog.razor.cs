using Coworkee.Client.Blazor.Api;
using Coworkee.Client.Blazor.Components.Data;
using Coworkee.Client.Blazor.Localization;
using Coworkee.Contracts.DynamicEntities;
using Microsoft.AspNetCore.Components;
using MudBlazor;
using MudBlazor.Extensions;

namespace Coworkee.Client.Blazor.DynamicEntities.Components.Admin;

/// <summary>A value list: a new one (key, titles, attributes) or the titles and attributes of one. It saves itself and stays open with the server's message.</summary>
public partial class ValueListDialog
{
    private string _key = string.Empty;
    private IReadOnlyDictionary<string, string> _titles = new Dictionary<string, string>();
    private List<DynamicListAttribute> _attributes = [];
    private string? _problem;
    private bool _saving;

    [CascadingParameter] private IMudDialogInstance Dialog { get; set; } = null!;

    [Inject] private CoworkeeLocalizer L { get; set; } = null!;

    [Inject] private Api.IDynamicEntitiesApi Api { get; set; } = null!;

    /// <summary>The list to change; null adds one.</summary>
    [Parameter] public DynamicValueListDto? List { get; set; }

    /// <summary>Opens the dialog; the saved list, or null when it was cancelled.</summary>
    public static async Task<DynamicValueListDto?> ShowAsync(IDialogService dialogs, CoworkeeLocalizer l, DynamicValueListDto? list)
    {
        var title = list is null ? l["New value list"] : l["Edit {0}", DynamicTexts.Of(list.Titles, l, list.Key)];
        var dialog = await dialogs.ShowExAsync<ValueListDialog>(title, new DialogParameters { [nameof(List)] = list }, await EditDialogExtensions.SideSheetAsync());
        return await dialog.Result is { Canceled: false, Data: DynamicValueListDto saved } ? saved : null;
    }

    public static string TypeText(DynamicAttributeType type) => type switch
    {
        DynamicAttributeType.Number => "Number",
        DynamicAttributeType.Date => "Date",
        DynamicAttributeType.Boolean => "Yes or no",
        _ => "Text",
    };

    protected override void OnInitialized()
    {
        if (List is { } list)
        {
            (_key, _titles, _attributes) = (list.Key, list.Titles, [.. list.Attributes]);
        }
    }

    private string? KeyError => List is null && _key.Length > 0 && DynamicNames.Check(_key) is not null ? L["A name is a capital letter followed by up to 59 letters and digits."] : null;

    private void Set(int index, DynamicListAttribute attribute) => _attributes[index] = attribute;

    private void Add() => _attributes.Add(new(string.Empty, DynamicAttributeType.Text));

    private async Task SaveAsync()
    {
        (_saving, _problem) = (true, null);
        try
        {
            var request = new ValueListRequest(_key.Trim(), _titles, _attributes);
            Dialog.Close(DialogResult.Ok(List is null ? await Api.CreateValueListAsync(request) : await Api.UpdateValueListAsync(List.Key, request, List.ConcurrencyToken)));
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
