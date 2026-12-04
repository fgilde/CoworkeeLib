using Coworkee.Application.Messaging;
using Coworkee.Contracts.Alerts;
using Coworkee.Contracts.DataFilters;
using Coworkee.Contracts.Query;
using Coworkee.Core.Results;
using Coworkee.Core.Security;
using Coworkee.Infrastructure.Persistence;
using Coworkee.OData;
using Coworkee.OData.DataFilters;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Coworkee.Alerts;

internal sealed class AlertHandlers(
    CoworkeeDbContext db, ICurrentUser currentUser, AlertEntities entities, AlertRaiser raiser, IOptions<AlertOptions> options, IServiceProvider services, TimeProvider clock)
    : IHandler<GetAlertRulesQuery, Result<IReadOnlyList<AlertRuleDto>>>,
      IHandler<GetAlertSetsQuery, Result<IReadOnlyList<string>>>,
      IHandler<GetAlertFieldsQuery, Result<IReadOnlyList<DataFilterFieldDto>>>,
      IHandler<PreviewAlertRuleQuery, Result<AlertPreviewDto>>,
      IHandler<CreateAlertRuleCommand, Result<Guid>>,
      IHandler<UpdateAlertRuleCommand, Result>,
      IHandler<DeleteAlertRuleCommand, Result>,
      IHandler<RunAlertRuleCommand, Result>,
      IHandler<GetAlertOccurrencesQuery, Result<IReadOnlyList<AlertOccurrenceDto>>>,
      IHandler<AcknowledgeAlertsCommand, Result<int>>
{
    private static readonly Error NotFound = Error.NotFound("alerts.not_found", "There is no such alert rule.");

    private Guid Me => currentUser.UserId ?? throw new InvalidOperationException("Alert rules are managed by signed-in users.");

    public async Task<Result<IReadOnlyList<AlertRuleDto>>> HandleAsync(GetAlertRulesQuery query, CancellationToken cancellationToken)
    {
        var rules = await db.Set<AlertRule>().AsNoTracking().OrderBy(r => r.Name).ToListAsync(cancellationToken);
        var open = await db.Set<AlertOccurrence>().AsNoTracking().Where(o => o.ClearedAt == null).GroupBy(o => o.RuleId)
            .Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(g => g.Key, g => g.Count, cancellationToken);
        return rules.Select(r => new AlertRuleDto(r.Id, r.ToRequest(), r.OwnerId, r.CreatedAt, r.LastRunAt, r.NextRunAt, r.LastMatched, r.Truncated, r.LastError,
            open.GetValueOrDefault(r.Id))).ToList();
    }

    public async Task<Result<IReadOnlyList<string>>> HandleAsync(GetAlertSetsQuery query, CancellationToken cancellationToken)
    {
        var sets = new List<string>();
        foreach (var set in entities.Sets)
        {
            if (await ODataEntityAccess.IsGrantedAsync(services, set.EntityType, cancellationToken))
            {
                sets.Add(set.EntitySet);
            }
        }

        return sets;
    }

    public async Task<Result<IReadOnlyList<DataFilterFieldDto>>> HandleAsync(GetAlertFieldsQuery query, CancellationToken cancellationToken)
    {
        if (entities.Find(query.EntitySet) is not { } set)
        {
            return Error.Validation("entitySet", $"Rules cannot watch '{query.EntitySet}'.");
        }

        if (!await ODataEntityAccess.IsGrantedAsync(services, set.EntityType, cancellationToken))
        {
            return Error.Forbidden("alerts.set_forbidden", $"You may not read {set.EntitySet}.");
        }

        // a rule may name only what its owner reads: protected properties he lacks the permission for are left out
        var fields = new List<DataFilterFieldDto>();
        foreach (var field in await EntityQueryRules.FieldsAsync(services, set, query.Paths, cancellationToken))
        {
            if (await EntityQueryRules.UnreadableAsync(services, set, [field.Name], cancellationToken) is null)
            {
                fields.Add(field);
            }
        }

        return fields;
    }

    public async Task<Result<AlertPreviewDto>> HandleAsync(PreviewAlertRuleQuery query, CancellationToken cancellationToken)
    {
        var set = entities.Find(query.Rule.EntitySet)!;
        var rule = new AlertRule { Name = query.Rule.Name, EntitySet = set.EntitySet, TenantId = currentUser.TenantId ?? Guid.Empty, OwnerId = Me };
        Apply(rule, query.Rule, set);
        // the current user's rights, not an owner's: the editor never shows what its user may not read
        var (count, rows, problem) = await AlertRows.PreviewAsync(services, set, rule, clock.GetUtcNow(), options.Value.PreviewRows, cancellationToken);
        return new AlertPreviewDto(count, [.. rows.Select(r => new AlertPreviewRowDto(r.Id, r.Label, r.Value))], problem);
    }

    public Task<Result<Guid>> HandleAsync(CreateAlertRuleCommand command, CancellationToken cancellationToken)
    {
        var set = entities.Find(command.Rule.EntitySet)!;
        var rule = new AlertRule { Name = command.Rule.Name, EntitySet = set.EntitySet, TenantId = currentUser.TenantId!.Value, OwnerId = Me };
        Apply(rule, command.Rule, set);
        db.Add(rule);
        return Task.FromResult<Result<Guid>>(rule.Id);
    }

    public async Task<Result> HandleAsync(UpdateAlertRuleCommand command, CancellationToken cancellationToken)
    {
        if (await db.Set<AlertRule>().FirstOrDefaultAsync(r => r.Id == command.Id, cancellationToken) is not { } rule)
        {
            return NotFound;
        }

        Apply(rule, command.Rule, entities.Find(command.Rule.EntitySet)!);
        return Result.Success();
    }

    public async Task<Result> HandleAsync(DeleteAlertRuleCommand command, CancellationToken cancellationToken)
    {
        if (await db.Set<AlertRule>().FirstOrDefaultAsync(r => r.Id == command.Id, cancellationToken) is not { } rule)
        {
            return NotFound;
        }

        // through the change tracker, so open pages hear of every alert that goes
        db.RemoveRange(await db.Set<AlertOccurrence>().Where(o => o.RuleId == rule.Id).ToListAsync(cancellationToken));
        db.Remove(rule);
        return Result.Success();
    }

    public async Task<Result> HandleAsync(RunAlertRuleCommand command, CancellationToken cancellationToken)
    {
        if (await db.Set<AlertRule>().FirstOrDefaultAsync(r => r.Id == command.Id, cancellationToken) is not { } rule)
        {
            return NotFound;
        }

        if (rule.Condition == AlertCondition.Changed)
        {
            return Error.Validation("id", "A rule on changes is checked when the field changes, not on demand.");
        }

        await raiser.RunAsync(rule, clock.GetUtcNow(), cancellationToken);
        return Result.Success();
    }

    public async Task<Result<IReadOnlyList<AlertOccurrenceDto>>> HandleAsync(GetAlertOccurrencesQuery query, CancellationToken cancellationToken)
    {
        var occurrences = db.Set<AlertOccurrence>().AsNoTracking().Where(o => (o.ClearedAt == null) == query.Open && (query.RuleId == null || o.RuleId == query.RuleId));
        var rows = await (query.Open ? occurrences.OrderByDescending(o => o.RaisedAt) : occurrences.OrderByDescending(o => o.ClearedAt)).Take(query.Take).ToListAsync(cancellationToken);
        var rules = await RulesAsync(rows, cancellationToken);
        return (await ReadableAsync(rows, rules, cancellationToken)).Select(o =>
        {
            var rule = rules[o.RuleId];
            return new AlertOccurrenceDto(o.Id, o.RuleId, rule.Name, rule.Severity, rule.Condition, o.EntitySet, o.EntityId, o.Label, rule.DateField, o.Value, o.Previous,
                o.RaisedAt, o.ClearedAt, o.AcknowledgedBy, o.AcknowledgedAt);
        }).ToList();
    }

    public async Task<Result<int>> HandleAsync(AcknowledgeAlertsCommand command, CancellationToken cancellationToken)
    {
        var ids = command.Ids.Distinct().ToList();
        var rows = await db.Set<AlertOccurrence>().Where(o => ids.Contains(o.Id) && o.ClearedAt == null && o.AcknowledgedAt == null).ToListAsync(cancellationToken);
        var rules = await RulesAsync(rows, cancellationToken);
        var now = clock.GetUtcNow();
        var acknowledged = await ReadableAsync(rows, rules, cancellationToken);
        foreach (var occurrence in acknowledged)
        {
            (occurrence.AcknowledgedBy, occurrence.AcknowledgedAt) = (Me, now);
            if (rules[occurrence.RuleId].Condition == AlertCondition.Changed)
            {
                // a change is an event: seen, it is over and the row alerts again at its next change
                occurrence.Clear(rules[occurrence.RuleId], now);
            }
        }

        return acknowledged.Count;
    }

    private async Task<Dictionary<Guid, AlertRule>> RulesAsync(IEnumerable<AlertOccurrence> occurrences, CancellationToken cancellationToken)
    {
        var ids = occurrences.Select(o => o.RuleId).Distinct().ToList();
        return await db.Set<AlertRule>().AsNoTracking().Where(r => ids.Contains(r.Id)).ToDictionaryAsync(r => r.Id, cancellationToken);
    }

    /// <summary>The alerts of rows the current user reads, of rules whose every field he reads: the list tells nobody about rows he may not see.</summary>
    // ponytail: filtered after the page is read, so a user who reads few of the rows sees fewer than Take; page by set if that matters
    private async Task<List<AlertOccurrence>> ReadableAsync(List<AlertOccurrence> rows, Dictionary<Guid, AlertRule> rules, CancellationToken cancellationToken)
    {
        var readable = new HashSet<Guid>();
        foreach (var group in rows.Where(o => rules.ContainsKey(o.RuleId)).GroupBy(o => o.RuleId))
        {
            var rule = rules[group.Key];
            if (entities.Find(rule.EntitySet) is { } set)
            {
                var visible = await AlertRows.VisibleAsync(services, set, AlertRows.Fields(set, rule), [.. group.Select(o => o.EntityId)], cancellationToken);
                readable.UnionWith(group.Where(o => visible.Contains(o.EntityId)).Select(o => o.Id));
            }
        }

        return [.. rows.Where(o => readable.Contains(o.Id))];
    }

    // whoever saves the rule owns it; a changed rule is checked at the next run of the job
    private void Apply(AlertRule rule, AlertRuleRequest request, ODataEntityRegistration set)
    {
        rule.Name = request.Name.Trim();
        rule.Description = request.Description;
        rule.EntitySet = set.EntitySet;
        rule.Filter = string.IsNullOrWhiteSpace(request.Filter) || QueryJson.Deserialize(request.Filter) is { IsEmpty: true }
            ? null
            : EntityQueryRules.Normalize(services, set, request.Filter);
        rule.Condition = request.Condition;
        var none = request.Condition == AlertCondition.None;
        rule.DateField = none ? null : AlertRows.Property(set.EntityType, request.DateField)?.Name;
        rule.EmptyField = request.Condition == AlertCondition.Overdue ? AlertRows.Property(set.EntityType, request.EmptyField)?.Name : null;
        rule.Period = none ? null : request.Period;
        rule.Amount = request.Condition == AlertCondition.Changed ? request.Amount : null;
        rule.Severity = request.Severity;
        rule.IntervalMinutes = request.IntervalMinutes;
        rule.RecipientUserIds = [.. (request.RecipientUserIds ?? []).Distinct()];
        rule.RecipientRoles = [.. (request.RecipientRoles ?? []).Select(r => r.Trim()).Distinct(StringComparer.OrdinalIgnoreCase)];
        rule.RecipientGroupIds = [.. (request.RecipientGroupIds ?? []).Distinct()];
        rule.LabelField = AlertRows.Property(set.EntityType, request.LabelField)?.Name;
        rule.NotificationType = string.IsNullOrWhiteSpace(request.NotificationType) ? null : request.NotificationType.Trim();
        rule.Link = string.IsNullOrWhiteSpace(request.Link) ? null : request.Link.Trim();
        rule.Signal = string.IsNullOrWhiteSpace(request.Signal) ? null : request.Signal.Trim();
        rule.IsActive = request.IsActive;
        rule.OwnerId = Me;
        rule.NextRunAt = clock.GetUtcNow();
        rule.LastError = null;
    }
}
