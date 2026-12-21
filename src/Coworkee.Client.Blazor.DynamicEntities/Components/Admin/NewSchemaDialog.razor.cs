using Coworkee.Client.Blazor.Api;
using Coworkee.Client.Blazor.Components.Data;
using Coworkee.Client.Blazor.Localization;
using Coworkee.Contracts.DynamicEntities;
using Microsoft.AspNetCore.Components;
using MudBlazor;
using MudBlazor.Extensions;

namespace Coworkee.Client.Blazor.DynamicEntities.Components.Admin;

/// <summary>
/// A new schema from its title: the key (<see cref="DynamicNames.FromTitle"/>) and the name of the list (<see cref="DynamicNames.Plural"/>) follow the
/// title until they are changed by hand. Creates it and answers it; a refusal stays in the dialog.
/// </summary>
public partial class NewSchemaDialog
{
    private string _title = string.Empty;
    private string _key = string.Empty;
    private string _set = string.Empty;
    private bool _keyTyped;
    private bool _setTyped;
    private bool _names;
    private bool _busy;
    private string? _problem;

    [CascadingParameter] private IMudDialogInstance Dialog { get; set; } = null!;

    [Inject] private CoworkeeLocalizer L { get; set; } = null!;

    [Inject] private Api.IDynamicEntitiesApi Api { get; set; } = null!;

    /// <summary>Opens the dialog; the new schema, or null when it was cancelled.</summary>
    public static async Task<DynamicSchemaDto?> ShowAsync(IDialogService dialogs, CoworkeeLocalizer l)
    {
        var dialog = await dialogs.ShowExAsync<NewSchemaDialog>(l["New schema"], new DialogParameters(), EditDialogExtensions.Small());
        return await dialog.Result is { Canceled: false, Data: DynamicSchemaDto created } ? created : null;
    }

    private string? KeyError => _key.Length > 0 && DynamicNames.CheckSchema(_key) is not null ? L["A capital letter followed by up to 59 letters and digits."] : null;

    private string? SetError =>
        _set.Length > 0 && DynamicNames.CheckSchema(_set) is not null ? L["A capital letter followed by up to 59 letters and digits."]
        : _set.Length > 0 && _set == _key ? L["The list needs another name than one record."]
        : null;

    private bool CanCreate => !_busy && _key.Length > 0 && _set.Length > 0 && KeyError is null && SetError is null;

    private void SetTitle(string? title)
    {
        _title = title ?? string.Empty;
        if (!_keyTyped)
        {
            _key = DynamicNames.FromTitle(_title);
        }

        if (!_setTyped)
        {
            _set = DynamicNames.Plural(_key);
        }
    }

    private void SetKey(string? key)
    {
        (_key, _keyTyped) = ((key ?? string.Empty).Trim(), true);
        if (!_setTyped)
        {
            _set = DynamicNames.Plural(_key);
        }
    }

    private void SetSet(string? set) => (_set, _setTyped) = ((set ?? string.Empty).Trim(), true);

    private async Task CreateAsync()
    {
        (_busy, _problem) = (true, null);
        try
        {
            var title = _title.Trim();
            var titles = title.Length == 0 ? new Dictionary<string, string>() : new Dictionary<string, string>(StringComparer.Ordinal) { [CoworkeeLocalizer.English] = title, [L.Culture] = title };
            Dialog.Close(DialogResult.Ok(await Api.CreateSchemaAsync(new SchemaRequest(_key, _set, titles))));
        }
        catch (ApiException exception)
        {
            (_problem, _names) = (SchemaTexts.Describe(exception, L), true);
        }
        finally
        {
            _busy = false;
        }
    }
}
