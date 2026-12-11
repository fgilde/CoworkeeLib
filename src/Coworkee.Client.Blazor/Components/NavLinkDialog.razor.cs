using Coworkee.Client.Blazor.Components.Data;
using Coworkee.Client.Blazor.Localization;
using Coworkee.Client.Blazor.Navigation;
using Coworkee.Contracts.Settings;
using Microsoft.AspNetCore.Components;
using MudBlazor;
using MudBlazor.Extensions;

namespace Coworkee.Client.Blazor.Components;

/// <summary>
/// What the administrator typed for an own link of the navigation or the app bar; <see cref="NewTab"/> is the app bar's, <see cref="OpenMode"/> the navigation's.
/// </summary>
public sealed record NavLinkInput(string Title, string Href, string? Icon, bool NewTab, NavOpenMode OpenMode = NavOpenMode.Default);

/// <summary>Title, address, icon and new tab (app bar) or how it opens (navigation) of an own link; title, icon and how it opens of another entry.</summary>
public partial class NavLinkDialog
{
    private MudForm _form = null!;
    private string? _title;
    private string? _href;
    private string? _icon;
    private bool _newTab;
    private NavOpenMode _openMode;

    [CascadingParameter] private IMudDialogInstance Dialog { get; set; } = null!;

    [Inject] private CoworkeeLocalizer L { get; set; } = null!;

    [Parameter] public NavLinkInput? Current { get; set; }

    /// <summary>Off, only title and icon are edited (a contributed link, a section); <see cref="NavLinkInput.Href"/> comes back as it was.</summary>
    [Parameter] public bool WithAddress { get; set; } = true;

    /// <summary>How the entry opens (the navigation's choice) instead of the app bar's new tab switch.</summary>
    [Parameter] public bool WithOpenMode { get; set; }

    /// <summary>How the entry opens without a choice; an own link's (<see cref="WithAddress"/>) follows its address (<see cref="NavigationItems.LinkOpenMode"/>).</summary>
    [Parameter] public NavOpenMode DefaultOpenMode { get; set; } = NavOpenMode.InLayout;

    private NavOpenMode Default => WithAddress ? NavigationItems.LinkOpenMode(_href?.Trim()) : DefaultOpenMode;

    // another site in the layout is a frame: it must allow being framed
    private bool FramesOtherSite => WithAddress && (_openMode == NavOpenMode.Default ? Default : _openMode) == NavOpenMode.InLayout && Contracts.WebAddress.IsWeb(_href?.Trim());

    private string OpenModeText(NavOpenMode mode) => mode switch
    {
        NavOpenMode.InLayout => L["In the layout"],
        NavOpenMode.Standalone => L["In a new tab"],
        _ => L["Default ({0})", Default == NavOpenMode.Standalone ? L["in a new tab"] : L["in the layout"]],
    };

    protected override void OnInitialized()
    {
        _title = Current?.Title;
        _href = Current?.Href;
        _icon = Current?.Icon ?? Icons.Material.Outlined.Link;
        _newTab = Current?.NewTab ?? false;
        _openMode = Current?.OpenMode ?? NavOpenMode.Default;
    }

    /// <summary>Relative ("/x") or absolute http(s) addresses only: nothing that runs script.</summary>
    public static bool IsAddress(string? value) =>
        !string.IsNullOrWhiteSpace(value)
        && ((value.StartsWith('/') && !value.StartsWith("//", StringComparison.Ordinal))
            || (Uri.TryCreate(value, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps)));

    private string? ValidateAddress(string? value) => string.IsNullOrWhiteSpace(value) || IsAddress(value.Trim()) ? null : L["A relative address like /docs or one starting with http:// or https://."];

    private async Task ApplyAsync()
    {
        await _form.ValidateAsync();
        if (_form.IsValid && !string.IsNullOrWhiteSpace(_title) && (!WithAddress || IsAddress(_href?.Trim())))
        {
            Dialog.Close(DialogResult.Ok(new NavLinkInput(_title.Trim(), _href?.Trim() ?? string.Empty, string.IsNullOrWhiteSpace(_icon) ? null : _icon, _newTab, _openMode)));
        }
    }

    /// <summary>
    /// The entered link, or null when cancelled; without <paramref name="withAddress"/> only its title and icon. With <paramref name="openMode"/> (the
    /// navigation) how it opens too, <paramref name="openMode"/> being how it opens without a choice.
    /// </summary>
    public static async Task<NavLinkInput?> EditAsync(IDialogService dialogs, string title, NavLinkInput? current = null, bool withAddress = true, NavOpenMode? openMode = null)
    {
        var parameters = new DialogParameters
        {
            [nameof(Current)] = current, [nameof(WithAddress)] = withAddress, [nameof(WithOpenMode)] = openMode is not null,
            [nameof(DefaultOpenMode)] = openMode ?? NavOpenMode.InLayout,
        };
        var dialog = await dialogs.ShowExAsync<NavLinkDialog>(title, parameters, EditDialogExtensions.Small());
        return await dialog.Result is { Canceled: false, Data: NavLinkInput chosen } ? chosen : null;
    }
}
