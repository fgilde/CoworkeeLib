using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using MudBlazor;

namespace Coworkee.Ide.Components;

/// <summary>Follows the IDE: its theme changes recolour the page, its navigate lines (context menus) open a page.</summary>
public partial class MainLayout : IDisposable
{
    /// <summary>The pages of the navigation rail: address, English text, icon.</summary>
    public static readonly IReadOnlyList<(string Href, string Text, string Icon)> Pages =
    [
        ("", "Overview", Icons.Material.Outlined.Dashboard),
        ("update", "Update", Icons.Material.Outlined.SystemUpdateAlt),
        ("modules", "Modules", Icons.Material.Outlined.ViewModule),
        ("entities", "Entities", Icons.Material.Outlined.TableChart),
        ("migrations", "Migrations", Icons.Material.Outlined.Schema),
        ("texts", "Texts", Icons.Material.Outlined.Translate),
        ("options", "Options", Icons.Material.Outlined.Tune),
        ("permissions", "Permissions", Icons.Material.Outlined.AdminPanelSettings),
        ("database", "Database", Icons.Material.Outlined.Storage),
        ("run", "Run", Icons.Material.Outlined.PlayCircleOutline),
        ("docs", "Docs", Icons.Material.Outlined.MenuBook),
    ];

    private IdeTheme _theme = null!;
    private MudTheme _mudTheme = null!;
    private ErrorBoundary? _boundary;
    private bool _open;

    [Inject] private IdeChannel Channel { get; set; } = null!;

    [Inject] private NavigationManager Navigation { get; set; } = null!;

    [Inject] private IIdeBackend Backend { get; set; } = null!;

    [Inject] private IdeLocalizer L { get; set; } = null!;

    [Inject] private OperationRunner Runner { get; set; } = null!;

    protected override void OnInitialized()
    {
        Apply(Channel.Theme);
        Channel.ThemeChanged += OnThemeChanged;
        Channel.NavigateRequested += OnNavigateRequested;
    }

    // another page gets a fresh start after a failure
    protected override void OnParametersSet() => _boundary?.Recover();

    private void Apply(IdeTheme theme) => (_theme, _mudTheme) = (theme, theme.ToMudTheme());

    private void OnThemeChanged(IdeTheme theme) => _ = InvokeAsync(() =>
    {
        Apply(theme);
        StateHasChanged();
    });

    private void OnNavigateRequested(string path) => _ = InvokeAsync(() => Navigation.NavigateTo(path));

    public void Dispose()
    {
        Channel.ThemeChanged -= OnThemeChanged;
        Channel.NavigateRequested -= OnNavigateRequested;
        GC.SuppressFinalize(this);
    }
}
