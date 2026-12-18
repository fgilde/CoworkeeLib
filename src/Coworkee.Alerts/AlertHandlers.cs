using Coworkee.Application;
using Coworkee.Application.Authorization;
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
    CoworkeeDbContext db, ICurrentUser currentUser, IPermissionChecker permissions, IDistributedLock locks, AlertEntities entities, AlertRaiser raiser, IOptions<AlertOptions> options,
    IServiceProvider services, TimeProvider clock)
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

    // a rule is read with the permissions of a person: a service client or the system cannot own one
    private static readonly Error NoOwner = Error.Forbidden("alerts.no_owner", "Alert rules are saved by signed-in users: a rule reads its rows with the permissions of the person who saves it.");

    /// <summary>
    /// Managers see every rule with what its checks found; the others only rules whose set and fields they read, without the owner's counts and errors.
    /// Everyone's open counts are the alerts of rows he reads.
    /// </summary>
    // ponytail: every open alert of the tenant is read to count the viewer's; a count query per set if tenants keep tens of thousands open
    public async Task<Result<IReadOnlyList<AlertRuleDto>>> HandleAsync(GetAlertRulesQuery query, CancellationToken cancellationToken)
    {
        var manager = await permissions.IsGrantedAsync(AlertPermissions.Manage, cancellationToken);
        var rules = await db.Set<AlertRule>().AsNoTracking().Include(r => r.State).OrderBy(r => r.Name).ToListAsync(cancellationToken);
        var open = (await ReadableAsync(await db.Set<AlertOccurrence>().AsNoTracking().Where(o => o.ClearedAt == null).ToListAsync(cancellationToken), cancellationToken))
            .GroupBy(o => o.RuleId).ToDictionary(g => g.Key, g => g.Count());
        var list = new List<AlertRuleDto>();
        foreach (var rule in rules)
        {
            if (manager || await ReadsAsync(rule, cancellationToken))
            {
                var state = rule.State ?? new AlertRuleState { Id = rule.Id, TenantId = rule.TenantId };
                list.Add(new AlertRuleDto(rule.Id, rule.ToRequest(), rule.OwnerId, rule.CreatedAt, state.LastRunAt, state.NextRunAt, manager ? state.LastMatched : null,
                    manager && state.Truncated, manager ? state.LastError : null, open.GetValueOrDefault(rule.Id)));
            }
        }

        return list;
    }

    // the set and every field of the rule: who reads them may know the rule
    private async Task<bool> ReadsAsync(AlertRule rule, CancellationToken cancellationToken) =>
        entities.Find(rule.EntitySet) is { } set && await ODataEntityAccess.IsGrantedAsync(services, set.EntityType, cancellationToken)
        && await EntityQueryRules.UnreadableAsync(services, set, AlertRows.Fields(set, rule), cancellationToken) is null;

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

    // the validator found the set; it may have gone since (ODataRuntime.ApplyAsync)
    private static Error NoSet(string entitySet) => Error.Validation("entitySet", AlertRaiser.NoSet(entitySet));

    public async Task<Result<IReadOnlyList<DataFilterFieldDto>>> HandleAsync(GetAlertFieldsQuery query, CancellationToken cancellationToken)
    {
        if (entities.Find(query.EntitySet) is not { } set)
        {
            return NoSet(query.EntitySet);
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
        if (currentUser.UserId is not { } me)
        {
            return NoOwner;
        }

        if (entities.Find(query.Rule.EntitySet) is not { } set)
        {
            return NoSet(query.Rule.EntitySet);
        }

        var rule = new AlertRule { Name = query.Rule.Name, EntitySet = set.EntitySet, TenantId = currentUser.TenantId ?? Guid.Empty, OwnerId = me };
        Apply(rule, query.Rule, set, me);
        // the current user's rights, not an owner's: the editor never shows what its user may not read
        var (count, rows, problem) = await AlertRows.PreviewAsync(services, set, rule, clock.GetUtcNow(), options.Value.PreviewRows, cancellationToken);
        return new AlertPreviewDto(count, [.. rows.Select(r => new AlertPreviewRowDto(r.Id, r.Label, r.Value))], problem);
    }

    public Task<Result<Guid>> HandleAsync(CreateAlertRuleCommand command, CancellationToken cancellationToken)
    {
        if (currentUser.UserId is not { } me || currentUser.TenantId is not { } tenant)
        {
            return Task.FromResult<Result<Guid>>(NoOwner);
        }

        if (entities.Find(command.Rule.EntitySet) is not { } set)
        {
            return Task.FromResult<Result<Guid>>(NoSet(command.Rule.EntitySet));
        }

        var rule = new AlertRule { Name = command.Rule.Name, EntitySet = set.EntitySet, TenantId = tenant, OwnerId = me };
        rule.State = new AlertRuleState { Id = rule.Id, TenantId = tenant };
        Apply(rule, command.Rule, set, me);
        db.Add(rule);
        return Task.FromResult<Result<Guid>>(rule.Id);
    }

    public async Task<Result> HandleAsync(UpdateAlertRuleCommand command, CancellationToken cancellationToken)
    {
        if (currentUser.UserId is not { } me)
        {
            return NoOwner;
        }

        if (await db.Set<AlertRule>().Include(r => r.State).FirstOrDefaultAsync(r => r.Id == command.Id, cancellationToken) is not { } rule)
        {
            return NotFound;
        }

        if (entities.Find(command.Rule.EntitySet) is not { } set)
        {
            return NoSet(command.Rule.EntitySet);
        }

        Apply(rule, command.Rule, set, me);
        // the state always changes, so a check that read the rule before this save does not overwrite the new schedule (its save fails)
        db.Entry(rule.State).Property(s => s.NextRunAt).IsModified = true;
        return Result.Success();
    }

    public async Task<Result> HandleAsync(DeleteAlertRuleCommand command, CancellationToken cancellationToken)
    {
        if (await db.Set<AlertRule>().FirstOrDefaultAsync(r => r.Id == command.Id, cancellationToken) is not { } rule)
        {
            return NotFound;
        }

        // its state, open alerts and history go with it in the database (cascade); the rule's realtime event reloads every open alerts page
        db.Remove(rule);
        return Result.Success();
    }

    public async Task<Result> HandleAsync(RunAlertRuleCommand command, CancellationToken cancellationToken)
    {
        // the lock of the job's check of this rule: never two checks of a rule at once (the state's concurrency token catches a check that starts after this one)
        await using var held = await locks.AcquireAsync(AlertJob.RuleLock(command.Id), TimeSpan.FromSeconds(5), cancellationToken);
        if (held is null)
        {
            return Error.Conflict("alerts.running", "The rule is being checked right now; try again in a moment.");
        }

        if (await db.Set<AlertRule>().Include(r => r.State).FirstOrDefaultAsync(r => r.Id == command.Id, cancellationToken) is not { } rule)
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
        var occurrences = db.Set<AlertOccurrence>().AsNoTracking();
        if (query.RuleId is { } ruleId)
        {
            occurrences = occurrences.Where(o => o.RuleId == ruleId);
        }

        // two plain conditions, so the index (TenantId, ClearedAt, RaisedAt) serves both lists
        var rows = await (query.Open
            ? occurrences.Where(o => o.ClearedAt == null).OrderByDescending(o => o.RaisedAt)
            : occurrences.Where(o => o.ClearedAt != null).OrderByDescending(o => o.ClearedAt)).Take(query.Take).ToListAsync(cancellationToken);
        var rules = await RulesAsync(rows, cancellationToken);
        return (await ReadableAsync(rows, cancellationToken)).Where(o => rules.ContainsKey(o.RuleId)).Select(o =>
        {
            var rule = rules[o.RuleId];
            return new AlertOccurrenceDto(o.Id, o.RuleId, rule.Name, rule.Severity, rule.Condition, o.EntitySet, o.EntityId, o.Label, rule.DateField, o.Value, o.Previous,
                o.RaisedAt, o.ClearedAt, o.AcknowledgedBy, o.AcknowledgedAt);
        }).ToList();
    }

    public async Task<Result<int>> HandleAsync(AcknowledgeAlertsCommand command, CancellationToken cancellationToken)
    {
        if (currentUser.UserId is not { } me)
        {
            return Error.Forbidden("alerts.no_user", "Alerts are acknowledged by signed-in users.");
        }

        var ids = command.Ids.Distinct().ToList();
        var rows = await db.Set<AlertOccurrence>().Where(o => ids.Contains(o.Id) && o.ClearedAt == null && o.AcknowledgedAt == null).ToListAsync(cancellationToken);
        var rules = await RulesAsync(rows, cancellationToken);
        var now = clock.GetUtcNow();
        var acknowledged = await ReadableAsync(rows, cancellationToken);
        foreach (var occurrence in acknowledged)
        {
            (occurrence.AcknowledgedBy, occurrence.AcknowledgedAt) = (me, now);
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

    /// <summary>
    /// The alerts of rows the current user reads, of which he reads every field they were raised with (their own set and fields, not the rule's as it is
    /// now): the lists tell nobody about rows he may not see.
    /// </summary>
    // ponytail: filtered after the page is read, so a user who reads few of the rows sees fewer than Take; page by set if that matters
    private async Task<List<AlertOccurrence>> ReadableAsync(List<AlertOccurrence> rows, CancellationToken cancellationToken)
    {
        var readable = new HashSet<Guid>();
        foreach (var group in rows.GroupBy(o => (o.EntitySet, Fields: string.Join("|", o.Fields.Order(StringComparer.OrdinalIgnoreCase)))))
        {
            if (entities.Find(group.Key.EntitySet) is { } set)
            {
                var visible = await AlertRows.VisibleAsync(services, set, group.First().Fields, [.. group.Select(o => o.EntityId)], cancellationToken);
                readable.UnionWith(group.Where(o => visible.Contains(o.EntityId)).Select(o => o.Id));
            }
        }

        return [.. rows.Where(o => readable.Contains(o.Id))];
    }

    // whoever saves the rule owns it; a changed rule is checked at the next run of the job
    private void Apply(AlertRule rule, AlertRuleRequest request, ODataEntityRegistration set, Guid owner)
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
        rule.OwnerId = owner;
        if (rule.State is { } state)
        {
            (state.NextRunAt, state.LastError, state.Failures) = (clock.GetUtcNow(), null, 0);
        }
    }
}
