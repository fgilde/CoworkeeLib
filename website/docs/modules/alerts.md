# Rule alerts

`Coworkee.Alerts` watches the data for you. A rule picks an entity set and a condition, for example *shipments whose arrival is overdue by a day while no actual arrival is set*, and names who hears of it. Every row that meets the rule raises an alert once: the recipients get a notification in the app and by mail (as their notification settings say), the alert stays open until the row no longer meets the rule, and it can be acknowledged on the way.

![Open alerts with acknowledgement](../assets/screenshots/alerts-open-light.webp)

With the CLI: `coworkee new Shop --alerts true` or `coworkee add alerts` (off by default; it needs the notifications, which are on by default). By hand:

```csharp
[DependsOn(typeof(CoworkeeNotificationsModule), typeof(CoworkeeAlertsModule))]
public sealed class MyAppDatabaseModule : CoworkeeModule
{
    public override void ConfigureServices(ModuleServiceContext context)
    {
        context.Services.AddCoworkeeAlerts(alerts => alerts
            .AddAllEntities()            // every entity set of the app with a Guid id, those of external DbContexts included
            .Exclude<AuditNote>());      // ...but not these
    }
}
```

Instead of `AddAllEntities()` you may name the sets one by one with `Entity<Shipment>()`. The library's own sets (users, files, audit entries) stay out. The module depends on the identity, background jobs, notifications and OData modules and the outbox processor, all part of every generated app. It adds the tables `cw.AlertRules`, `cw.AlertRuleStates` and `cw.AlertOccurrences`: create a migration after adding it (`coworkee migrations add AddAlerts`).

## Rules

A rule has a name, a severity (info, warning, critical), the entity set it watches, a filter and a condition:

| Condition | A row alerts when | Example |
|---|---|---|
| Every matching row | it passes the filter | orders with status *On hold* |
| Overdue | a date lies more than a period in the past, optionally while another field is still empty | `Eta` overdue by 1 day while `Ata` is empty; a milestone's `ExpectedDate` overdue while `ActualDate` is empty |
| No update (`Stale`) | a date is older than a period | `LastEventDateTime` older than 5 days |
| Changed | a field changed by more than a period (dates) or an amount (numbers); without either, every change | `Eta` moves by more than 2 days |

The filter is the query builder of the [data filters](../features/data-filters.md): the same fields, operators, value inputs and row pickers, stored as JSON and translated into SQL the same way (webhook filters use it too). Fields the condition reads are own properties of the set; the filter may also reach related rows (`Customer.Country`).

![The rule editor with its live preview](../assets/screenshots/alerts-editor-dark.webp)

The editor shows, a moment after every change, how many rows the rule finds now and the first ten of them, read with your permissions. Changed rules preview the rows that pass the filter; they alert when the field changes.

![The condition Changed: Rate watched, changes by more than 25, the live preview counts the rows that pass the filter (Mint)](../assets/screenshots/alerts-editor-changed-light.webp){ .shot loading=lazy }

## How a rule runs

