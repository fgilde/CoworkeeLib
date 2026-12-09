using Coworkee.Client.Blazor.Api;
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

    private string Loader => $"<script src=\"{_info!.BaseUrl}/cw.js\"></script>";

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

    private static string Detail(WidgetDto widget) => $"developer/web-components/{Uri.EscapeDataString(widget.Tag)}";

    /// <summary>Who may use a widget (the manifest's <see cref="WidgetDto.Auth"/> or <see cref="WidgetDto.SubmitRequires"/>), as chips.</summary>
    internal static IEnumerable<(string Key, string Label, string Icon)> Modes(string auth) =>
        auth.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Where(mode => mode != "None").Select(mode => mode switch
        {
            "Anonymous" => (mode, "Anonymous", Icons.Material.Outlined.Public),
            "ApiKey" => (mode, "Publishable key", Icons.Material.Outlined.VpnKey),
            "Login" => (mode, "Sign-in", Icons.Material.Outlined.Login),
            _ => (mode, mode, Icons.Material.Outlined.Lock),
        });
}
