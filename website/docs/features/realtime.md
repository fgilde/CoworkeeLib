---
title: "Realtime updates and collaboration for Blazor apps"
description: "SignalR realtime for ASP.NET Core and Blazor apps: live tables and detail pages, presence, notifications, chat, comments, background jobs and a Redis backplane."
---

# Realtime and collaboration

A Coworkee app keeps one SignalR connection per tab, and most of what other people do arrives over it. A table reloads when its entity changes. A detail page notices that its record was deleted and goes back to the list. When an admin takes a role away, the menu entries disappear while the user still has the page open.

For most of this you only need one attribute on the entity and no code in the page.

## Entity changes in the UI

```csharp
[Realtime(CatalogPermissions.Brands.View)]
public sealed class Brand : AuditedEntity, IMultiTenant { }
```

Every committed insert, update and delete of `Brand` now goes to the users of the tenant who hold `Brands.View` (a soft delete counts as a delete). A `CoworkeeDataTable` of `BrandDto` picks this up by itself. It reloads once for changes that arrive together, so a bulk delete of 200 rows does not mean 200 reloads. In detail pages and everywhere else you subscribe explicitly:

```razor
<EntityWatch EntityType="Brand" EntityId="Id" ReturnHref="/catalog/brands" OnChanged="LoadAsync" />
<RealtimeSubscription Topic="type:Brand" OnEvent="_ => LoadAsync()" />
```

Two things stay your job. Records that only some users may see should be published on separate topics with `IRealtimePublisher.PublishAsync`. And `ExecuteUpdate`/`ExecuteDelete` skip the change tracker, so nothing is published for them unless you do it yourself.

Permission changes arrive the same way. After a role, grant or group membership is saved, the client reloads its permissions, and `AuthorizeView` and the page guard check again. The server also removes the user from topics they may no longer follow.

A user with several roles can pick one in the app bar and act only within it, and the `NotAllowed` component offers to switch to a role that would open the page.

## Presence, notifications and chat

A user with at least one open connection is online, shown as a green dot on `UserAvatar`. Closing the last tab turns them offline after a few seconds, so the status does not flicker when a page reloads.

Notifications appear in the bell of the app bar and on `/notifications`, live in every tab, with a daily digest mail for the unread ones:

```csharp
await notifier.NotifyAsync([reviewerId], "review.requested", "Review requested",
    $"{asset.Name} waits for you", link: $"/assets/{asset.Id}", ct);
```

`NotifyLocalizedAsync` does the same with English texts as keys, so all readers get the text in their own language. If you register notification types (`AddNotificationTypes`), you also get ([preferences, following and delayed mails](../modules/realtime.md#preferences-following-and-delayed-mails)):

- categories and preferences per user, in the app and by e-mail
- following of records (`Followable<T>`, `CoworkeeFollowButton`)
- `INotifier.PublishAsync` for recipients, followers and an audience
- mails per notification with delay, debounce and a mail template per type

You describe who gets something with an [event target](../fundamentals/event-targets.md). It works the same for notifications, toasts, mails and realtime events. The recipients are resolved in the database, and for live messages only among the users who are online:

```csharp
await notifier.SendAsync(new NotificationRequest(EventTarget.Permission(OrderPermissions.View).Except(EventTarget.Current), "Order shipped")
    { Delivery = Delivery.Stored | Delivery.Toast, Mail = MailDelivery.WhenOffline }, ct);
await notifier.ToastAsync(EventTarget.All, "Maintenance at 18:00", NotificationSeverity.Warning, ct);
```

`Coworkee.Chat` adds direct and group chats inside a tenant: formatted messages, `@` mentions of people and `#` mentions of records, replies, reactions, files and pictures, read marks and a typing indicator. A new message pops up as a snackbar unless the chat is already open.

The chat page opens every chat as a separate panel beside the list, and any chat can be moved into its own window. Mini chats dock at the bottom right, and `/chat/app` can be installed as a separate app. With `@AI` the assistant answers in a chat with other people, and AI chats are in the same list.

You can start audio and video calls with screen sharing from any chat, 1:1 or as a group meeting. They run on the app's own LiveKit server. The other members' clients ring. A running call shows a join button in the list, the chat header and the mini chat, and the thread keeps missed calls and the duration of calls ([chat](../modules/chat.md)).

## Comments, tags, ratings and reactions

`Coworkee.Social` adds threaded comments, tags, 1 to 5 star ratings and emoji reactions to the entities you choose:

```csharp
context.Services.AddCoworkeeSocial(social => social
    .Comments<Product>("Products", id => $"/products/{id}")
    .Tags<Product>("Products"));
```

Each block has its own view, create and moderate permission. `CoworkeeComments`, `CoworkeeTags` and `CoworkeeRating` take entity type and id and hide the inputs the user may not use, and comment threads reload live. Comments can have a status (open, closed) that `Social.Comments.SetStatus` changes, and `CoworkeeReactions` shows the emoji row ([status, app values and checks](../modules/social.md#status-app-values-and-checks), [reactions](../modules/social.md#reactions)).

## Mail, jobs and the Redis backplane

Mails are Scriban templates with per-culture defaults that admins can override. Admins can also write their own and send them as campaigns to smart lists of users. Sending is queued and retried by a background job.

Jobs run on Hangfire, as the user who enqueued them, so tenant filters and audit behave as they do in a request:

```csharp
jobs.Enqueue<RenderPreviewJob, RenderPreview>(new RenderPreview(asset.Id), queue: "processing");
services.AddRecurringJob<CleanupJob>("cleanup", "0 3 * * *");
```

One instance needs nothing else. With several API instances, a `redis` connection string turns on the SignalR backplane and shares presence and cache invalidation between them. The Aspire app host adds the Redis container on its own; `UseRedis(...)` uses an existing server, `WithoutRedis()` leaves it out. If Redis stops answering, the services log a warning and continue with their local state.

**Status:** a campaign whose worker shuts down mid-run stays in `Sending` and is not resumed. The presence query reads one Redis hash per instance, so it is meant for a handful of instances.

- [Realtime and notifications](../modules/realtime.md): topics, active role, presence, notification endpoints
- [Chat](../modules/chat.md) and [comments, tags, ratings and reactions](../modules/social.md)
- [Mailing](../modules/mailing.md): templates, campaigns, mail providers
- [Background jobs](../modules/background-jobs.md) and [scaling out with Redis](../hosting/redis.md)
