using Coworkee.Client.Blazor.Alerts;
using Coworkee.Client.Blazor.Api;
using Coworkee.Client.Blazor.Localization;
using Coworkee.Contracts.Alerts;
using Coworkee.Contracts.DataFilters;
using Coworkee.Contracts.Query;
using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace Coworkee.Client.Blazor.Pages.Admin;

/// <summary>
/// Adds or edits an alert rule: the entity and severity, the condition (every matching row, overdue, stale, changed) with its fields and period, the
/// filter of the query builder, the recipients and the advanced texts. The preview beside it shows, a moment after every change, how many rows the rule
/// finds now and the first of them, read with the current user's permissions. Closes with true after saving.
/// </summary>
public partial class AlertRuleDialog : IDisposable
{
    private static readonly (AlertCondition Kind, string Title, string Text, string Icon)[] Kinds =
    [
        (AlertCondition.None, "Every matching row", "Each row that matches the filter alerts.", Icons.Material.Outlined.FilterAlt),
        (AlertCondition.Overdue, "Overdue", "A date has passed, e.g. the arrival, while nothing happened.", Icons.Material.Outlined.EventBusy),
        (AlertCondition.Stale, "No update", "A date is too old, e.g. no tracking update for days.", Icons.Material.Outlined.HourglassBottom),
        (AlertCondition.Changed, "Changed", "A field moves by more than allowed, e.g. the arrival by two days.", Icons.Material.Outlined.CompareArrows),
    ];

    private IReadOnlyList<string> _sets = [];
    private IReadOnlyList<DataFilterFieldDto> _fields = [];
    private IReadOnlyList<string> _roleNames = [];
    private string _name = string.Empty;
    private string? _description;
    private string? _set;
    private AlertSeverity _severity = AlertSeverity.Warning;
    private bool _active = true;
    private AlertCondition _condition;
    private string? _dateField;
    private string? _emptyField;
    private int _periodAmount;
    private PeriodUnit _periodUnit = PeriodUnit.Days;
    private decimal? _amount;
    private QueryGroup _filter = new();
    private List<Guid> _users = [];
    private List<string> _roles = [];
    private List<Guid> _groups = [];
    private string? _labelField;
    private int _interval = 15;
    private string? _link;
    private string? _notificationType;
    private string? _signal;
    private string? _problem;
    private bool _busy;
    private AlertPreviewDto? _preview;
    private string? _previewError;
    private bool _previewing;
    private CancellationTokenSource? _previewCancel;

    [CascadingParameter] private IMudDialogInstance Dialog { get; set; } = null!;

    [Inject] private IAlertsApi Api { get; set; } = null!;

    [Inject] private ICoworkeeApi Coworkee { get; set; } = null!;

    [Inject] private CoworkeeLocalizer L { get; set; } = null!;

    [Inject] private TimeProvider? Clock { get; set; }

    /// <summary>The rule to edit; null adds one.</summary>
    [Parameter] public AlertRuleDto? Rule { get; set; }

    /// <summary>How long the preview waits after a change before it asks again.</summary>
    [Parameter] public TimeSpan PreviewDelay { get; set; } = TimeSpan.FromMilliseconds(400);

    internal enum PeriodUnit
    {
        Minutes,
        Hours,
        Days,
    }

    private bool CanSave => _name.Trim().Length > 0 && _set is not null && (_condition == AlertCondition.None || _dateField is not null)
        && (_condition != AlertCondition.Stale || Period > TimeSpan.Zero);

    private bool UsesPeriod => _condition is AlertCondition.Overdue or AlertCondition.Stale || (_condition == AlertCondition.Changed && SelectedIsDate);

    private bool SelectedIsNumber => _fields.FirstOrDefault(f => f.Name == _dateField)?.Type == QueryFieldType.Number;

    private bool SelectedIsDate => _fields.FirstOrDefault(f => f.Name == _dateField)?.Type is QueryFieldType.Date or QueryFieldType.DateTime;

    private int RecipientCount => _users.Count + _roles.Count + _groups.Count;

    private TimeSpan? Period => _periodAmount <= 0 ? null : _periodUnit switch
    {
        PeriodUnit.Minutes => TimeSpan.FromMinutes(_periodAmount),
        PeriodUnit.Hours => TimeSpan.FromHours(_periodAmount),
        _ => TimeSpan.FromDays(_periodAmount),
    };

    private string FieldLabel => _condition switch
    {
        AlertCondition.Overdue => L["Due date"],
        AlertCondition.Stale => L["Last update"],
        _ => L["Watched field"],
    };

    private string PeriodLabel => _condition switch
    {
        AlertCondition.Overdue => L["Overdue after"],
        AlertCondition.Stale => L["No update for"],
        _ => L["Moves by more than"],
    };

    // own properties only: dates for overdue and stale, dates and numbers for changes
    private IEnumerable<DataFilterFieldDto> FieldChoices => _fields.Where(f => f.Name.IndexOf('.') < 0 && (f.Type is QueryFieldType.Date or QueryFieldType.DateTime
        || (_condition == AlertCondition.Changed && f.Type is QueryFieldType.Number or QueryFieldType.Text or QueryFieldType.Enum or QueryFieldType.Boolean)));

