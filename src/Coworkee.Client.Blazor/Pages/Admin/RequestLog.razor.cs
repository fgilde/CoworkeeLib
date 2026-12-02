using Coworkee.Client.Blazor.Api;
using Coworkee.Client.Blazor.Auditing;
using Coworkee.Client.Blazor.Components.Data;
using Coworkee.Client.Blazor.Data;
using Coworkee.Client.Blazor.Localization;
using Coworkee.Client.Blazor.RateLimiting;
using Coworkee.Client.Blazor.Security;
using Coworkee.Contracts.Auditing;
using Coworkee.Contracts.RateLimiting;
using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace Coworkee.Client.Blazor.Pages.Admin;

public partial class RequestLog
{
    private static readonly string[] SearchFields = [nameof(RequestLogDto.Path), nameof(RequestLogDto.RequestType), nameof(RequestLogDto.Ip)];
    private CoworkeeDataTable<RequestLogDto> _table = null!;
    private DateRange? _range;
    // the routes with their limits, for managers of rate limits in the system tenant; null hides the limit chips and the action
    private Dictionary<string, RateLimitRouteDto>? _catalogue;

    [Inject] private CoworkeeLocalizer L { get; set; } = null!;

    [Inject] private PermissionStore Permissions { get; set; } = null!;

    [Inject] private IRateLimitsApi RateLimits { get; set; } = null!;

    [Inject] private ICoworkeeApi Identity { get; set; } = null!;

    [Inject] private IDialogService Dialogs { get; set; } = null!;

    private string? Filter => ODataFilter.And(LogPeriod.From(_range, nameof(RequestLogDto.At)), LogPeriod.To(_range, nameof(RequestLogDto.At)));

    protected override async Task OnInitializedAsync()
    {
        if (!await Permissions.HasAsync(RateLimitPermissions.Manage))
        {
            return;
        }

        try
        {
            _catalogue = (await RateLimits.GetRoutesAsync()).DistinctBy(r => RateLimitText.Key(r.Route, r.Method))
                .ToDictionary(r => RateLimitText.Key(r.Route, r.Method), StringComparer.OrdinalIgnoreCase);
        }
        catch (ApiException)
        {
            // another tenant than the system tenant: no limits to show
        }
    }

    private async Task CreateLimitAsync(string route, string? method, RateLimitRouteDto? known)
    {
        var rules = RateLimits.GetRulesAsync();
        var routes = RateLimits.GetRoutesAsync();
        IReadOnlyList<Contracts.Identity.RoleDto> roles = [];
        try
        {
            roles = await Identity.GetRolesAsync();
        }
        catch (ApiException)
        {
        }

        if (await RateLimitRuleDialog.ShowAsync(Dialogs, L, null, RateLimitText.NewRule(route, method, known), await rules, await routes, roles, null))
        {
            await OnInitializedAsync();
        }
    }

    private static Color StatusColor(int status) => status switch
    {
        >= 500 => Color.Error,
        >= 400 => Color.Warning,
        _ => Color.Success,
    };

    private async Task RangeAsync(DateRange? range)
    {
        _range = range;
        StateHasChanged();
        await Task.Yield();
        await _table.ReloadAsync();
    }
}
