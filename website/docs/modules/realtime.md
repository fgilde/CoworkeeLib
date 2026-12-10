# Realtime and notifications

`Coworkee.Realtime` (`CoworkeeRealtimeModule`) runs a SignalR hub that tells every open tab about changes; `Coworkee.Notifications` (`CoworkeeNotificationsModule`, depends on realtime and [mailing](mailing.md)) adds the notifications of users, their inbox, preferences, mails and push. Apps from the template have both (template option `notifications`, on by default):

```csharp
[DependsOn(typeof(CoworkeeNotificationsModule))]
public sealed class MyAppDatabaseModule : CoworkeeModule;
```

## Live for everyone

What one user saves reaches every other open browser of the tenant at once, without code in your pages. Left the administrator, right John in a second browser, working in German: a new product appears in his list, a role adds the *Sales* menu, another default theme repaints his app, the app bar moves to the bottom, and when German is switched off his app turns English.

<video class="cw-doc-video" autoplay muted loop playsinline controls preload="metadata" width="1600" height="618" poster="../../assets/videos/realtime-live-poster.webp" aria-label="Two browsers side by side: what the administrator changes on the left appears at once for John on the right">
  <source src="../../assets/videos/realtime-live.webm" type="video/webm">
  <source src="../../assets/videos/realtime-live.mp4" type="video/mp4">
</video>

## What arrives live

Every open tab follows these changes without a reload:

| Change | What the client does |
|---|---|
| A `[Realtime]` entity is created, changed or deleted (also soft deleted) | every `CoworkeeDataTable` of that entity reloads; a detail page with `EntityWatch` reloads, or says the entry is gone and goes back |
| Roles, role grants, group memberships or the active role change | the client reloads its permissions: navigation, `PermissionView`, `AuthorizeView` and the page guard evaluate again, so a page turns into "not allowed" or back into the page |
| A user is deactivated, locked, signed out or changes the password | his sessions end (see [Clients and sessions](../security/clients.md)) |
| The active role setting is switched | every client reloads its permissions |
| Someone sends a chat message | the recipient sees a snackbar with a link to the conversation, unless it is open; an open conversation shows it at once |
| A conversation is read | unread counts follow in every tab (also the count on the chat link), the sender sees the read mark |
| Someone comes online, goes offline or changes his status | the dot on every avatar of that user |
| Someone changes name or picture | every avatar and user card showing that user updates |
| A notification arrives or changes | bell, count and notifications page follow |
| Features, languages, theme lists | feature gates, language menu and theme lists follow |
| The tenant's default theme changes, or a theme in use is edited | every client repaints with it |
| A global or tenant setting is saved (also app bars and header items) | every client reloads its settings; theme, layout and assistant follow |
| A language is switched off | its users move to the default language and are told so |
| A translation is edited, the default language changes | the texts change at once; users without a language of their own move to the new default |

## Entity changes

Mark an entity, and every committed insert, update and delete is pushed over SignalR to the users of the tenant who hold the permission. A soft delete is reported as a deletion:

```csharp
[Realtime(CatalogPermissions.Brands.View)]
public sealed class Brand : AuditedEntity, IMultiTenant { }
```

Each change goes to two topics: `type:Brand` (every row of the type) and `entity:Brand:{id}` (that row). A `CoworkeeDataTable` follows its entity by itself: the topic is `type:` plus the row type without `Dto`, so a table of `BrandDto` reloads on every change of `Brand`, once per burst (a bulk delete sends one event per row). Set `RealtimeTopic` when the row type is named differently, or to an empty string to turn it off; a table over a `DataSource` follows nothing unless `RealtimeTopic` is set:

```razor
<CoworkeeDataTable T="UserRow" EntitySet="Users" RealtimeTopic="type:User" ... />
```

A detail page watches its entry (topic `entity:{EntityType}:{EntityId}`):

```razor
<EntityWatch EntityType="Brand" EntityId="Id" ReturnHref="/catalog/brands" OnChanged="LoadAsync" />
```

Anything else subscribes to a topic with `RealtimeSubscription`; it follows a changed `Topic`:

