using System.Globalization;
using Coworkee.Client.Blazor.Api;
using Coworkee.Client.Blazor.Components.Data;
using Coworkee.Client.Blazor.Localization;
using Coworkee.Client.Blazor.RateLimiting;
using Coworkee.Contracts.Identity;
using Coworkee.Contracts.RateLimiting;
using Microsoft.AspNetCore.Components;
using MudBlazor;
using MudBlazor.Extensions;

namespace Coworkee.Client.Blazor.Pages.Admin;

/// <summary>
/// Adds or changes a rate limit rule: target (route with the catalogue's routes to pick from, policy, all API routes), limit and window (presets or own),
/// algorithm, partition, audience (roles, groups), enabled, note. Checks as it is typed what the server checks, among it that an audience rule needs a
/// limit for everyone on its target.
/// </summary>
public partial class RateLimitRuleDialog
{
    private static readonly string[] Methods = ["GET", "POST", "PUT", "PATCH", "DELETE", "HEAD", "OPTIONS"];
    private static readonly (long Seconds, string Text)[] Presets = [(1, "1 s"), (60, "1 min"), (3600, "1 h"), (86400, "1 d")];

    private RateLimitTarget _target = RateLimitTarget.Route;
    private string? _route;
    private string? _method;
    private string? _policy;
    private int? _permits = 60;
    private long _preset = 60;
    private int? _amount;
    private long _unit = 1;
    private RateLimitAlgorithm _algorithm;
    private RateLimitPartition _partition;
    private IReadOnlyCollection<Guid> _roles = [];
    private IReadOnlyCollection<Guid> _groups = [];
    private bool _enabled = true;
    private string? _note;
    private bool _saving;

    [CascadingParameter] private IMudDialogInstance Dialog { get; set; } = null!;

    [Inject] private IRateLimitsApi Api { get; set; } = null!;

    [Inject] private ISnackbar Snackbar { get; set; } = null!;

    [Inject] private CoworkeeLocalizer L { get; set; } = null!;

    /// <summary>The rule to change; null adds one.</summary>
    [Parameter] public RateLimitRuleDto? Rule { get; set; }

    /// <summary>The values a new rule starts with, e.g. the route of a request log entry.</summary>
    [Parameter] public RateLimitRuleRequest? Prefill { get; set; }

    [Parameter] public IReadOnlyList<RateLimitRuleDto> Rules { get; set; } = [];

    [Parameter] public IReadOnlyList<RateLimitRouteDto> Routes { get; set; } = [];

    [Parameter] public IReadOnlyList<RoleDto> Roles { get; set; } = [];

    [Parameter] public IReadOnlyDictionary<Guid, string>? GroupNames { get; set; }

    /// <summary>Opens the editor; true once the rule was saved.</summary>
    public static async Task<bool> ShowAsync(IDialogService dialogs, CoworkeeLocalizer l, RateLimitRuleDto? rule, RateLimitRuleRequest? prefill,
        IReadOnlyList<RateLimitRuleDto> rules, IReadOnlyList<RateLimitRouteDto> routes, IReadOnlyList<RoleDto> roles, IReadOnlyDictionary<Guid, string>? groupNames)
    {
        var parameters = new DialogParameters
        {
            [nameof(Rule)] = rule, [nameof(Prefill)] = prefill, [nameof(Rules)] = rules, [nameof(Routes)] = routes, [nameof(Roles)] = roles, [nameof(GroupNames)] = groupNames,
        };
        var dialog = await dialogs.ShowExAsync<RateLimitRuleDialog>(rule is null ? l["Add rate limit"] : l["Edit rate limit"], parameters, EditDialogExtensions.RightSheet());
        return await dialog.Result is { Canceled: false };
    }

    private bool IsBuiltIn => Rule?.BuiltIn is not null;

    private bool HasAudience => _roles.Count > 0 || _groups.Count > 0;

    private long? Seconds => _preset > 0 ? _preset : _amount is > 0 ? _amount * _unit : null;

