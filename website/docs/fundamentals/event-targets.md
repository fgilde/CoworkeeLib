# Events and targets

An `EventTarget` says who gets a toast, a notification, a mail or a realtime event. The same targets work in the [notifier](../modules/realtime.md#notifications) and for realtime events, and they are resolved in the current tenant.

```csharp
await notifier.SendAsync(new NotificationRequest(EventTarget.Permission(OrderPermissions.View).Except(EventTarget.Current), "Order {0} shipped")
{
    Arguments = [order.Number],
    Link = $"/orders/{order.Id}",
    Delivery = Delivery.Stored | Delivery.Toast,
    Severity = NotificationSeverity.Success,
    Mail = MailDelivery.WhenOffline,
}, ct);

await notifier.ToastAsync(EventTarget.All, "Maintenance at 18:00", NotificationSeverity.Warning, ct);
```

## Targets

| Target | Who |
|---|---|
| `EventTarget.All` | every user of the tenant |
| `EventTarget.Global` | every user of every tenant: realtime and toasts only (system messages); not allowed for stored notifications |
| `EventTarget.Current` | the current session (all tabs of this sign-in) in realtime and toasts, the current user everywhere else and inside `Except` |
| `EventTarget.Users(id1, id2)` | these users |
| `EventTarget.Permission("Orders.View")` | the users who hold the permission |
| `EventTarget.Role("Dispatcher")` | the users with the role, directly or through a group |
| `EventTarget.Group(groupId)` | the members of the group and of its sub-groups |
| `EventTarget.Users(u => ...)` | the users who match a predicate (below) |
| `EventTarget.Custom<TResolver>(args)` | the users returned by an `IAudienceResolver` of the app |
| `EventTarget.Users(selection)` | the users of a `UserSelection` (filter of the Users set, added, left out) with the permissions of the current user ([below](#user-selections)) |
| `a \| b`, `a.Or(b)` | the users of both |
| `a.Except(b)` | the users of `a` without those of `b`, e.g. `.Except(EventTarget.Current)` to leave out the user who acted |

### Predicates

A predicate over `EventUser` (`Id`, `UserName`, `Email`, `FirstName`, `LastName`) runs in the database as **one query**. Four markers become subqueries over the library's roles, grants and groups:

```csharp
EventTarget.Users(u => u.InGroup(salesId) && u.HasPermission(OrderPermissions.Approve) && !u.IsInRole("Trainee"))
EventTarget.Users(u => u.Email!.EndsWith("@partner.example") && u.IsOnline())
```

| Marker | Meaning |
|---|---|
| `HasPermission(name)` | as `IPermissionChecker`: a role (direct or through a group) with the permission or one implying it, the admin role, a grant of the user or of one of their groups (a group's grant does not reach its sub-groups). Computed permissions, grants on single resources and the active role choice do not count |
| `IsInRole(name)` | has the role, directly or through one of the user's groups |
| `InGroup(id)` | member of the group or of one of its sub-groups |
| `IsOnline()` | has a realtime connection right now |

The arguments of the markers must be values (constants or variables); they cannot come from the user being tested. If the database cannot run an expression, the call fails at once and the message names that expression. Users are never loaded and checked one by one in memory.

### Audiences of the app

Some audiences the library cannot know, such as the parties of a shipment. Write an `IAudienceResolver` for them. You don't have to register it; an unregistered resolver is created with its dependencies:

```csharp
public sealed class ShipmentAudience(AppDbContext db) : IAudienceResolver
{
    public async Task<IReadOnlyCollection<Guid>> ResolveAsync(object? args, CancellationToken ct) =>
        await db.ShipmentParties.Where(p => p.ShipmentId == (Guid)args!).Select(p => p.UserId).ToListAsync(ct);
}

await notifier.SendAsync(new NotificationRequest(EventTarget.Custom<ShipmentAudience>(shipment.Id), "Shipment departed"), ct);
```

## User selections

A `UserSelection` is what someone chose in a users table: everyone the filter matches (`AllMatching`; `Filter` is an OData `$filter` of the Users set, null for all), plus `Included`, minus `Excluded` (at most 1,000 ids each, `UserSelection.MaxIds`). It is a plain serialisable record, so you can store it, send it and resolve it later. A large choice is sent as a filter, so the browser never has to handle thousands of ids.

```csharp
var selection = new UserSelection("Groups/any(g: g/Id eq 6a1f...)", Excluded: [bobId]);
await notifier.SendAsync(new NotificationRequest(EventTarget.Users(selection), "Inventory starts on Monday"), ct);

UserSelection.Of(aliceId, carlId);   // only these users, if the caller may see them
```

The server resolves it with the permissions of the **current user**, so it covers the same users the Users set would show them: `Identity.Users.View`, the tenant, the set's row filters and the group selection all apply. A filter the user may not run (a hidden property, an unknown name) is refused. Ids the browser added only count if the caller can see those users.

Used as a target, the selection reaches the active users of the tenant and follows the target rules: the user who acted is left out (the selection does not name them by id) and notification preferences apply.

Without the permission to view users, `EventTarget.Users(selection)` throws. In your own code, `IUserSelectionResolver.ResolveAsync(selection)` returns the ids or the error (`Forbidden`, `Validation`).

`POST /api/v1/identity/users/selection/count` (`Identity.Users.View`, body: the selection) answers `{ "users": 12, "active": 11 }` (`ICoworkeeApi.CountUserSelectionAsync`).

### Choosing users in Blazor

`CoworkeeUserSelection` (`Coworkee.Client.Blazor.Components.Users`) is a data table over the Users set with its facets, search and column filters:

- The switch *Everyone matching the filter* takes every match.
- The checkbox of a row leaves a user out or adds them.
- *Add a user* adds anyone by name.

It has two facets in addition to those of the Users set. **Roles** finds the members of a role, given directly or through a group that has the role (the same way permissions count roles). **Groups** is a tree and finds the members of groups and their sub-groups. Each facet only appears if the user may read roles or groups.

The count below the table comes from the server and is live: when users change, the table reloads and counts again.

```razor
<CoworkeeUserSelection @bind-Value="_recipients" CountChanged="c => _count = c" Filter="IsActive eq true" />

@code {
    private UserSelection _recipients = new();
    private UserSelectionCountDto? _count;
}
```

Both are facets of the page (`PageFacets` of the data table). A chosen role or group becomes an OData filter of the selection: `(Roles/any(r: r/RoleId eq ...) or Groups/any(m: m/GroupId in (...)))` and `Groups/any(m: m/GroupId in (...))`. The Users set has the navigation `Roles` for this, the direct roles of a user.

`Filter` narrows the table and becomes part of the selection; `PageSize` sets the rows per page. Send the value to the server as it is, e.g. in a request of your own with `EventTarget.Users(request.Recipients)`.

The component also works for other purposes than a broadcast. The defaults of these options are those of the broadcast above:

| Parameter | |
|---|---|
| `AllowAllMatching` (`true`) | `false` hides *Everyone matching the filter*: the value is only the checked users, never `AllMatching`, and nothing is counted on the server (the count shows *{0} selected*) |
| `Multiple` (`true`) | `false`: checking a user replaces the previous one, with one chip; *Everyone matching the filter* is off |
| `Required` | `Error` is *Choose a user.* while nobody is chosen |
| `Max` | `Error` is *Choose at most {0}.* above it |
| `SelectedIds` / `SelectedIdsChanged` | the checked users (`Included`) as a list, for a selection without *Everyone matching the filter* |

`Error` and `HasError` are public so that forms can use them. The component shows the error under the table once the user has changed the choice. `Filter` also applies to *Add a user*, so nobody outside it can be added.

*Add member* on the group page uses the component this way: you check several users who are not members yet (`Filter="not Groups/any(m: m/GroupId eq ...)"`), and one call adds them all.

```razor
<CoworkeeUserSelection AllowAllMatching="false" @bind-SelectedIds="_ids" Max="20" />
<MudButton Disabled="_ids.Count == 0">@L["Add ({0})", _ids.Count]</MudButton>

@code {
    private IReadOnlyList<Guid> _ids = [];
}
```

`UserPickerField` is the same selection as a form field. The field shows the chosen user, or with `Multiple` the text *{0} users* and a removable chip per user. A click opens the selection in a popup, without *Everyone matching the filter*. With a single user, choosing one closes the popup.

Parameters: `Value` / `ValueChanged` (`Guid?`, one user), `Values` / `ValuesChanged` (`IReadOnlyList<Guid>`, with `Multiple`), `Multiple`, `Required`, `Max`, `Label`, `Disabled`, `Filter`.

`Required` and `Max` validate like any MudBlazor field: a surrounding `MudForm` (a MudEx edit dialog) is invalid while the field is empty or holds too many users, and `HasError` is true. You can also use it as an editor in a MudEx edit dialog:

```razor
<UserPickerField Label="Reviewer" @bind-Value="_reviewerId" Required="true" Filter="IsActive eq true" />
<UserPickerField Label="Watchers" Multiple="true" @bind-Values="_watcherIds" />
```

```csharp
meta.Property(f => f.ReviewerId).WithLabel(L["Reviewer"]).RenderWith<UserPickerField, Guid?>(p => p.Value, p => p.Required = true);
```

## Sending notifications from the administration

The page *Send notification* sends a notification to a user selection. You find it under Administration → Communication (`/cw/admin/notifications/send`, page key `send-notification`, permission `Notifications.Send`). The form has these fields:

- title and text
- optional arguments, one per line: title and text are then English texts with `{0}` placeholders, and all readers see them in their own language
- link: a path of the app or an http(s) address
- severity
- inbox and/or toast
- mail: as each recipient chose, never, always, or when offline
- type: the generic one or a registered type

Choosing the recipients also needs `Identity.Users.View`; the system admin role has both permissions. The page sends through `INotifier.SendAsync`, so the rules above apply: the sender is left out, notification preferences are respected, and a toast reaches everyone who is online at once.

You can do the same from code or another client with `POST /api/v1/notifications/send` and a `SendNotificationRequest` (`ICoworkeeApi.SendNotificationAsync`):

```json
{ "recipients": { "filter": "contains(Email,'@acme.test')", "allMatching": true, "excluded": ["..."] },
  "title": "Maintenance at {0}", "body": "Please save your work.", "arguments": ["18:00"],
  "link": "/status", "severity": "Warning", "stored": true, "toast": true, "mail": "WhenOffline", "type": null }
```

## How targets resolve

`IEventTargetResolver` (implemented by Coworkee.Identity) resolves targets in the current tenant. A target can only narrow that down, never go beyond it:

- **Realtime and toasts** (`TopicsAsync`): `All` goes once to the tenant's topic `tenant:events`, `Global` to `global:events`, `Current` to the session's topic (`session:{sid}`, or the user's own topic when there is no session, e.g. in a job). For every other target, Coworkee first asks [presence](../modules/realtime.md#presence) for the online users of the tenant and runs the target only for them. Each of them gets the event on their `user:{id}` topic. The cost therefore depends on how many users are online, not on the size of the tenant.
- **Stored notifications and mails** (`UsersAsync`): the active users of the tenant, in one query. User ids (also with `Current` and `Except` of ids) need no database and are used as given, as `NotifyAsync` has always done.

Users of other tenants and inactive users are never included, even if an `IAudienceResolver` returns them. Topics are still authorized when a client subscribes: it can only follow its own user and session topics, `tenant:events` of its own tenant and `global:events`.

## Realtime events for a target

`RealtimeEvents` publishes to a target instead of a topic. Inside a unit of work with pending changes the event is sent after the commit (and not at all on a rollback), otherwise at once:

```csharp
internal sealed class ApproveOrderHandler(AppDbContext db, RealtimeEvents events) : IHandler<ApproveOrder, Result>
{
    public async Task<Result> HandleAsync(ApproveOrder command, CancellationToken ct)
    {
        var order = await db.Orders.SingleAsync(o => o.Id == command.Id, ct);
        order.Approve();
        await events.PublishAsync(EventTarget.Permission(OrderPermissions.View).Except(EventTarget.Current), "orders.approved", new { order.Id }, ct);
        return Result.Success();
    }
}
```

Clients receive it on the topics they follow anyway (`user:{id}`, `tenant:events`, `global:events`, `session:{sid}`). A Blazor page subscribes to one of them with `RealtimeClient.SubscribeAsync` and checks the `Type`. Like every realtime payload, it goes to everyone in the target. Send ids and what changed, but no data that some of them must not see.

## Typed events

Give an event type a stable name and publish it to a target. The name stays the same when you rename or move the type. Without the attribute, the short type name is used, never the full CLR name:

```csharp
[EventName("orders.approved")]
public sealed record OrderApproved(Guid OrderId, string Number);   // in the contracts, shared with the client

await events.PublishAsync(EventTarget.Permission(OrderPermissions.View), new OrderApproved(order.Id, order.Number), ct);
```

In Blazor, `RealtimeClient.On<T>` subscribes and deserializes the event for you. It handles reference counting, reconnects and resubscribes the way `SubscribeAsync` does:

```csharp
// an event of the server: on every topic a target reaches this user on (their own, tenant:events, global:events, their session)
await using var approved = await Realtime.On<OrderApproved>(e => InvokeAsync(() => Snackbar.Add(L["Order {0} approved", e.Number])));

// entity changes: OrderDto follows type:Order (the name without "Dto"), with who and when; skipOwn leaves out the user's own changes
await using var changes = await Realtime.On<EntityChanged<OrderDto>>(c => InvokeAsync(ReloadAsync), skipOwn: true);
await using var one = await Realtime.On<EntityChanged<OrderDto>>(c => c.IsDeleted ? GoBackAsync() : ReloadAsync(), topic: RealtimeTopics.Entity("Order", id));
```

```razor
<RealtimeEvent T="EntityChanged<OrderDto>" OnEvent="ReloadAsync" SkipOwn="true" />
<RealtimeEvent T="OrderApproved" OnEvent="ShowApproved" />
```

`EntityChanged<TDto>` has `EntityType`, `EntityId`, `Action`, `ChangedProperties`, `Actor` and `At`, but never values: the client reloads what it is allowed to see. `ToastPayload` has a name as well (the shell's `ToastNotifier` uses `On<ToastPayload>`). In TypeScript, `onEvent<T>(realtime, 'orders.approved', targetedTopics(userId, sessionId), handler, { skipActor: userId })` does the same.

## Who, when, why

Every `RealtimeEnvelope` has metadata that the publisher fills in without a lookup: `Id` (unique per message), `At` (when it was sent), `Actor` (`ActorInfo(UserId, Name, ImpersonatorId)`; null for the system) and `CorrelationId` (the trace of the request). With it a component can ignore its own user's changes or say who made one:

```csharp
_subscription = await Realtime.SubscribeAsync(RealtimeTopics.Type("Order"), envelope =>
    envelope.Actor?.UserId == _me ? Task.CompletedTask : InvokeAsync(ReloadAsync));
```

Older clients ignore the new fields. `@coworkee/client` has types for them (`RealtimeEnvelope.actor`, `Toast`).

## Toasts in the client

`Delivery.Toast` sends `notification.toast` (`ToastPayload`: title, body, severity, link, arguments, type) to the target. No row is stored and no mail is sent.

`CoworkeeAppShell` (and so `CoworkeeLayout`) shows it to signed-in users as a snackbar, with the link as the *Open* action. It is translated like a notification: with `Arguments` (even an empty list), title and body are English texts with `{0}` placeholders. `options.ShowToasts = false` turns this off. The app then places `<ToastNotifier />` itself or handles `ToastPayload.Event` in its own code.
