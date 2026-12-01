using Coworkee.Client.Blazor.Components.Data;
using Coworkee.Client.Blazor.Localization;
using Microsoft.AspNetCore.Components;
using MudBlazor;
using MudBlazor.Extensions;

namespace Coworkee.Client.Blazor.Components;

/// <summary>What the administrator typed for an own link of the navigation or the app bar.</summary>
public sealed record NavLinkInput(string Title, string Href, string? Icon, bool NewTab);

/// <summary>Title, address, icon and new tab of an own link.</summary>
public partial class NavLinkDialog
{
    private MudForm _form = null!;
    private string? _title;
    private string? _href;
    private string? _icon;
    private bool _newTab;

    [CascadingParameter] private IMudDialogInstance Dialog { get; set; } = null!;

    [Inject] private CoworkeeLocalizer L { get; set; } = null!;

    [Parameter] public NavLinkInput? Current { get; set; }

    /// <summary>Off, only title and icon are edited (a contributed link, a section); <see cref="NavLinkInput.Href"/> comes back as it was.</summary>
    [Parameter] public bool WithAddress { get; set; } = true;

    protected override void OnInitialized()
    {
        _title = Current?.Title;
        _href = Current?.Href;
        _icon = Current?.Icon ?? Icons.Material.Outlined.Link;
        _newTab = Current?.NewTab ?? false;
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
            Dialog.Close(DialogResult.Ok(new NavLinkInput(_title.Trim(), _href?.Trim() ?? string.Empty, string.IsNullOrWhiteSpace(_icon) ? null : _icon, _newTab)));
        }
    }

    /// <summary>The entered link, or null when cancelled; without <paramref name="withAddress"/> only its title and icon.</summary>
    public static async Task<NavLinkInput?> EditAsync(IDialogService dialogs, string title, NavLinkInput? current = null, bool withAddress = true)
    {
        var parameters = new DialogParameters { [nameof(Current)] = current, [nameof(WithAddress)] = withAddress };
        var dialog = await dialogs.ShowExAsync<NavLinkDialog>(title, parameters, EditDialogExtensions.Small());
        return await dialog.Result is { Canceled: false, Data: NavLinkInput chosen } ? chosen : null;
    }
}
