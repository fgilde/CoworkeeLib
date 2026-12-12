using Coworkee.Client.Blazor.Api;
using Coworkee.Client.Blazor.Theming;
using Coworkee.Contracts.Settings;
using Coworkee.Contracts.Theming;
using Microsoft.AspNetCore.Components;

namespace Coworkee.Client.Blazor.Pages;

public partial class UserSettings : IDisposable
{
    /// <summary>Shown as a tab of the account page: without own title.</summary>
    [Parameter] public bool Embedded { get; set; }

    [Inject] private Localization.CoworkeeLocalizer L { get; set; } = null!;

    [Inject] private ICoworkeeApi Api { get; set; } = null!;

    [Inject] private ThemeService ThemeService { get; set; } = null!;

    // set elsewhere (theme picker, tables), not in the form
    internal static readonly IReadOnlySet<string> Hidden = new HashSet<string>(StringComparer.Ordinal) { ThemeSettings.Mode, ThemeSettings.ThemeId, TableSettings.Views, TableSettings.ClientEntityModes, TableSettings.ReportViews };

    private IReadOnlyList<ThemeDto>? _themes;

    protected override void OnInitialized() => ThemeService.Changed += Refresh;

    protected override async Task OnInitializedAsync() => _themes = await ThemeService.ThemesAsync();

    public void Dispose() => ThemeService.Changed -= Refresh;

    // themes deleted, added or edited elsewhere
    private void Refresh() => InvokeAsync(async () =>
    {
        _themes = await ThemeService.ThemesAsync();
        StateHasChanged();
    });

    private async Task ChooseAsync(Guid id)
    {
        if (_themes?.FirstOrDefault(t => t.Id == id) is { } theme)
        {
            ThemeService.Apply(theme);
            await SaveAsync(ThemeSettings.ThemeId, id.ToString());
        }
    }

    private async Task ModeAsync(string mode)
    {
        ThemeService.SetMode(mode);
        await SaveAsync(ThemeSettings.Mode, mode);
    }

    private async Task UseDefaultAsync()
    {
        await SaveAsync(ThemeSettings.ThemeId, null);
        try
        {
            ThemeService.Apply(await Api.GetCurrentThemeAsync());
        }
        catch (ApiException)
        {
        }
    }

    private Task SaveAsync(string name, string? value) => Api.SetSettingsAsync(SettingScope.User, new Dictionary<string, string?>(StringComparer.Ordinal) { [name] = value });
}