- **Overdue, No update, Every matching row** are checked by the job `coworkee-alerts` every minute: each rule whose next check is due (every 15 minutes unless the rule says otherwise) runs once, tenant by tenant (active tenants only), under the distributed lock, so several instances of the API check every rule once. Each rule runs in a unit of work of its own under a lock of its own: a rule that fails (a query that times out, a set that is gone) records why (*Failed* on the rules tab, with the reason as tooltip) and waits twice its interval, then four times and so on up to a day, while the other rules go on. *Check now* on the rules tab runs a rule at once; while the job checks it, it answers *409* and you try again a moment later. A check never overwrites a rule saved while it ran: its save fails and the rule runs again at the next minute with what was saved. Checks write only the rule's state (a table of its own), never the rule and its audit stamps.
- **Changed** rules are checked when the field changes. Rows the app saves itself feed them automatically: a save that changes a watched field writes a signal to the outbox in the same transaction; after the commit the outbox queues a background job that checks the rules, outside the outbox batch, and the job server retries it when a rule could not be checked. Rows another system writes (an ERP, a carrier's tracking system) never pass the app's `SaveChanges`; the app reports their changes with `IAlertSignals`, for example from the messages of that system:

```csharp
internal sealed class CarrierShipmentChangedHandler(IAlertSignals alerts) : IIntegrationEventHandler<ShipmentChanged>
{
    public async Task HandleAsync(ShipmentChanged message, CancellationToken cancellationToken)
    {
        if (message.Property == "Eta")
        {
            // the entity set or the type name; dates, numbers or ISO text; without a tenant every tenant's rules on the set check it
            await alerts.ChangedAsync("Shipments", message.ShipmentId, "Eta", message.OldValue, message.NewValue, cancellationToken);
        }
    }
}
```

Here `ShipmentChanged` is an integration event (`IIntegrationEvent`) that arrives through the [event bus](../fundamentals/events.md); a consumer of another broker calls `ChangedAsync` the same way, in a DI scope of its own. Values are read as the type of the property: dates, numbers, enums (by name) and text (a text property's `00123` stays text). Alerts write them invariant: dates in UTC to the minute, numbers without the trailing zeros of a column's scale (`119`, not `119.0000`), so both sides of *changed from ... to ...* read alike. `ChangedAsync` throws an `AggregateException` when a rule could not check the change; call it again (an alert already raised is not raised twice). A change is big enough when a date moved by more than the rule's period (in either direction) or a number by more than its amount; a change from or to an empty value counts only for rules without a period or amount. The row must still pass the rule's filter.

## Alerts

One alert per rule and row is open at a time (a unique index, so two instances that find the same change write one). The row alerts again only after its alert ended:

- An **Overdue**, **No update** or **Every matching row** alert ends at the first check that no longer finds the row (the actual arrival was set, a tracking update arrived, the status changed). Acknowledging marks it as seen, it stays open until then.
- A **Changed** alert is an event: it ends when it is acknowledged, or by itself when the row did not change again for `ChangedClearAfter` (a day), and the row alerts again at its next big enough change. While it is open, further changes update it without telling anybody again.

The page *Monitoring > Alerts* (permission `Alerts.View`) lists the open alerts with why they alert (*Eta was due on 2026-12-01 10:00 UTC*), since when and who acknowledged them; select several to acknowledge them at once. The tab *Rules* shows each rule with its condition, its recipients, its open alerts and its last check (rows found, a warning when the cap cut the list, the error when it failed); with `Alerts.Manage` you add, edit, switch, check and delete rules there. The tab *History* lists the alerts that ended. Every change of a rule or an alert, on any instance and by anybody, updates the lists of every open page.

![Rules with their last check](../assets/screenshots/alerts-rules-light.webp)

![Open alerts of three rules with severity, row, why and since when (Mint)](../assets/screenshots/alerts-open-mint-light.webp){ .shot loading=lazy }

![The tab History: ended alerts with raised, ended and who acknowledged them](../assets/screenshots/alerts-history-light.webp){ .shot loading=lazy }

## Recipients and notifications

Recipients are users, roles (with the users who have them directly or through a group) and groups (with their sub-groups); only active users of the rule's tenant are reached. Saving a rule checks them: a role nobody is named exactly like (*Administrator* while the role is *admin*), an unknown or inactive user or an unknown group is refused with 400 and names the recipient, instead of a rule that tells nobody. The preview does not check them. They get the notification type `alert` (*Rule alerts* in their notification settings: in the app, by mail, off) unless the rule names another type your app registers. The notification says *Alert: {rule}* and why (*S-1001: Eta was due on 2026-12-01 10:00 UTC*) and links to the rule's link (an address inside the app, `{id}` is the row's id, e.g. `/shipments/{id}`: one slash, no spaces, tabs or line breaks). Without a link it leads to the alerts page, but only for recipients with `Alerts.View`; the others get no link, so give rules for them a link to the row's page. A recipient with more than three new alerts of one check gets one summary instead.

![Alert notifications in the bell, dark (Vampire)](../assets/screenshots/alerts-notifications-dark.webp){ .shot loading=lazy }

## Who sees what

A rule is read with the permissions of its **owner**, the person who saved it last (like a webhook endpoint): its set's permission, row filters, data filters and tenant apply, his group selection does not narrow it. Saving checks that he may read the set and every field the rule names (filter, date, empty field, label); a rule on a field protected from him is refused, the editor does not offer it.

Nobody learns about rows he may not read:

- each **recipient** is checked as himself: he hears only of the new rows he reads, and only when he may read every field of the rule (a rule on `Cost` reaches only those who see costs, a rule through `Customer.Country` only those who read customers);
- the **lists** of the alerts page show each viewer only alerts of rows he reads, of which he reads every field the alert was raised with (an alert keeps its set and fields when the rule changes later); acknowledging leaves the others alone;
- the **rules** tab shows managers (`Alerts.Manage`) every rule; viewers see only rules whose set and fields they read, with the open alerts they read and without the owner's row counts and errors;
- the **preview** runs with the editing user's permissions;
- **webhook** endpoints get `alert.raised` and `alert.cleared` only for rows their owner reads, and without label and values when he may not read every field of the rule (see below).

When the owner can no longer read the set or a field (his role changed), or is no longer an active user (deactivated, erased), the rule stops: its last check shows why, its open alerts stay untouched until someone with the rights saves it again. Erasing a user switches the rules he owns off and removes him from the recipients.

## Events: webhooks and workflows

Raising and ending an alert publish the domain events `AlertRaised` and `AlertCleared` through the outbox, after the commit:

```csharp
public sealed record AlertRaised(Guid OccurrenceId, Guid RuleId, string RuleName, AlertSeverity Severity, string EntityType, Guid EntityId,
    string? Label, string? Value, string? Previous, string? Signal, DateTimeOffset RaisedAt) : IDomainEvent;
```

`EntityType` is the entity set (for `AlertCleared` the set the alert was raised on), `Fields` the fields the alert was raised with. Both implement `IEntityRowEvent` (Coworkee.Domain). With [Webhooks](webhooks.md) they are the webhook events `alert.raised` and `alert.cleared` (listed among the domain events of the endpoint dialog); an endpoint gets them only for rows its owner reads, without label and values when he may not read every field in `Fields`; `alert.cleared` of a row that was deleted goes out without its label to owners who read the set. Your own handlers react to them like to any domain event, e.g. to start a workflow with the rule's *Signal* (a free name on the tab *Advanced*):

```csharp
internal sealed class EscalateAlerts(IMyWorkflows workflows) : IDomainEventHandler<AlertRaised>
{
    public Task HandleAsync(AlertRaised alert, CancellationToken cancellationToken) =>
        alert.Signal is { } signal ? workflows.StartAsync(signal, alert.EntityType, alert.EntityId, cancellationToken) : Task.CompletedTask;
}
```

## Options

`Coworkee:Alerts` in the configuration, or `AddCoworkeeAlerts` in code:

| Option | Default | |
|---|---|---|
| `MaxMatchesPerRule` | 5000 | rows of a rule a check looks at; more set the rule's warning *more rows match than a check looks at* |
| `MaxRaisesPerRun` | 200 | new alerts per rule and check; the rest follow at the next checks |
| `MaxRulesPerRun` | 50 | due rules per run of the job (every minute), the longest waiting first |
| `NotificationsPerRecipient` | 3 | more new alerts of one check make one summary per recipient |
| `ChangedClearAfter` | 1 day | a Changed alert whose row did not change again for this long ends by itself; `null` or zero waits for the acknowledgement |
| `PreviewRows` | 10 | rows the editor's preview shows |
| `HistoryDays` | 180 | days the history is kept by the [Retention](retention.md) module (target `alert-history`); without it the history stays |

## API

| Method | Route | Permission |
|---|---|---|
| `GET` | `/api/v1/alerts/rules` | `Alerts.View` |
| `POST`, `PUT`, `DELETE` | `/api/v1/alerts/rules`, `/api/v1/alerts/rules/{id}` | `Alerts.Manage` |
| `POST` | `/api/v1/alerts/rules/{id}/run` | `Alerts.Manage` |
| `GET` | `/api/v1/alerts/sets`, `/api/v1/alerts/fields/{set}` | `Alerts.Manage` |
| `POST` | `/api/v1/alerts/preview` | `Alerts.Manage` |
| `GET` | `/api/v1/alerts/occurrences?open=true&ruleId=&take=` | `Alerts.View` |
| `POST` | `/api/v1/alerts/occurrences/acknowledge` | `Alerts.View` |

The client registers `IAlertsApi` with the other API clients; the page key is `alerts` (see [Customizing](../ui/customizing.md)).

## Limits

- Rules watch sets with a Guid `Id`. Fields of the condition are own properties of the set (dates: `DateTimeOffset`, `DateTime` read as UTC, `DateOnly`).
- A check reads at most `MaxMatchesPerRule` rows, ordered by id; while more match, open alerts beyond the list are asked by id before they count as ended, new ones beyond it follow once the first ones ended.
- A recipient whose rows no row filter narrows (an administrator, a dispatcher who sees all) costs no query; every other recipient one query per 500 new rows of a check. Recipients are not grouped by their rights: row filters may depend on the user himself.
- The open and history lists read the newest 200 alerts and then leave out rows the viewer may not read.
- Another instance hears of a saved Changed rule within 15 seconds; until then its saves do not signal the new field. When the watched fields cannot be read (the table is missing, the database is slow), a save goes without signals rather than failing; a save waits at most 2 seconds for them.
- Rows of sets watched with `AddRealtimeWatch` carry no old value: they feed Changed rules only through `IAlertSignals`.