    private IEnumerable<string> Policies => Routes.Select(r => r.Policy).Concat(Rules.Select(r => r.Policy)).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase)
        .Order(StringComparer.OrdinalIgnoreCase);

    private List<string> Errors
    {
        get
        {
            var errors = new List<string>();
            if (_permits is not (>= 1 and <= RateLimitRuleRequest.MaxPermitLimit))
            {
                errors.Add(L["Enter from 1 to {0} requests.", RateLimitRuleRequest.MaxPermitLimit.ToString("N0", CultureInfo.CurrentCulture)]);
            }

            if (Seconds is not { } seconds || seconds < 1 || seconds > (long)RateLimitRuleRequest.MaxWindow.TotalSeconds)
            {
                errors.Add(L["The window is a whole number of seconds, from one second to one day."]);
            }

            if (_target == RateLimitTarget.Route && string.IsNullOrWhiteSpace(_route))
            {
                errors.Add(L["Enter the route."]);
            }
            else if (_target == RateLimitTarget.Policy && string.IsNullOrWhiteSpace(_policy))
            {
                errors.Add(L["Choose the policy."]);
            }
            else if (_enabled && HasAudience && !RateLimitText.HasBaseline(_target, _policy, _route, _method, Rules, Routes, Rule?.Id))
            {
                errors.Add(L["An audience rule raises a limit; add a limit for everyone on this target first."]);
            }

            return errors;
        }
    }

    protected override void OnInitialized()
    {
        if (Rule is { } rule)
        {
            Load(rule.Target, rule.Policy, rule.Route, rule.Method, rule.PermitLimit, rule.Window, rule.Algorithm, rule.Partition, rule.RoleIds, rule.GroupIds, rule.Enabled, rule.Note);
        }
        else if (Prefill is { } p)
        {
            Load(p.Target, p.Policy, p.Route, p.Method, p.PermitLimit, p.Window, p.Algorithm, p.Partition, p.RoleIds ?? [], p.GroupIds ?? [], p.Enabled, p.Note);
        }
    }

    private void Load(RateLimitTarget target, string? policy, string? route, string? method, int permits, TimeSpan window, RateLimitAlgorithm algorithm,
        RateLimitPartition partition, IReadOnlyList<Guid> roles, IReadOnlyList<Guid> groups, bool enabled, string? note)
    {
        (_target, _policy, _route, _method, _permits, _algorithm, _partition, _roles, _groups, _enabled, _note) =
            (target, policy, route, method, permits, algorithm, partition, roles, groups, enabled, note);
        var seconds = (long)window.TotalSeconds;
        if (Array.Exists(Presets, p => p.Seconds == seconds))
        {
            _preset = seconds;
            return;
        }

        _preset = 0;
        _unit = seconds % 3600 == 0 ? 3600 : seconds % 60 == 0 ? 60 : 1;
        _amount = (int)(seconds / _unit);
    }

    private void PresetChanged(long seconds)
    {
        if (seconds == 0 && _preset > 0)
        {
            // the custom window starts at the preset it leaves
            (_amount, _unit) = _preset == 86400 ? (24, 3600) : (1, _preset);
        }

        _preset = seconds;
    }

    private string RoleName(Guid id) => Roles.FirstOrDefault(r => r.Id == id)?.Name ?? L["Role"];

    private Task<IEnumerable<string>> SearchRoutesAsync(string? text, CancellationToken cancellationToken)
    {
        var routes = Routes.Where(r => _method is null || r.Method is null || r.Method == _method).Select(r => r.Route).Distinct(StringComparer.OrdinalIgnoreCase);
        return Task.FromResult(string.IsNullOrWhiteSpace(text) ? routes : routes.Where(r => r.Contains(text.Trim(), StringComparison.OrdinalIgnoreCase)));
    }

    private async Task SaveAsync()
    {
        var request = new RateLimitRuleRequest(_target, _target == RateLimitTarget.Policy ? _policy : null, _target == RateLimitTarget.Route ? _route?.Trim() : null,
            _target == RateLimitTarget.Route ? _method : null, _permits ?? 0, TimeSpan.FromSeconds(Seconds ?? 0), _algorithm, _partition,
            IsBuiltIn ? null : [.. _roles], IsBuiltIn ? null : [.. _groups], _enabled, string.IsNullOrWhiteSpace(_note) ? null : _note.Trim());
        _saving = true;
        var saved = await Snackbar.RunAsync(() => Rule switch
        {
            { BuiltIn: { } name } => Api.UpdateBuiltInAsync(name, request),
            { Id: { } id } => Api.UpdateAsync(id, request),
            _ => Api.CreateAsync(request),
        }, L["Saved"]);
        _saving = false;
        if (saved)
        {
            Dialog.Close(DialogResult.Ok(true));
        }
    }
}
