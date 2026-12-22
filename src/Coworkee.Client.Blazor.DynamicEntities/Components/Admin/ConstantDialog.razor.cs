using Coworkee.Client.Blazor.Api;
using Coworkee.Client.Blazor.Components.Data;
using Coworkee.Client.Blazor.Localization;
using Coworkee.Contracts.DynamicEntities;
using Microsoft.AspNetCore.Components;
using MudBlazor;
using MudBlazor.Extensions;

namespace Coworkee.Client.Blazor.DynamicEntities.Components.Admin;

/// <summary>A constant formulas read: a new one, or the description and values per period of one. It saves itself and stays open with the server's message.</summary>
public partial class ConstantDialog
{
    private string _name = string.Empty;
    private string? _description;
    private IReadOnlyList<DynamicPeriodValue> _values = [];
    private string? _problem;
    private bool _saving;

    [CascadingParameter] private IMudDialogInstance Dialog { get; set; } = null!;

    [Inject] private CoworkeeLocalizer L { get; set; } = null!;

    [Inject] private Api.IDynamicEntitiesApi Api { get; set; } = null!;

    /// <summary>The constant to change; null adds one.</summary>
    [Parameter] public DynamicConstantDto? Constant { get; set; }

    /// <summary>Opens the dialog; the saved constant, or null when it was cancelled.</summary>
    public static async Task<DynamicConstantDto?> ShowAsync(IDialogService dialogs, CoworkeeLocalizer l, DynamicConstantDto? constant)
    {
        var title = constant is null ? l["New constant"] : l["Edit {0}", constant.Name];
        var dialog = await dialogs.ShowExAsync<ConstantDialog>(title, new DialogParameters { [nameof(Constant)] = constant }, await EditDialogExtensions.SideSheetAsync());
        return await dialog.Result is { Canceled: false, Data: DynamicConstantDto saved } ? saved : null;
    }

    protected override void OnInitialized()
    {
        if (Constant is { } constant)
        {
            (_name, _description, _values) = (constant.Name, constant.Description, constant.Values);
        }
        else
        {
            _values = [new(null, null, AttributeInput.None)];
        }
    }

    private string NameHelp => L["Formulas read it as const(\"Name\"); it cannot change."];

    private string? NameError => Constant is null && _name.Length > 0 && DynamicNames.CheckConstant(_name.Trim()) is not null
        ? L["A name is a capital letter followed by up to 59 letters, digits and _."]
        : null;

    private async Task SaveAsync()
    {
        (_saving, _problem) = (true, null);
        try
        {
            var request = new ConstantRequest(_name.Trim(), string.IsNullOrWhiteSpace(_description) ? null : _description.Trim(), _values);
            Dialog.Close(DialogResult.Ok(Constant is null ? await Api.CreateConstantAsync(request) : await Api.UpdateConstantAsync(Constant.Id, request, Constant.ConcurrencyToken)));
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
