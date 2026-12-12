using Microsoft.AspNetCore.Components;

namespace Coworkee.Ide.Components;

/// <summary>Follows the IDE: its theme changes recolour the page, its navigate lines (context menus) open a page.</summary>
public partial class MainLayout : IDisposable
{
    private IdeTheme _theme = null!;

    [Inject] private IdeChannel Channel { get; set; } = null!;

    [Inject] private NavigationManager Navigation { get; set; } = null!;

    protected override void OnInitialized()
    {
        _theme = Channel.Theme;
        Channel.ThemeChanged += OnThemeChanged;
        Channel.NavigateRequested += OnNavigateRequested;
    }

    private void OnThemeChanged(IdeTheme theme) => _ = InvokeAsync(() =>
    {
        _theme = theme;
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
