using Coworkee.Client.Blazor.Api;
using Coworkee.Client.Blazor.Components.Widgets;
using Coworkee.Client.Blazor.Localization;
using Coworkee.Contracts.Widgets;
using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace Coworkee.Client.Blazor.Pages.Developer;

/// <summary>
/// The web components of the app at <c>/developer/web-components</c>: a card per widget of the manifest, grouped, with who may use it, and the
/// settings of the widget origins for those who manage settings. Open to everyone, like the manifest.
/// </summary>
public partial class WebComponents
{
    private WidgetsInfoDto? _info;
    private bool _notFound;
    private bool _failed;

    [Inject] private WidgetsInfoStore Widgets { get; set; } = null!;

    [Inject] private CoworkeeClientOptions Options { get; set; } = null!;

    [Inject] private CoworkeeLocalizer L { get; set; } = null!;

    [Inject] private Navigation.CoworkeePages Links { get; set; } = null!;

    private string Loader => WidgetSnippet.Script(_info!.BaseUrl);

    // named groups by name, the ungrouped last
    private IEnumerable<IGrouping<string?, WidgetDto>> Groups =>
        _info!.Manifest.Widgets.GroupBy(w => string.IsNullOrWhiteSpace(w.Group) ? null : w.Group).OrderBy(g => g.Key is null).ThenBy(g => g.Key, StringComparer.CurrentCultureIgnoreCase);

    protected override Task OnInitializedAsync() => LoadAsync();

    private async Task LoadAsync()
    {
        _failed = false;
        try
        {
            _info = await Widgets.GetAsync();
            _notFound = _info is null;
        }
        catch (Exception e) when (e is ApiException or HttpRequestException)
        {
            _failed = true;
        }
    }

    // through the page registry: an app may have moved or replaced the detail page; null when it turned it off
    private string? Detail(WidgetDto widget) => Links.Href($"/developer/web-components/{Uri.EscapeDataString(widget.Tag)}");

    /// <summary>
    /// Who may use a widget (the manifest's <see cref="WidgetDto.Auth"/> or <see cref="WidgetDto.SubmitRequires"/>), as chips; <c>Label</c> is the text
    /// key, null for a mode this page does not know (shown by its name, <see cref="Label"/>).
    /// </summary>
    internal static IEnumerable<(string Key, string? Label, string Icon)> Modes(string auth) =>
        auth.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Where(mode => mode != "None").Select(mode => mode switch
        {
            "Anonymous" => (mode, "Anonymous", Icons.Material.Outlined.Public),
            "ApiKey" => (mode, "Publishable key", Icons.Material.Outlined.VpnKey),
            "Login" => (mode, "Sign-in", Icons.Material.Outlined.Login),
            _ => (mode, (string?)null, Icons.Material.Outlined.Lock),
        });

    internal static string Label(CoworkeeLocalizer l, (string Key, string? Label, string Icon) mode) => mode.Label is null ? mode.Key : l[mode.Label];
}
