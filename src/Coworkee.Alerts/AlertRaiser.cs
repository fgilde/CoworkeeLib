using Coworkee.Application.Authorization;
using Coworkee.Application.Events;
using Coworkee.Contracts.Alerts;
using Coworkee.Core.Security;
using Coworkee.Identity.Domain;
using Coworkee.Infrastructure.Persistence;
using Coworkee.Notifications;
using Coworkee.OData;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Coworkee.Alerts;

/// <summary>
/// Runs a rule and writes what it found into the unit of work of the current scope (the caller saves): new alerts, cleared ones, notifications and the
/// rule's state. The rows are read as the rule's owner; each recipient is asked as himself which of the new rows he reads (and whether he reads every field
/// of the rule), and is told of those only.
/// </summary>
internal sealed class AlertRaiser(
    CoworkeeDbContext db, AlertEntities entities, INotifier notifier, IEventTargetResolver targets, IServiceScopeFactory scopes, IOptions<AlertOptions> options)
{
    public const string NotificationType = "alert";

    public const string Page = "/admin/alerts";

    /// <summary>Checks the rule now (Overdue, Stale and plain rules) and schedules its next check; <see cref="AlertRule.State"/> must be loaded.</summary>
    public async Task RunAsync(AlertRule rule, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var state = rule.State ??= new AlertRuleState { Id = rule.Id, TenantId = rule.TenantId };
        if (await ProblemAsync(rule, cancellationToken) is { } stop)
        {
            // nothing is cleared: a rule that cannot read its rows says nothing about them
            state.Failed(stop, rule.IntervalMinutes, now);
            return;
        }

        // asked again: the set may have gone since the check above (ODataRuntime.ApplyAsync)
        if (entities.Find(rule.EntitySet) is not { } set)
        {
            state.Failed(NoSet(rule.EntitySet), rule.IntervalMinutes, now);
            return;
        }

        var open = await db.Set<AlertOccurrence>().Where(o => o.RuleId == rule.Id && o.ClearedAt == null).ToListAsync(cancellationToken);
        var limits = options.Value;
        var check = await AsOwnerAsync(rule, services => AlertRows.CheckAsync(services, set, rule, [.. open.Select(o => o.EntityId)], now, limits.MaxMatchesPerRule, null, cancellationToken));
        if (check.Problem is { } problem)
        {
            state.Failed(problem, rule.IntervalMinutes, now);
            return;
        }

        (state.LastRunAt, state.NextRunAt, state.LastError, state.Failures) = (now, now.AddMinutes(Math.Max(1, rule.IntervalMinutes)), null, 0);
        (state.LastMatched, state.Truncated) = (check.Matches.Count, check.Truncated);
        var cleared = check.Cleared.ToHashSet();
        foreach (var occurrence in open.Where(o => cleared.Contains(o.EntityId)))
        {
            occurrence.Clear(rule, now);
        }

        var known = open.Select(o => o.EntityId).ToHashSet();
        await RaiseAsync(rule, set, [.. check.Matches.Where(m => !known.Contains(m.Id)).Take(limits.MaxRaisesPerRun)], now, cancellationToken);
    }

    /// <summary>A Changed rule's field changed on one row: an alert when the row passes the rule's filter and has no open alert of the rule yet.</summary>
    public async Task SignalAsync(AlertRule rule, Guid id, object? before, object? after, DateTimeOffset now, CancellationToken cancellationToken)
    {
        rule.State ??= new AlertRuleState { Id = rule.Id, TenantId = rule.TenantId };
        if (entities.Find(rule.EntitySet) is not { } set)
        {
            return;
        }

        var type = AlertRows.Property(set.EntityType, rule.DateField)?.PropertyType;
        if (!AlertRows.Exceeds(rule, before, after, type))
        {
            return;
        }

        if (await db.Set<AlertOccurrence>().FirstOrDefaultAsync(o => o.RuleId == rule.Id && o.EntityId == id && o.ClearedAt == null, cancellationToken) is { } open)
        {
            open.Changed(AlertRows.Text(after, type), now);
            return;
        }

        if (await ProblemAsync(rule, cancellationToken) is { } stop)
        {
            rule.State.Failed(stop, rule.IntervalMinutes, now);
            return;
        }

        var check = await AsOwnerAsync(rule, services => AlertRows.CheckAsync(services, set, rule, [], now, 1, id, cancellationToken));
        if (check.Problem is { } problem)
        {
            rule.State.Failed(problem, rule.IntervalMinutes, now);
        }
        else if (check.Matches is [var match])
        {
            await RaiseAsync(rule, set, [match with { Value = AlertRows.Text(after, type), Previous = AlertRows.Text(before, type) }], now, cancellationToken);
        }
    }

    // a rule whose set is gone or whose owner left reads nothing: rows read as someone who may no longer act could tell anybody anything
    private async Task<string?> ProblemAsync(AlertRule rule, CancellationToken cancellationToken)
    {
        if (entities.Find(rule.EntitySet) is null)
        {
            return NoSet(rule.EntitySet);
        }

        var active = await db.Set<User>().IgnoreQueryFilters().AnyAsync(u => u.Id == rule.OwnerId && u.TenantId == rule.TenantId && u.IsActive, cancellationToken);
        return active ? null : "The owner of the rule is no longer an active user; saving the rule makes you its owner.";
    }

    internal static string NoSet(string entitySet) => $"Rules cannot watch '{entitySet}'.";

    private async Task RaiseAsync(AlertRule rule, ODataEntityRegistration set, IReadOnlyList<AlertMatch> matches, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (matches.Count == 0)
        {
            return;
        }

        var fields = AlertRows.Fields(set, rule);
        var occurrences = matches.Select(m => AlertOccurrence.Raise(rule, m, fields, now)).ToList();
        db.AddRange(occurrences);
        var recipients = await RecipientsAsync(rule, set, fields, [.. matches.Select(m => m.Id)], cancellationToken);
        var limit = options.Value.NotificationsPerRecipient;
        var type = rule.NotificationType ?? NotificationType;

        // a recipient with many new rows gets one summary, the others one notification per row; the alerts page is a link only for those who may open it
        foreach (var recipient in recipients.Where(r => r.Rows.Count > limit))
        {
            await notifier.SendAsync(new NotificationRequest(EventTarget.Users(recipient.UserId), "Alert: {0}", "{1} rows alert.")
            {
                Type = type, Arguments = [rule.Name, recipient.Rows.Count.ToString(System.Globalization.CultureInfo.InvariantCulture)],
                Link = recipient.OpensPage ? Page : null,
            }, cancellationToken);
        }

        foreach (var occurrence in occurrences)
        {
            var (body, arguments) = Body(rule, occurrence);
            foreach (var group in recipients.Where(r => r.Rows.Count <= limit && r.Rows.Contains(occurrence.EntityId)).GroupBy(r => LinkOf(rule, occurrence.EntityId, r.OpensPage)))
            {
                await notifier.SendAsync(new NotificationRequest(EventTarget.Users(group.Select(r => r.UserId)), "Alert: {0}", body)
                {
                    Type = type, Arguments = [rule.Name, .. arguments], Link = group.Key,
                }, cancellationToken);
            }
        }
    }

    // title and body share the arguments: {0} is the rule's name, {1} the row's label
    private static (string Body, string[] Arguments) Body(AlertRule rule, AlertOccurrence occurrence)
    {
        var label = occurrence.Label ?? occurrence.EntityId.ToString();
        return rule.Condition switch
        {
            AlertCondition.Overdue => ("{1}: {2} was due on {3}.", [label, rule.DateField ?? string.Empty, occurrence.Value ?? string.Empty]),
            AlertCondition.Stale => ("{1}: {2} has not changed since {3}.", [label, rule.DateField ?? string.Empty, occurrence.Value ?? string.Empty]),
            AlertCondition.Changed => ("{1}: {2} changed from {3} to {4}.", [label, rule.DateField ?? string.Empty, occurrence.Previous ?? "-", occurrence.Value ?? "-"]),
            _ => ("{1} matches the rule.", [label]),
        };
    }

    // the rule's link to the row; else the alerts page for those who may open it, no link for the others
    private static string? LinkOf(AlertRule rule, Guid id, bool opensPage) =>
        rule.Link is { Length: > 0 } link ? link.Replace("{id}", id.ToString(), StringComparison.OrdinalIgnoreCase) : opensPage ? Page : null;

    /// <summary>The rule's recipients (active users of the tenant) with the new rows each of them reads, asked as himself, and whether he may open the alerts page.</summary>
    // ponytail: a recipient whose rows the set does not narrow costs no query (AlertRows.VisibleAsync); the others one per 500 rows
    private async Task<List<Recipient>> RecipientsAsync(
        AlertRule rule, ODataEntityRegistration set, IReadOnlyList<string> fields, IReadOnlyList<Guid> ids, CancellationToken cancellationToken)
    {
        var users = new HashSet<Guid>();
        if (rule.RecipientUserIds.Count > 0)
        {
            users.UnionWith(await targets.UsersAsync(EventTarget.All, rule.RecipientUserIds, cancellationToken));
        }

        var named = rule.RecipientRoles.Select(EventTarget.Role).Concat(rule.RecipientGroupIds.Select(EventTarget.Group)).ToList();
        if (named.Count > 0)
        {
            users.UnionWith(await targets.UsersAsync(named.Aggregate((a, b) => a | b), null, cancellationToken));
        }

        var recipients = new List<Recipient>();
        foreach (var user in users)
        {
            using var actor = CurrentUserScope.Begin(new ImpersonatedUser(user, rule.TenantId));
            await using var scope = scopes.CreateAsyncScope();
            if (await AlertRows.VisibleAsync(scope.ServiceProvider, set, fields, ids, cancellationToken) is { Count: > 0 } visible)
            {
                var opensPage = await scope.ServiceProvider.GetRequiredService<IPermissionChecker>().IsGrantedAsync(AlertPermissions.View, cancellationToken);
                recipients.Add(new Recipient(user, visible, opensPage));
            }
        }

        return recipients;
    }

    private async Task<T> AsOwnerAsync<T>(AlertRule rule, Func<IServiceProvider, Task<T>> read)
    {
        using var owner = CurrentUserScope.Begin(new ImpersonatedUser(rule.OwnerId, rule.TenantId));
        await using var scope = scopes.CreateAsyncScope();
        return await read(scope.ServiceProvider);
    }

    private sealed record Recipient(Guid UserId, IReadOnlySet<Guid> Rows, bool OpensPage);
}