```razor
<RealtimeSubscription Topic="type:Brand" OnEvent="_ => LoadAsync()" />
```

`ExecuteUpdate` and `ExecuteDelete` bypass the change tracker, so nothing is published for them. Tell the clients yourself after such a bulk change:

```csharp
await publisher.PublishAsync(tenantId, RealtimeTopics.Type(nameof(Brand)), RealtimeEventTypes.EntityChanged,
    new EntityChangedPayload(nameof(Brand), "*", EntityChangedPayload.Deleted, []), ct);
```

Rows another system writes (an external database, a sync job) never pass the app's `SaveChanges`. Watch them by their dates instead: while someone follows `type:X` or `entity:X:{id}`, the set is read every interval and each row newer than the last look is sent as `EntityChanged` (`Created` or `Updated`), so tables, detail pages and client entity copies follow it. Following the set needs the given permission:

```csharp
services.AddRealtimeWatch<StockItem>(ErpPermissions.StockItems.View, watch => watch
    .ChangedAt(s => s.UpdatedAtUtc)         // indexed; set on insert too
    .Every(TimeSpan.FromSeconds(30))      // default
    .LookBack(TimeSpan.FromMinutes(5))    // rows that land later than their date
    .Read((rows, _) => rows.IgnoreQueryFilters(["Warehouse"])));
```

Name only indexed date columns: a look reads `a > @since OR b > @since`, so one column without an index scans the whole table on every look (on a table of 2.3 million rows a minute instead of milliseconds). If the system sets the changed date on insert too, `ChangedAt` alone finds new rows; they then come as `Updated`. The watch reads as the system (no user), with one query per interval for all followers; nothing is read while nobody follows. Rows of an `IMultiTenant` set go to their own tenant, others to every tenant that follows. More than `MaxEvents` (200) changed rows in one look send one event for the whole set. Every instance watches for its own connections.

A watch can be switched off and on while the app runs, e.g. to see what live updates cost: users with `Realtime.Watches.Manage` get a switch from `<RealtimeWatchSwitch EntityType="StockItem" />` (above the list), backed by `GET /api/v1/realtime/watches` and `PUT /api/v1/realtime/watches/{entityType}`. Switched off, it reads nothing; switched on, it starts from the newest rows. The switch holds per instance until a restart.

