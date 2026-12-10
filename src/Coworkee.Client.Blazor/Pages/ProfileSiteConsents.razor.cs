using Coworkee.Client.Blazor.Api;
using Coworkee.Client.Blazor.Data;
using Coworkee.Client.Blazor.Localization;
using Coworkee.Contracts.Settings;
using Coworkee.Contracts.Widgets;
using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace Coworkee.Client.Blazor.Pages;

/// <summary>
/// The sites the user allowed on the sign-in page of the web components (his client values <see cref="WidgetOrigin.ConsentKeyPrefix"/>, the value
/// names the site); revoking deletes the value. Live: a consent given or revoked in another tab or on the sign-in page shows at once. Hidden without any.
/// </summary>
public partial class ProfileSiteConsents : IDisposable
{
    private IReadOnlyList<(string Key, string Origin)>? _sites;
    private bool _busy;

    [Inject] private IClientValues Values { get; set; } = null!;

    [Inject] private ISnackbar Snackbar { get; set; } = null!;

    [Inject] private CoworkeeLocalizer L { get; set; } = null!;

    protected override async Task OnInitializedAsync()
    {
        Values.Changed += Changed;
        await LoadAsync();
    }

    private Task LoadAsync() => Snackbar.RunAsync(async () => _sites = Sites(await Values.GetAllAsync()));

    // only the user's own values with a site address: an older consent without one cannot be shown and asks again anyway
    private static List<(string Key, string Origin)> Sites(IEnumerable<ClientValueDto> values) =>
    [
        .. values.Where(v => v.IsUserValue && v.Key.StartsWith(WidgetOrigin.ConsentKeyPrefix, StringComparison.Ordinal))
            .Select(v => (v.Key, Origin: WidgetOrigin.Normalize(v.Value)))
            .Where(s => s.Origin is not null)
            .Select(s => (s.Key, s.Origin!))
            .OrderBy(s => s.Item2, StringComparer.Ordinal),
    ];

    private async Task RevokeAsync((string Key, string Origin) site)
    {
        _busy = true;
        await Snackbar.RunAsync(() => Values.DeleteAsync(site.Key), L["{0} revoked", site.Origin]);
        _busy = false;
        await LoadAsync();
    }

    private void Changed(ClientValueDto value)
    {
        if (value.Key.StartsWith(WidgetOrigin.ConsentKeyPrefix, StringComparison.Ordinal))
        {
            _ = InvokeAsync(async () =>
            {
                await LoadAsync();
                StateHasChanged();
            });
        }
    }

    public void Dispose() => Values.Changed -= Changed;
}
