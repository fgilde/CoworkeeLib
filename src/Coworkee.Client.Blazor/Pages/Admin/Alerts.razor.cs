using Coworkee.Client.Blazor.Alerts;
using Coworkee.Client.Blazor.Api;
using Coworkee.Client.Blazor.Components.Data;
using Coworkee.Client.Blazor.Localization;
using Coworkee.Contracts.Alerts;
using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace Coworkee.Client.Blazor.Pages.Admin;

/// <summary>
/// The open alerts (acknowledge one or many), the rules (add, edit, switch, check now, delete with Alerts.Manage) and the history. Every change of a
/// rule or an alert, on any instance and by anyone, reloads the lists of every open page.
/// </summary>
public partial class Alerts
{
    private static readonly string RulesTopic = Contracts.Realtime.RealtimeTopics.Type("AlertRule");
    private static readonly string OccurrencesTopic = Contracts.Realtime.RealtimeTopics.Type("AlertOccurrence");

    private IReadOnlyList<AlertRuleDto> _rules = [];
    private IReadOnlyList<AlertOccurrenceDto> _open = [];
    private IReadOnlyList<AlertOccurrenceDto> _history = [];
    private HashSet<AlertOccurrenceDto> _selected = [];
    private Dictionary<Guid, string> _names = [];
    private string? _search;
    private Guid? _rule;
    private int _tab;
    private bool _busy;
    private bool _reloading;
    private bool _again;

    [Inject] private IAlertsApi Api { get; set; } = null!;

    [Inject] private ICoworkeeApi Coworkee { get; set; } = null!;

    [Inject] private CoworkeeLocalizer L { get; set; } = null!;

    [Inject] private IDialogService Dialogs { get; set; } = null!;

    [Inject] private ISnackbar Snackbar { get; set; } = null!;

    [Inject] private TimeProvider? Clock { get; set; }

    private IEnumerable<AlertOccurrenceDto> VisibleOpen => _open.Where(o => (_rule is null || o.RuleId == _rule) && Matches(o));

    private bool Matches(AlertOccurrenceDto o) => string.IsNullOrWhiteSpace(_search)
        || new[] { o.Label, o.RuleName, o.EntitySet, o.Value, o.EntityId.ToString() }.Any(t => t?.Contains(_search.Trim(), StringComparison.OrdinalIgnoreCase) == true);

    protected override Task OnInitializedAsync() => RunAsync(() => Task.CompletedTask);

    // anything changed somewhere: reload once, and once more if more arrived meanwhile (a check raising many alerts sends many events)
    private async Task ChangedAsync(Contracts.Realtime.RealtimeEnvelope envelope)
    {
        if (_reloading)
        {
            _again = true;
            return;
        }

        _reloading = true;
        try
        {
            do
            {
                _again = false;
                await LoadAsync();
                StateHasChanged();
            }
            while (_again);
        }
        finally
        {
            _reloading = false;
        }
    }

    private static IEnumerable<AlertOccurrenceDto> Unacknowledged(IEnumerable<AlertOccurrenceDto> occurrences) => occurrences.Where(o => o.AcknowledgedAt is null);

    private async Task AcknowledgeAsync(IEnumerable<AlertOccurrenceDto> occurrences)
    {
        var ids = occurrences.Select(o => o.Id).ToList();
        var done = 0;
        await RunAsync(async () => done = await Api.AcknowledgeAsync(ids));
        _selected = [];
        if (done > 0)
        {
            Snackbar.Add(L["{0} alerts acknowledged", done], Severity.Success);
        }
    }

    private void ShowOpen(AlertRuleDto rule)
    {
        _rule = rule.Id;
        _tab = 0;
    }

    private Task CreateAsync() => OpenAsync(L["Add rule"], null);

    private Task EditAsync(AlertRuleDto rule) => OpenAsync(L["Edit rule"], rule);

    private async Task OpenAsync(string title, AlertRuleDto? rule)
    {
        var dialog = await Dialogs.ShowSideSheetAsync<AlertRuleDialog>(title, new DialogParameters<AlertRuleDialog> { { d => d.Rule, rule } }, o => o.MaxWidth = MaxWidth.Large);
        if (await dialog.Result is { Canceled: false })
        {
            await RunAsync(() => Task.CompletedTask);
        }
    }

    private Task SwitchAsync(AlertRuleDto rule, bool on) =>
        RunAsync(() => Api.UpdateAsync(rule.Id, rule.Rule with { IsActive = on }), on ? L["Rule switched on"] : L["Rule switched off"]);

