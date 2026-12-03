using Coworkee.Client.Blazor.Api;
using Coworkee.Client.Blazor.Components.Data;
using Coworkee.Client.Blazor.Data;
using Coworkee.Client.Blazor.Localization;
using Coworkee.Client.Blazor.RateLimiting;
using Coworkee.Contracts.Identity;
using Coworkee.Contracts.RateLimiting;
using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace Coworkee.Client.Blazor.Pages.Admin;

/// <summary>
/// Every route of the API with the limits a caller gets on it, the rules for all routes and policies on top, a rule editor, and "who gets what" for a user.
/// Reloads when someone else changes a rule (realtime topic of the RateLimit entity).
/// </summary>
public partial class RateLimits
{
    private IReadOnlyList<RateLimitRuleDto> _rules = [];
    private IReadOnlyList<RateLimitRouteDto> _routes = [];
    private IReadOnlyList<RoleDto> _roles = [];
    private Dictionary<Guid, string> _groupNames = [];
    private string? _error;
    private bool _busy = true;
    private RateLimitingStatusDto? _status;
    private string? _search;
    private string? _module;
    private bool _onlyLimited;
    private bool _grouped;
    private Guid? _previewUser;
    private bool _previewing;
    // the user's limits on the routes where they can differ from everyone's; the all-routes limit the user gets on the other routes
    private Dictionary<string, IReadOnlyList<RateLimitRuleDto>> _preview = [];
    private RateLimitRuleDto? _previewAllRoutes;

    [Inject] private IRateLimitsApi Api { get; set; } = null!;

    [Inject] private ICoworkeeApi Identity { get; set; } = null!;

    [Inject] private IODataClient OData { get; set; } = null!;

    [Inject] private CoworkeeLocalizer L { get; set; } = null!;

    [Inject] private IDialogService Dialogs { get; set; } = null!;

    [Inject] private ISnackbar Snackbar { get; set; } = null!;

    /// <summary>Rules for all routes and policies, and route rules for routes the API does not have.</summary>
    private List<RateLimitRuleDto> GeneralRules =>
    [
        .. _rules.Where(r => r.Target != RateLimitTarget.Route || !_routes.Any(route => Applies(r, route)))
            .OrderBy(r => r.Target).ThenBy(r => r.Policy, StringComparer.OrdinalIgnoreCase).ThenBy(r => r.HasAudience),
    ];

