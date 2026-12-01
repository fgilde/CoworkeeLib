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

    [Parameter, EditorRequired] public Guid PageId { get; set; }

    /// <summary>The number of the newest version; a new one (a save in the editor) reloads the list.</summary>
    [Parameter] public int Version { get; set; }

    /// <summary>After a restore, with the page as it is now.</summary>
    [Parameter] public EventCallback<CmsPageDto> OnRestored { get; set; }

    [Inject] private ICmsApi Api { get; set; } = null!;

    [Inject] private CoworkeeLocalizer L { get; set; } = null!;

    [Inject] private IDialogService Dialogs { get; set; } = null!;

    [Inject] private ISnackbar Snackbar { get; set; } = null!;

    protected override async Task OnParametersSetAsync()
    {
        if (Version != _shown)
        {
            _shown = Version;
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

    private Task KeyAsync(KeyboardEventArgs e, int number) => e.Key is "Enter" or " " ? SelectAsync(number) : Task.CompletedTask;

    private async Task RestoreAsync(int number)
    {
        CmsPageDto? restored = null;
        if (await Dialogs.ConfirmAsync(L["Restore version {0}", number], L["The content of version {0} is saved as the newest version; all versions are kept.", number], L["Restore"], L["Cancel"],
                Icons.Material.Outlined.SettingsBackupRestore)
            && await Snackbar.RunAsync(async () => restored = await Api.RestoreVersionAsync(PageId, number)))
        {
            await OnRestored.InvokeAsync(restored!);
        }
    }
}
