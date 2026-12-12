using Coworkee.Client.Blazor.Localization;
using Coworkee.Client.Blazor.Security;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;

namespace Coworkee.Client.Blazor.Pages.Admin;

public partial class Settings
{
    private bool _system = true;
    private MudBlazor.MudTabs? _tabs;
    private IDisposable? _assistant;

    [Inject] private IEnumerable<ClientAppConfiguration> Registrations { get; set; } = null!;

    [Inject] private CoworkeeLocalizer L { get; set; } = null!;

    [Inject] private Ai.AssistantSurface Surface { get; set; } = null!;

    [CascadingParameter] private Task<AuthenticationState>? AuthenticationState { get; set; }

    private IEnumerable<ClientAppConfiguration> Sections => Registrations.OrderByDescending(r => r.IsAppSettings);

    // typed and system wide settings change only from the system organisation
    protected override async Task OnInitializedAsync()
    {
        _system = AuthenticationState is null || !SystemTenant.IsOutside((await AuthenticationState).User);
        // the panels in their order, for the assistant's open_tab and highlight
        List<Ai.AssistantTab> tabs = _system
            ? [.. Sections.Select(r => new Ai.AssistantTab(r.Section, L[r.Title])), new("system", L["System"])]
            : [];
        tabs.Add(new("tenant", L["Tenant"]));
        _assistant = Surface.Register(Ai.AssistantTabs.Of("settings", tabs, () => _tabs));
    }

    public void Dispose() => _assistant?.Dispose();
}