    protected override async Task OnInitializedAsync()
    {
        if (Rule?.Rule is { } r)
        {
            (_name, _description, _set, _severity, _active, _condition, _dateField, _emptyField) =
                (r.Name, r.Description, r.EntitySet, r.Severity, r.IsActive, r.Condition, r.DateField, r.EmptyField);
            (_amount, _labelField, _interval, _link, _notificationType, _signal) = (r.Amount, r.LabelField, r.IntervalMinutes, r.Link, r.NotificationType, r.Signal);
            (_users, _roles, _groups) = ([.. r.RecipientUserIds ?? []], [.. r.RecipientRoles ?? []], [.. r.RecipientGroupIds ?? []]);
            _filter = (r.Filter is { } json ? QueryJson.Deserialize(json) : null) ?? new QueryGroup();
            (_periodAmount, _periodUnit) = Split(r.Period);
        }

        await RunAsync(async () => _sets = await Api.GetSetsAsync());
        try
        {
            _roleNames = [.. (await Coworkee.GetRolesAsync()).Select(r => r.Name)];
        }
        catch (ApiException)
        {
            // without the right to list roles the saved ones stay choosable
        }

        if (_set is not null)
        {
            await LoadSetAsync();
        }
    }

    private async Task SetChangedAsync(string set)
    {
        if (set == _set)
        {
            return;
        }

        (_set, _dateField, _emptyField, _labelField, _filter) = (set, null, null, null, new QueryGroup());
        await LoadSetAsync();
    }

    private async Task LoadSetAsync()
    {
        await RunAsync(async () => _fields = await Api.GetFieldsAsync(_set!));
        Changed();
    }

    private Task<IReadOnlyList<DataFilterFieldDto>> LoadFieldsAsync(string set, IReadOnlyCollection<string> paths) => Api.GetFieldsAsync(set, paths);

    private void ConditionChanged(AlertCondition condition)
    {
        if (condition == _condition)
        {
            return;
        }

        _condition = condition;
        if (_dateField is not null && !FieldChoices.Any(f => f.Name == _dateField))
        {
            _dateField = null;
        }

        Changed();
    }

    private void FilterChanged(QueryGroup filter)
    {
        _filter = filter;
        Changed();
    }

    /// <summary>Something the preview depends on changed: ask again after <see cref="PreviewDelay"/>, the last change wins.</summary>
    private void Changed()
    {
        _previewCancel?.Cancel();
        var cancel = _previewCancel = new CancellationTokenSource();
        _ = InvokeAsync(() => PreviewAsync(cancel.Token));
    }

    private async Task PreviewAsync(CancellationToken cancellationToken)
    {
        try
        {
            await Task.Delay(PreviewDelay, Clock ?? TimeProvider.System, cancellationToken);
            if (_set is null || (_condition != AlertCondition.None && _dateField is null))
            {
                (_preview, _previewError) = (null, _set is null ? null : L["Choose the field the condition reads."]);
                StateHasChanged();
                return;
            }

            _previewing = true;
            StateHasChanged();
            var preview = await Api.PreviewAsync(Request() with { Name = _name.Trim().Length > 0 ? _name : "Preview" }, cancellationToken);
            (_preview, _previewError) = (preview, null);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return;
        }
        catch (ApiException exception)
        {
            (_preview, _previewError) = (null, Message(exception));
        }

        _previewing = false;
        StateHasChanged();
    }

    private AlertRuleRequest Request() => new(
        _name.Trim(), _set ?? string.Empty, _filter.IsEmpty ? null : QueryJson.Serialize(_filter), _condition, _condition == AlertCondition.None ? null : _dateField,
        _condition == AlertCondition.Overdue ? _emptyField : null, UsesPeriod ? Period : null, _condition == AlertCondition.Changed && SelectedIsNumber ? _amount : null, _severity,
        _interval, _users, _roles, _groups, _description, _labelField, Blank(_notificationType), Blank(_link), Blank(_signal), _active);

    private async Task SaveAsync()
    {
        _busy = true;
        _problem = null;
        try
        {
            if (Rule is { } rule)
            {
                await Api.UpdateAsync(rule.Id, Request());
            }
            else
            {
                await Api.CreateAsync(Request());
            }

            Dialog.Close(DialogResult.Ok(true));
        }
        catch (ApiException exception)
        {
            _problem = Message(exception);
        }
        finally
        {
            _busy = false;
        }
    }

    private string Message(ApiException exception) =>
        exception.Errors is { Count: > 0 } errors ? string.Join(" ", errors.SelectMany(e => e.Value).Select(m => L.Server(m, null))) : exception.Message;

    private async Task RunAsync(Func<Task> action)
    {
        try
        {
            await action();
        }
        catch (ApiException exception)
        {
            _problem = Message(exception);
        }
    }

    private static string? Blank(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    private static (int, PeriodUnit) Split(TimeSpan? period) => period switch
    {
        null => (0, PeriodUnit.Days),
        { TotalDays: >= 1 } p when p.TotalDays % 1 == 0 => ((int)p.TotalDays, PeriodUnit.Days),
        { TotalHours: >= 1 } p when p.TotalHours % 1 == 0 => ((int)p.TotalHours, PeriodUnit.Hours),
        var p => ((int)p.Value.TotalMinutes, PeriodUnit.Minutes),
    };

    private void Cancel() => Dialog.Cancel();

    public void Dispose() => _previewCancel?.Cancel();
}