Other modules hear what a watch finds through `IRealtimeWatchListener`: `WantsAsync(type)` keeps the watch reading while no page follows the set, `ChangedAsync(type, changes)` gets the changed rows of each look (key, tenant, created or updated, date). While a listener wants the set, a look with more than `MaxEvents` rows sends them in chunks, oldest first, up to 10,000 rows (beyond, a warning names the window), and the watch keeps its place in the table `cw.RealtimeWatchMarks` so a restart goes on from it (at most `CatchUp`, 24 hours, back). The table comes with `AddRealtimeWatch`: add a migration. [Webhooks](webhooks.md#all-entities-and-watched-sets) use it to send events of watched sets without reading them a second time, [Elsa workflows](workflows-elsa.md#activities-and-triggers) to start *Entity changed* for the sets they watch.

Private data needs more care: entities only some users may see should not use the type topic. Publish your own topics instead:

```csharp
await publisher.PublishAsync(tenantId, $"folder:{folder.Id}", "AssetAdded", new { asset.Id }, ct);
```

An entity can also name topics of its own: `IHasRealtimeTopics.RealtimeTopics` on the entity, or an `IRealtimeTopicMapper` service for entities you do not own (`TopicsFor(entity)`). Their changes go to those topics as `EntityChanged` too, also without `[Realtime]`; the notifications of a user, for example, go to `user:{id}`. A mapper can also send payload-free signals (like `IHasRealtimeSignals`) for such entities: `SignalsFor(entity)`, one per topic and tenant for the whole save; Identity signals `tenant:data-filters` this way when roles, memberships or the active role change.

```csharp
internal sealed class MembershipSignals : IRealtimeTopicMapper
{
    public IEnumerable<string> TopicsFor(object entity) => [];

    public IEnumerable<string> SignalsFor(object entity) => entity is TeamMember ? [DataFilterTopics.TenantChanged] : [];
}
```

With several API instances, set the connection string `redis` for the SignalR backplane. The app host does that for every service that references `Coworkee.Realtime`. The same connection carries the session changes between the instances (see [Clients and sessions](../security/clients.md)): each instance ends the hub connections of a session that was ended, whichever instance holds them.

## Topics

Clients connect to the hub at `/hubs/realtime` (signed in; when its token expires the server closes the connection so that the client reconnects, through the web app with a fresh token, and subscribes its topics again) and call `Subscribe(topic)` and `Unsubscribe(topic)`; every message arrives through `OnEvent` as a `RealtimeEnvelope(Topic, Type, Payload)` with `Id`, `At`, `Actor` and `CorrelationId` (see [Who, when, why](../fundamentals/event-targets.md#who-when-why)). The server lets a connection join a topic only when an `IRealtimeTopicAuthorizer` that handles its prefix agrees:

| Topic | Who may follow it | What goes there |
|---|---|---|
| `type:{Entity}`, `entity:{Entity}:{id}` | holders of the permission of the entity's `[Realtime]` attribute; for `entity:` also holders of it on that resource (`[Realtime(permission, ResourceType = ...)]`) | `EntityChanged` |
| `user:{id}` | that user | his notifications, chat, `SessionRevoked` |
| `session:{sid}` (`RealtimeTopics.Session`) | connections whose token carries that `sid` | `ImpersonationEnded` (`ImpersonationEndedPayload`) when a *Log in as* ends, see [identity](../features/identity.md#log-in-as-another-user) |
| `tenant:...` | every signed-in user of the tenant | e.g. `tenant:permissions`, `tenant:presence`; `tenant:events` for `EventTarget.All` |
| `global:...` | every signed-in user | e.g. `global:permissions`; `global:events` for `EventTarget.Global` |

Other prefixes are refused unless an app registers its own `IRealtimeTopicAuthorizer` (`Handles(topic)`, `AuthorizeAsync(topic, ct)`), as the social, workflow and record attachment modules do for their topics. `IRealtimePublisher.PublishAsync(tenantId, topic, type, payload)` sends to a topic, `RealtimeEvents.PublishAsync(target, type, payload)` to an [event target](../fundamentals/event-targets.md#realtime-events-for-a-target) (permission, role, group, ids; online users only, after the commit); apps can decorate it to forward messages to hubs of their own. `SessionRevoked` (`SessionRevokedPayload`: reason, `KeptSessionId`, `EndedSessionId` when only one [session](../security/clients.md#sessions) ended) passes the publisher once per session change on every instance, but `RealtimePublisher` sends it to no group: the identity module ends exactly the hub connections of that session (see [Clients and sessions](../security/clients.md#signing-out-everywhere-and-locking)).

## Permissions

Saving roles, role or user grants, group memberships, group roles or the active role publishes on `tenant:permissions`; the setting below publishes on `global:permissions`. The server drops its cached permissions after the commit, the client's `PermissionStore` reloads them once per burst and raises `Changed` when the set differs (or the server became reachable or unreachable), and the authentication state provider tells `AuthorizeView` and `AuthorizeRouteView` to evaluate again. Nothing in a page needs to subscribe for permission checks. `Changed` does not mean "something identity-related changed": a role or membership change that leaves the user's permissions as they are does not raise it, so a component that lists roles or groups subscribes `tenant:permissions` itself (`RealtimeSubscription`, debounced), as the app bar's role switch does.

Topics a user may no longer follow are taken back on the server: after such a change every instance asks the topic authorizers again for the topics its connections follow and removes the connections from the groups they may no longer join, so no change notices of an entity type reach a user who lost the permission to view it (also after switching the active role). The client subscribes its topics again when its permissions grew.

## Active role

A user with several roles chooses one in the app bar ("All roles" or one of them). As long as one is active, his permissions come only from that role: neither his other roles nor grants given to him directly count. The server applies it in every permission check, so the API refuses what the role does not allow; it never grants more than the user's roles do. The choice is stored with the user (a user claim) and follows him to every device; a role taken away from him falls back to all roles.

The system setting **Act within one role** (`Account.ActiveRole`, under Sign-in security) turns it on and off; it is on by default. Without the account module the active role is always allowed.

When a page is not allowed, `NotAllowed` lists the user's other roles that grant the page's permissions and switches to one with a click; the page then appears by itself. The app's router shows it:

```razor
<AuthorizeRouteView RouteData="routeData" DefaultLayout="typeof(CoworkeeLayout)">
    <NotAuthorized>
        <NotAllowed PageType="routeData.PageType" />
    </NotAuthorized>
</AuthorizeRouteView>
```

| Endpoint | |
|---|---|
| `GET /api/v1/identity/roles/me?permission=` | own roles, the active one, whether each grants the permission |
| `PUT /api/v1/identity/roles/me/active` | `{ "roleId": null }` acts with all roles again |

## Presence

A user with at least one hub connection is online (connections of his [publishable keys](../security/api-keys.md#publishable-keys) do not count: they are visitors' pages), however many tabs he has open; after the last one closes he turns offline after a few seconds, so a reload does not flicker. Changes go as `presence.changed` on `tenant:presence`, `GET /api/v1/realtime/presence` lists who of the tenant is online, and `UserAvatar` shows a dot (`ShowPresence="false"` hides it). With several API instances a user counts per instance. On top of online and offline people choose a status (*Busy*, *Away*, own ones) with a text and an end, turn away after idle time and may appear offline: see [User status](user-status.md).

## Chat

A message goes as `chat.message` to the topics `user:{id}` of every member of its chat, reading as `chat.read`, writing as `chat.typing`, name and member changes as `chat.conversation` ([Chat](chat.md#live-events)). The app bar's `ChatNotifier` shows a snackbar with the sender and the start of the text whose action opens the chat as mini chat; it stays quiet while that chat is on screen in one of the user's windows: on the chat page, in the dock, in a window of its own or the chat app ([Chat](chat.md#panels-windows-and-the-chat-app)). It also puts the unread count (`GET /api/v1/chat/unread-count`) on the chat link of the navigation and keeps it live in every tab.

Any page can show a count on its navigation link the same way: `NavigationBadges.Set("/orders", 3)`.

## Notifications

```csharp
await notifier.NotifyAsync([reviewerId], "review.requested", "Review requested", $"{asset.Name} waits for you", link: $"/assets/{asset.Id}", ct);
```

Localizable notifications take the English texts as keys with `{0}` placeholders and the arguments apart; every reader sees them in his language (the texts belong into the app's translations), also in the digest mail, which takes the reader's `Localization.Culture` (his own, else his tenant's, else the system's):

```csharp
await notifier.NotifyLocalizedAsync(adminIds, "account.registration", "New registration", "{0} ({1}) waits for activation.", [name, email], $"/admin/users/{id}", ct);
```

Recipients whose [status](user-status.md#do-not-disturb) does not want to be disturbed (*Busy*) get every notification stored and listed, but without a snackbar or push notification.

`SendAsync` takes an [event target](../fundamentals/event-targets.md) instead of user ids and says how it is delivered: stored in the inbox (default), as toast (a snackbar for whoever of the target is online, no row), and when a mail goes out:

```csharp
await notifier.SendAsync(new NotificationRequest(EventTarget.Permission(OrderPermissions.View), "Order {0} shipped")
{
    Type = "orders.shipped", Arguments = [order.Number], Link = $"/orders/{order.Id}",
    Delivery = Delivery.Stored | Delivery.Toast, Severity = NotificationSeverity.Success,
    Mail = MailDelivery.WhenOffline,   // ByPreference (default) | Never | Always | WhenOffline
}, ct);
await notifier.ToastAsync(EventTarget.All, "Maintenance at 18:00", NotificationSeverity.Warning, ct);
```

| `Mail` | Who gets a mail (the type's delay applies to all) |
|---|---|
| `ByPreference` | as each recipient's preference for the type says (default; `NotifyAsync` and `PublishAsync` work this way) |
| `Never` | nobody |
| `Always` | every recipient whose preference is not *Off* |
| `WhenOffline` | every recipient without a realtime connection when it is sent |

Recipients of a stored notification or mail are the target's users and the followers of `EntityType`/`EntityId` (as for `NotificationMessage`); the preferences apply, *Off* wins. The actor gets it only when the target names him by id or as `EventTarget.Current`. A toast leaves after the commit of the pending unit of work, at once when nothing is pending. `NotifyAsync`, `NotifyLocalizedAsync` and `PublishAsync` work as before. A decorator of `INotifier` forwards `SendAsync` to the notifier it wraps; one written before it passes stored requests to user ids on to `PublishAsync` and refuses the rest.

Users see them in the bell of the app bar and on the notifications page, live through SignalR (topic `user:{id}`). A daily digest mails the unread ones (see [Daily digest](#daily-digest)).

The bell shows the unread count and the latest ten; a notification that arrives pops up as a snackbar with a link to it. Clicking one marks it read and opens its link (only pages of the app). Each can be marked read or unread again and deleted; the bell marks all as read, the page `/notifications` (also a tab of `/profile`) pages through all or only the unread ones and deletes all. Every change reaches all open tabs of the user at once: the client's `NotificationCenter` holds the unread count and raises `Changed` once per burst, also after "mark all as read".

| Endpoint | |
|---|---|
| `GET /api/v1/notifications?unreadOnly=&type=&category=&done=&search=&oldestFirst=&page=&pageSize=` | newest first, `oldestFirst=true` the other way (at most 100 per page); filters: unread, type, category (several separated by commas: `category=Shipment,Booking`), open (`done=false`) or done, text in title or body. In Blazor: `ICoworkeeApi.GetNotificationsAsync(new NotificationFilter(Category: "Shipment,Booking", OldestFirst: true), page)` |
| `GET /api/v1/notifications/unread-count` | |
| `GET /api/v1/notifications/counts` | open, unread and open per category |
| `POST /api/v1/notifications/{id}/read`, `/{id}/unread` | |
| `POST /api/v1/notifications/read-all` | |
| `POST /api/v1/notifications/{id}/done`, `/{id}/undone` | done also marks read |
| `GET /api/v1/notifications/preferences`, `PUT .../preferences/{type}` | the user's choice per registered type |
| `GET /api/v1/notifications/follows`, `GET/PUT/DELETE .../follows/{entityType}/{entityId}` | followed entities, follow state, follow, unfollow |
| `DELETE /api/v1/notifications/{id}`, `DELETE /api/v1/notifications` | one, all |
| `GET /api/v1/notifications/push`, `PUT .../push`, `DELETE .../push/{id}` | Web Push key and the user's devices, subscribe a device, remove one (see [Push](#push)) |

### Preferences, following and delayed mails

Apps register the notification types users choose for themselves, and the entity types they may follow:

```csharp
services.AddNotificationTypes(n => n
    .Add("shipment.eta", "Shipment", "Estimated arrival changed", NotificationScope.Followed, inApp: true, email: true, emailDelay: TimeSpan.FromMinutes(1))
    .Add("quotation.new", "Quotation", "New quotation", NotificationScope.All)
    .Followable<Shipment>("Shipments", id => $"/shipments/{id}"));
```

A type has a category (inbox filter and counts), a name (localization key) and defaults: the scope (`Off`, `All`, `Followed`) and the channels (in the app, by e-mail). Each user overrides them per type on the *Preferences* tab of `/notifications` (`NotificationPreference`, table `cw.NotificationPreferences`). Following is opt-in per entity type: with `Followable<TEntity>` the user must see the row through the entity's OData set (403 without the set's permission, 404 for a hidden, foreign or guessed id).

!!! warning "`Followable(string)` checks nothing"
    With `Followable("Type")` users may follow any id, and nobody checks that they may see it. Notifications with such an entity (`EntityType`/`EntityId`) reach no follower and no audience member, because nobody can check who sees it; send them without an entity, or register the type with `Followable<TEntity>`. Register records some users must not see with `Followable<TEntity>`.

`CoworkeeFollowButton` (`EntityType`, `EntityId`, `Title`) follows and unfollows on a detail page; the *Following* tab lists what the user follows. `NotificationFollow` (`cw.NotificationFollows`) is public, so apps filter their lists by it (followed only, an is-followed column).

`INotifier.PublishAsync(NotificationMessage)` sends to three kinds of recipients:

```csharp
await notifier.PublishAsync(new NotificationMessage("shipment.eta", "Estimated arrival of {0} changed", "New: {1}")
{
    Arguments = [shipment.Number, eta.ToString("d")],
    Link = $"/shipments/{shipment.Id}",
    EntityType = "Shipments", EntityId = shipment.Id,  // its followers
    Audience = usersWhoMaySeeIt,                        // everybody with the preference All
    Recipients = [shipment.OwnerId],                    // addressed directly
}, ct);
```

Addressed users get it unless their scope is Off; followers when it is All or Followed (limited to the audience when one is given) and the audience when it is All, both only while they still see the entity: each of them is checked once as himself against the set of the `Followable<TEntity>` registration (permission, row and data filters, groups), also when an audience is given. Addressed users are not checked. The actor gets it only when addressed. Per recipient the channels decide: in the app a notification, by e-mail the mail `Notifications.Notification` in the reader's language, only to an active address (without one the notification stays in the daily digest). A type with `emailDelay` lets the mail wait in `cw.PendingNotificationMails`; another notification of the same user, type and entity before that replaces it and waits anew, so a burst of changes ends in one mail with the latest text (a message without `EntityType` and `EntityId` is not merged: each waits on its own). The job `coworkee-notification-mails` sends due mails every minute. A waiting mail is unique per user, type and entity and is written through the outbox after the sending command commits: a command that fails sends no mail, and parallel notifications or the job never fail the command (the outbox handler retries; the API host runs the outbox with `AddCoworkeeOutboxProcessing`); the job takes a mail only in the version it read (`Version` changes on every replacement), a mail replaced meanwhile waits anew. Publish inside the command, before its unit of work is saved (in a handler the pipeline saves), or after the commit from a domain event handler: the in-app notifications, immediate mails and the outbox message of a delayed mail are part of that save, so a command that fails sends nothing, and code that publishes after its last `SaveChangesAsync` must save again.

The check costs one query per distinct follower or audience member, because permissions, row filters and groups differ per user. An audience narrows who is asked for (followers inside it plus its members), it does not replace the check. Apps that address users themselves check them with the scoped `NotificationAudience.SeeingAsync(userIds, entityType, entityId, ct)`, which returns the users who still see the record (none for an entity type without `Followable<TEntity>`):

```csharp
var seeing = await audience.SeeingAsync(owners, "Shipments", shipment.Id, ct);
await notifier.PublishAsync(new NotificationMessage("shipment.eta", "ETA changed") { Recipients = [.. seeing] }, ct);
```

`NotifyAsync` and `NotifyLocalizedAsync` are `PublishAsync` with `Recipients`; unregistered types reach them in the app only, as before.

The inbox lists open notifications by default; *Done* moves one out of it (and marks it read), the chips *To do*, *Done* and *All* switch between open, done and all, the category chips filter by category with their open counts, the search looks in title and body.

### Mail templates per type and delay per tenant

A type can mail with a template of its own and take the mail delay from the sender's tenant:

```csharp
services.AddNotificationTypes(n => n
    .Add("shipment.eta", "Shipment", "Estimated arrival changed", NotificationScope.Followed, email: true, emailDelay: TimeSpan.FromMinutes(1),
        mailTemplate: "Shipments.EtaChanged",
        resolveEmailDelay: async (services, ct) =>
            int.TryParse(await services.GetRequiredService<IFeatureChecker>().GetValueAsync("Shipments.MailDelayMinutes", ct), out var minutes)
                ? TimeSpan.FromMinutes(minutes) : null));

await notifier.PublishAsync(new NotificationMessage("shipment.eta", "Estimated arrival of {0} changed")
{
    Arguments = [shipment.Number],
    EntityType = "Shipments", EntityId = shipment.Id,
    MailModel = new { shipment = new { shipment.Number, shipment.PortName }, OldValue = before.ToString("yyyy-MM-dd"), NewValue = after.ToString("yyyy-MM-dd") },
}, ct);
```

`mailTemplate` names a mail template of [mailing](mailing.md) (registered with an `IMailTemplateContributor`, or an own template), so administrators change it on the mail templates page per language and tenant. It renders `MailModel` (an object or a dictionary): its members are the template's top-level names, named like the members of any mail model (`OldValue` is `old_value`), next to `user` (`first_name`, `email`) and `notification` (`title`, `body` in the reader's language, absolute `link`). The library fills those, so `PublishAsync` refuses a model whose top level has a member `user`, `notification`, a variable of the layout (`subject`, `content`, `unsubscribe_url`) or the name of a Scriban builtin (`string`, `html`, `date`, `array`, `math`, `object`, `regex`, `timespan`, ...), in any case and with or without underscores (`ArgumentException`), and also one larger than 32 KB as JSON (`NotificationMailModel.MaxBytes`). The model is stored as JSON with the outbox message and the waiting mail, so a delayed mail renders the model of the latest notification of its entity; values arrive as text, numbers, booleans, lists and objects, so format dates before publishing. Delayed mails render in the tenant that sent them (its template versions, its mail log). A type without a template, or with a name no template has (a warning goes to the log), and a mail without a model (for example one that waited since before its type got a template) send the generic `Notifications.Notification` as before; its model is passed too, so a tenant's version of the generic template can read it. A template that fails to render (for example an edited version the model does not fit) sends the generic mail instead, and if that fails as well the mail is dropped; both are logged, and neither fails the sending command nor the other mails of the job's run.

Give the template's definition `NotificationMailModel.Sample(model)` as its sample: the preview and the test mail on the mail templates page then show the sample model with a sample `user` and `notification`.

```csharp
context.Add(new MailTemplateDefinition("Shipments.EtaChanged", "Estimated arrival changed",
    NotificationMailModel.Sample(new { shipment = new { Number = "S-1", PortName = "Hamburg" }, OldValue = "2026-05-01", NewValue = "2026-05-03" }),
    EmbeddedTemplates.Load(typeof(ShipmentMails).Assembly, "Shipments.EtaChanged")));
```

`resolveEmailDelay` runs when a notification is published, with the services of the sender's scope (its tenant, features and settings). Its result is the delay for this notification; `null` keeps `emailDelay`, `TimeSpan.Zero` mails at once. A resolver that throws is logged and `emailDelay` applies; it never fails the publishing command. The waiting mail keeps the due time it got, a newer notification of the same entity sets a new one.

### Daily digest

The job `coworkee-notification-digest` mails every user with unread notifications since his last digest (at most one day back, at most 50 per mail) one mail with the template `Notifications.Digest`, in his language and with links to `Coworkee:Notifications:PublicAppUrl` (the web app; without it the links stay relative). Notifications that went out as a mail of their own (e-mail channel of a type) are left out. `Coworkee:Notifications:DigestCron` sets when it runs (cron in UTC, default `0 6 * * *`); the setting `Notifications.Digest` (*Daily e-mail with unread notifications*, system and user, default on) lets users switch it off.

### Push

With a VAPID key pair (`options.UsePush()` in the app host, or `Coworkee:Notifications:Push:PublicKey`, `PrivateKey` and `Subject`) every notification also goes as Web Push to the devices a user switched on in the inbox. Setup and delivery: [Phones, installable app and push](../ui/phones-and-pwa.md#push-notifications).

### Retention and personal data

Notifications are kept until the user deletes them; with the [Retention](retention.md) module the target `notifications` deletes them after the days set there. The personal data export has a section `notifications` (the notifications, push devices, preferences, followed records and waiting mails of the user); erasing the user removes them in every tenant.