    private IEnumerable<string> Modules => _routes.Select(r => r.Tag).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase);

    private List<RateLimitRouteDto> Visible =>
    [
        .. _routes.Where(r => _module is null || string.Equals(r.Tag, _module, StringComparison.OrdinalIgnoreCase))
            .Where(r => !_onlyLimited || r.Effective.Any(e => e.Target != RateLimitTarget.AllRoutes))
            .Where(r => string.IsNullOrWhiteSpace(_search) || new[] { r.Route, r.Method, r.Tag, r.Policy }.Any(v => v?.Contains(_search.Trim(), StringComparison.OrdinalIgnoreCase) == true)),
    ];

    protected override async Task OnInitializedAsync()
    {
        try
        {
            _roles = await Identity.GetRolesAsync();
        }
        catch (ApiException)
        {
            // the role picker stays empty; groups and everything else still work
        }

        await LoadAsync();
    }

    private async Task LoadAsync()
    {
        _busy = true;
        try
        {
            var rules = Api.GetRulesAsync();
            var routes = Api.GetRoutesAsync();
            var status = StatusAsync();
            (_rules, _routes) = (await rules, await routes);
            _status = await status;
            _error = null;
            await LoadGroupNamesAsync();
        }
        catch (ApiException exception)
        {
            _error = exception.Status == 403 ? L["Rate limits hold for every tenant; they are managed from the system tenant."] : exception.Message;
        }
        finally
        {
            _busy = false;
        }

        if (_previewUser is { } user)
        {
            await PreviewAsync(user);
        }

        await InvokeAsync(StateHasChanged);
    }

    // the notice is a hint: without an answer the page works as usual
    private async Task<RateLimitingStatusDto?> StatusAsync()
    {
        try
        {
            return await Api.GetStatusAsync();
        }
        catch (ApiException)
        {
            return null;
        }
    }

    private async Task LoadGroupNamesAsync()
    {
        var missing = _rules.SelectMany(r => r.GroupIds).Distinct().Where(id => !_groupNames.ContainsKey(id)).ToList();
        if (missing.Count == 0)
        {
            return;
        }

        try
        {
            var page = await OData.QueryAsync<GroupName>("Groups", new ODataQuery { Filter = $"Id in ({string.Join(',', missing)})", Select = "Id,Name", Count = false });
            foreach (var group in page.Items)
            {
                _groupNames[group.Id] = group.Name;
            }
        }
        catch (ApiException)
        {
            // without the permission to see groups the chips say "Group"
        }
    }

    // a route rule of the route (any of its methods or this one) or a rule of its policy
    private static bool Applies(RateLimitRuleDto rule, RateLimitRouteDto route) => rule.Target switch
    {
        RateLimitTarget.Route => string.Equals(RateLimitText.Normalize(rule.Route ?? string.Empty), RateLimitText.Normalize(route.Route), StringComparison.OrdinalIgnoreCase)
            && (rule.Method is null || route.Method is null || string.Equals(rule.Method, route.Method, StringComparison.OrdinalIgnoreCase)),
        RateLimitTarget.Policy => route.Policy is not null && string.Equals(rule.Policy, route.Policy, StringComparison.OrdinalIgnoreCase),
        _ => false,
    };

    private List<RateLimitRuleDto> RulesOf(RateLimitRouteDto route) => [.. _rules.Where(r => Applies(r, route)).OrderBy(r => r.Target).ThenBy(r => r.HasAudience)];

    private IReadOnlyList<RateLimitRuleDto> LimitsOf(RateLimitRouteDto route) =>
        _previewUser is null ? route.Effective
        : _preview.TryGetValue(RateLimitText.Key(route.Route, route.Method), out var limits) ? limits
        : [.. route.Effective.Select(e => e.Target == RateLimitTarget.AllRoutes && _previewAllRoutes is { } winner ? winner : e)];

    private string Audience(RateLimitRuleDto rule)
    {
        var names = rule.RoleIds.Select(id => _roles.FirstOrDefault(r => r.Id == id)?.Name ?? L["Role"])
            .Concat(rule.GroupIds.Select(id => _groupNames.GetValueOrDefault(id) ?? L["Group"])).ToList();
        return names.Count <= 2 ? string.Join(", ", names) : $"{names[0]}, {names[1]} +{names.Count - 2}";
    }

    private string Describe(RateLimitRuleDto rule) =>
        string.Join(" · ", new[] { RateLimitText.Target(rule, L), RateLimitText.Chip(rule, L), RateLimitText.Algorithm(rule.Algorithm, L), rule.HasAudience ? Audience(rule) : null }
            .OfType<string>());

    private async Task PreviewAsync(Guid? user)
    {
        _previewUser = user;
        _preview = [];
        _previewAllRoutes = null;
        if (user is not { } id)
        {
            return;
        }

        _previewing = true;
        try
        {
            // only where audience rules can make a difference: routes with own or policy audience rules, and once the rules for all routes
            var specific = _routes.Where(r => r.Rules.Any(x => x.HasAudience && x.Target != RateLimitTarget.AllRoutes))
                .DistinctBy(r => RateLimitText.Key(r.Route, r.Method)).ToList();
            // a few at a time: a policy audience rule over many routes must not run into a strict limit for all routes itself
            using var slots = new SemaphoreSlim(4);
            var results = await Task.WhenAll(specific.Select(async r =>
            {
                await slots.WaitAsync();
                try
                {
                    return (Key: RateLimitText.Key(r.Route, r.Method), Limits: await Api.PreviewAsync(id, r.Route, r.Method));
                }
                finally
                {
                    slots.Release();
                }
            }));
            _preview = results.ToDictionary(r => r.Key, r => r.Limits);
            if (_rules.Any(r => r is { Enabled: true, Target: RateLimitTarget.AllRoutes, HasAudience: true })
                && _routes.FirstOrDefault(r => !specific.Contains(r) && r.Effective.Any(e => e.Target == RateLimitTarget.AllRoutes)) is { } probe)
            {
                _previewAllRoutes = (await Api.PreviewAsync(id, probe.Route, probe.Method)).FirstOrDefault(r => r.Target == RateLimitTarget.AllRoutes);
            }
        }
        catch (ApiException exception)
        {
            Snackbar.Add(SnackbarApiExtensions.Describe(exception), Severity.Error);
        }
        finally
        {
            _previewing = false;
        }
    }

    private Task AddAsync(RateLimitRouteDto? route) =>
        OpenAsync(null, route is null ? null : RateLimitText.NewRule(route.Route, route.Method, route));

    private Task EditAsync(RateLimitRuleDto rule) => OpenAsync(rule, null);

    private async Task OpenAsync(RateLimitRuleDto? rule, RateLimitRuleRequest? prefill)
    {
        if (await RateLimitRuleDialog.ShowAsync(Dialogs, L, rule, prefill, _rules, _routes, _roles, _groupNames))
        {
            await LoadAsync();
        }
    }

    private Task ToggleAsync(RateLimitRuleDto rule)
    {
        var request = ToRequest(rule) with { Enabled = !rule.Enabled };
        return RunAsync(() => rule.BuiltIn is { } name ? Api.UpdateBuiltInAsync(name, request) : Api.UpdateAsync(rule.Id!.Value, request));
    }

    private async Task DeleteAsync(RateLimitRuleDto rule)
    {
        if (await Dialogs.ConfirmAsync(L["Delete rule"], L["Delete the rule {0}?", $"{RateLimitText.Target(rule, L)} · {RateLimitText.Chip(rule, L)}"], L["Delete"], L["Cancel"],
                Icons.Material.Outlined.Delete))
        {
            await RunAsync(() => Api.DeleteAsync(rule.Id!.Value));
        }
    }

    private async Task ResetAsync(RateLimitRuleDto rule)
    {
        if (await Dialogs.ConfirmAsync(L["Reset to default"], L["The rule {0} gets its library or configuration values back.", RateLimitText.Target(rule, L)], L["Reset"], L["Cancel"],
                Icons.Material.Outlined.SettingsBackupRestore))
        {
            await RunAsync(() => Api.ResetBuiltInAsync(rule.BuiltIn));
        }
    }

    private async Task ResetAllAsync()
    {
        if (await Dialogs.ConfirmAsync(L["Reset built-in rules"], L["All built-in rules get their library or configuration values back; your own rules stay."], L["Reset"], L["Cancel"],
                Icons.Material.Outlined.SettingsBackupRestore))
        {
            await RunAsync(() => Api.ResetBuiltInAsync(null));
        }
    }

    private async Task RunAsync(Func<Task> action)
    {
        if (await Snackbar.RunAsync(action, L["Saved"]))
        {
            await LoadAsync();
        }
    }

    private static RateLimitRuleRequest ToRequest(RateLimitRuleDto rule) =>
        new(rule.Target, rule.Policy, rule.Route, rule.Method, rule.PermitLimit, rule.Window, rule.Algorithm, rule.Partition, rule.RoleIds, rule.GroupIds, rule.Enabled, rule.Note);

    private sealed record GroupName(Guid Id, string Name);
}
