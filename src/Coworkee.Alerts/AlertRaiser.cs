using Coworkee.Application.Events;
using Coworkee.Contracts.Alerts;
using Coworkee.Core.Security;
using Coworkee.Infrastructure.Persistence;
using Coworkee.Notifications;
using Coworkee.OData;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Coworkee.Alerts;

/// <summary>
/// Runs a rule and writes what it found into the unit of work of the current scope (the caller saves): new alerts, cleared ones, notifications and the
/// rule's run. The rows are read as the rule's owner; each recipient is asked as himself which of the new rows he reads (and whether he reads every field
/// of the rule), and is told of those only.
/// </summary>
internal sealed class AlertRaiser(
    CoworkeeDbContext db, AlertEntities entities, INotifier notifier, IEventTargetResolver targets, IServiceScopeFactory scopes, IOptions<AlertOptions> options)
{
    public const string NotificationType = "alert";

    public const string Page = "/admin/alerts";

    /// <summary>Checks the rule now (Overdue, Stale and plain rules) and schedules its next check.</summary>
    public async Task RunAsync(AlertRule rule, DateTimeOffset now, CancellationToken cancellationToken)
    {
        rule.LastRunAt = now;
        rule.NextRunAt = now.AddMinutes(Math.Max(1, rule.IntervalMinutes));
        if (entities.Find(rule.EntitySet) is not { } set)
        {
            rule.LastError = $"Rules cannot watch '{rule.EntitySet}'.";
            return;
        }

        var open = await db.Set<AlertOccurrence>().Where(o => o.RuleId == rule.Id && o.ClearedAt == null).ToListAsync(cancellationToken);
        var limits = options.Value;
        var check = await AsOwnerAsync(rule, services => AlertRows.CheckAsync(services, set, rule, [.. open.Select(o => o.EntityId)], now, limits.MaxMatchesPerRule, null, cancellationToken));
        if (check.Problem is { } problem)
        {
            // nothing is cleared: a rule that cannot read its rows says nothing about them
            rule.LastError = problem;
            return;
        }

        (rule.LastError, rule.LastMatched, rule.Truncated) = (null, check.Matches.Count, check.Truncated);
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
        if (entities.Find(rule.EntitySet) is not { } set || !AlertRows.Exceeds(rule, before, after))
        {
            return;
        }

        if (await db.Set<AlertOccurrence>().FirstOrDefaultAsync(o => o.RuleId == rule.Id && o.EntityId == id && o.ClearedAt == null, cancellationToken) is { } open)
        {
            // still open (not acknowledged yet): the alert shows the latest change, nobody is told again
            open.Value = AlertRows.Text(after);
            return;
        }

        var check = await AsOwnerAsync(rule, services => AlertRows.CheckAsync(services, set, rule, [], now, 1, id, cancellationToken));
        if (check.Matches is [var match])
        {
            await RaiseAsync(rule, set, [match with { Value = AlertRows.Text(after), Previous = AlertRows.Text(before) }], now, cancellationToken);
        }
    }

    private async Task RaiseAsync(AlertRule rule, ODataEntityRegistration set, IReadOnlyList<AlertMatch> matches, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (matches.Count == 0)
        {
            return;
        }

        var occurrences = matches.Select(m => AlertOccurrence.Raise(rule, m, now)).ToList();
        db.AddRange(occurrences);
        var seeing = await RecipientsAsync(rule, set, [.. matches.Select(m => m.Id)], cancellationToken);
        var limit = options.Value.NotificationsPerRecipient;
        var type = rule.NotificationType ?? NotificationType;

        // a recipient with many new rows gets one summary, the others one notification per row (sent to everyone who reads it at once)
        var summarized = seeing.Where(s => s.Value.Count > limit).Select(s => s.Key).ToList();
        foreach (var user in summarized)
        {
            await notifier.SendAsync(new NotificationRequest(EventTarget.Users(user), "Alert: {0}", "{1} rows alert.")
            {
                Type = type, Arguments = [rule.Name, seeing[user].Count.ToString(System.Globalization.CultureInfo.InvariantCulture)], Link = Page,
            }, cancellationToken);
        }

        foreach (var occurrence in occurrences)
        {
            var users = seeing.Where(s => s.Value.Count <= limit && s.Value.Contains(occurrence.EntityId)).Select(s => s.Key).ToList();
            if (users.Count > 0)
            {
                var (body, arguments) = Body(rule, occurrence);
                await notifier.SendAsync(new NotificationRequest(EventTarget.Users(users), "Alert: {0}", body)
                {
                    Type = type, Arguments = [rule.Name, .. arguments], Link = LinkOf(rule, occurrence.EntityId),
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

    private static string LinkOf(AlertRule rule, Guid id) => rule.Link is { Length: > 0 } link ? link.Replace("{id}", id.ToString(), StringComparison.OrdinalIgnoreCase) : Page;

    /// <summary>The rule's recipients (active users of the tenant) with the new rows each of them reads, asked as himself.</summary>
    // ponytail: one visibility query per recipient and 500 rows; group recipients by role if rules reach hundreds of people
    private async Task<Dictionary<Guid, IReadOnlySet<Guid>>> RecipientsAsync(AlertRule rule, ODataEntityRegistration set, IReadOnlyList<Guid> ids, CancellationToken cancellationToken)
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

        var fields = AlertRows.Fields(set, rule);
        var seeing = new Dictionary<Guid, IReadOnlySet<Guid>>();
        foreach (var user in users)
        {
            using var actor = CurrentUserScope.Begin(new ImpersonatedUser(user, rule.TenantId));
            await using var scope = scopes.CreateAsyncScope();
            if (await AlertRows.VisibleAsync(scope.ServiceProvider, set, fields, ids, cancellationToken) is { Count: > 0 } visible)
            {
                seeing[user] = visible;
            }
        }

        return seeing;
    }

    private async Task<T> AsOwnerAsync<T>(AlertRule rule, Func<IServiceProvider, Task<T>> read)
    {
        using var owner = CurrentUserScope.Begin(new ImpersonatedUser(rule.OwnerId, rule.TenantId));
        await using var scope = scopes.CreateAsyncScope();
        return await read(scope.ServiceProvider);
    }
}
