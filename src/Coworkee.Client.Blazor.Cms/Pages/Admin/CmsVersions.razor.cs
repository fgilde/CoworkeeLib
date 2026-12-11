using Coworkee.Client.Blazor.Api;
using Coworkee.Client.Blazor.Cms.Api;
using Coworkee.Client.Blazor.Components.Data;
using Coworkee.Client.Blazor.Localization;
using Coworkee.Contracts.Cms;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using MudBlazor;

namespace Coworkee.Client.Blazor.Cms.Pages.Admin;

/// <summary>The versions of a page, newest first: one shows as preview, an older one can be restored (saved again as the newest version).</summary>
public partial class CmsVersions
{
    private IReadOnlyList<CmsPageVersionDto>? _versions;
    private CmsPageVersionDto? _selected;
    private int _shown;
    private Guid _shownPage;

    [Parameter, EditorRequired] public Guid PageId { get; set; }

    /// <summary>The version the editor shows; another one (a save, a restore) reloads the list. A restore needs it to be the newest one.</summary>
    [Parameter] public int Version { get; set; }

    /// <summary>The editor has unsaved input: a restore replaces it, so the question says so.</summary>
    [Parameter] public bool Dirty { get; set; }

    /// <summary>After a restore, with the page as it is now.</summary>
    [Parameter] public EventCallback<CmsPageDto> OnRestored { get; set; }

    /// <summary>A restore was refused: the page has a newer version than <see cref="Version"/>.</summary>
    [Parameter] public EventCallback OnConflict { get; set; }

    [Inject] private ICmsApi Api { get; set; } = null!;

    [Inject] private CoworkeeLocalizer L { get; set; } = null!;

    [Inject] private IDialogService Dialogs { get; set; } = null!;

    [Inject] private ISnackbar Snackbar { get; set; } = null!;

    protected override async Task OnParametersSetAsync()
    {
        if (Version != _shown || PageId != _shownPage)
        {
            _selected = PageId == _shownPage ? _selected : null;
            _shown = Version;
            _shownPage = PageId;
            await LoadAsync();
        }
    }

    private async Task LoadAsync() =>
        await Snackbar.RunAsync(async () =>
        {
            _versions = await Api.GetVersionsAsync(PageId);
            // the shown version stays; it was deleted with the page otherwise
            _selected = _selected is { } selected && _versions.Any(v => v.Number == selected.Number) ? selected : null;
        });

    private async Task SelectAsync(int number) => await Snackbar.RunAsync(async () => _selected = await Api.GetVersionAsync(PageId, number));

    // the name the app gives the language, else the culture's own
    private string LanguageName(string culture) =>
        L.Languages.FirstOrDefault(l => string.Equals(l.Culture, culture, StringComparison.OrdinalIgnoreCase))?.Name
        ?? (System.Globalization.CultureInfo.GetCultureInfo(culture) is { NativeName.Length: > 0 } info ? info.NativeName : culture);

    private Task KeyAsync(KeyboardEventArgs e, int number) => e.Key is "Enter" or " " ? SelectAsync(number) : Task.CompletedTask;

    private async Task RestoreAsync(int number)
    {
        string question = L["The content of version {0} is saved as the newest version; all versions are kept.", number];
        if (Dirty)
        {
            question += " " + L["Your unsaved changes to this page are lost."];
        }

        if (!await Dialogs.ConfirmAsync(L["Restore version {0}", number], question, L["Restore"], L["Cancel"], Icons.Material.Outlined.SettingsBackupRestore))
        {
            return;
        }

        CmsPageDto restored;
        try
        {
            restored = await Api.RestoreVersionAsync(PageId, number, Version);
        }
        catch (ApiException e) when (e.Status == 409)
        {
            await OnConflict.InvokeAsync();
            return;
        }
        catch (ApiException e)
        {
            Snackbar.Add(L[e.Title ?? e.Message], Severity.Error);
            return;
        }

        await OnRestored.InvokeAsync(restored);
    }
}