    private Task RunAsync(AlertRuleDto rule) => RunAsync(() => Api.RunAsync(rule.Id), L["Rule checked"]);

    private async Task DeleteAsync(AlertRuleDto rule)
    {
        if (await Dialogs.ConfirmAsync(L["Delete"], L["Delete {0} with its open alerts and its history? This cannot be undone.", rule.Rule.Name], L["Delete"], L["Cancel"],
                Icons.Material.Outlined.DeleteForever))
        {
            await RunAsync(() => Api.DeleteAsync(rule.Id));
        }
    }

    /// <summary>Why the row alerts, in the reader's language.</summary>
    private string Why(AlertOccurrenceDto o) => o.Condition switch
    {
        AlertCondition.Overdue => L["{0} was due on {1}", o.Field ?? string.Empty, o.Value ?? string.Empty],
        AlertCondition.Stale => L["{0} has not changed since {1}", o.Field ?? string.Empty, o.Value ?? string.Empty],
        AlertCondition.Changed => L["{0} changed from {1} to {2}", o.Field ?? string.Empty, o.Previous ?? "-", o.Value ?? "-"],
        _ => L["Matches the rule"],
    };

    /// <summary>The rule's condition in a few words.</summary>
    private string Condition(AlertRuleRequest r)
    {
        var filtered = string.IsNullOrWhiteSpace(r.Filter) ? string.Empty : " · " + L["filtered"];
        return r.Condition switch
        {
            AlertCondition.Overdue when r.EmptyField is { } empty => L["{0} overdue by {1} while {2} is empty", r.DateField ?? string.Empty, Period(r.Period), empty] + filtered,
            AlertCondition.Overdue => L["{0} overdue by {1}", r.DateField ?? string.Empty, Period(r.Period)] + filtered,
            AlertCondition.Stale => L["{0} older than {1}", r.DateField ?? string.Empty, Period(r.Period)] + filtered,
            AlertCondition.Changed when r.Period > TimeSpan.Zero => L["{0} moves by more than {1}", r.DateField ?? string.Empty, Period(r.Period)] + filtered,
            AlertCondition.Changed when r.Amount > 0 => L["{0} changes by more than {1}", r.DateField ?? string.Empty, r.Amount!.Value.ToString("0.####")] + filtered,
            AlertCondition.Changed => L["{0} changes", r.DateField ?? string.Empty] + filtered,
            _ => string.IsNullOrWhiteSpace(r.Filter) ? L["Every row"] : L["Rows that match the filter"],
        };
    }

    private string Period(TimeSpan? period) => AlertTexts.Period(L, period);

    private string Recipients(AlertRuleRequest r)
    {
        var parts = new List<string>();
        if (r.RecipientUserIds is { Count: > 0 } users)
        {
            parts.Add(L["{0} users", users.Count]);
        }

        if (r.RecipientRoles is { Count: > 0 } roles)
        {
            parts.Add(string.Join(", ", roles));
        }

        if (r.RecipientGroupIds is { Count: > 0 } groups)
        {
            parts.Add(L["{0} groups", groups.Count]);
        }

        return parts.Count == 0 ? L["Nobody, the list only"] : string.Join(" · ", parts);
    }

    private string NameOf(Guid? userId) => userId is { } id ? _names.GetValueOrDefault(id) ?? L["Someone"] : string.Empty;

    private string Ago(DateTimeOffset at) => AlertTexts.Ago(L, (Clock ?? TimeProvider.System).GetUtcNow() - at);

    private async Task LoadAsync()
    {
        await Snackbar.RunAsync(async () =>
        {
            var rules = Api.GetRulesAsync();
            var open = Api.GetOccurrencesAsync();
            var history = Api.GetOccurrencesAsync(open: false);
            (_rules, _open, _history) = (await rules, await open, await history);
            _selected = [.. _selected.Where(s => _open.Any(o => o.Id == s.Id))];
        });
        var who = _open.Concat(_history).Select(o => o.AcknowledgedBy).OfType<Guid>().Where(id => !_names.ContainsKey(id)).Distinct().ToList();
        if (who.Count > 0)
        {
            try
            {
                foreach (var (id, name) in await Coworkee.GetUserNamesAsync(who))
                {
                    _names[id] = name;
                }
            }
            catch (ApiException)
            {
                // names are a nicety: without them the column says "Someone"
            }
        }
    }

    private async Task RunAsync(Func<Task> action, string? success = null)
    {
        _busy = true;
        try
        {
            await Snackbar.RunAsync(action, success);
            await LoadAsync();
        }
        finally
        {
            _busy = false;
        }
    }
}
