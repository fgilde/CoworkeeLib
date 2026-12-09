# Webhooks

`Coworkee.Webhooks` lets other systems hear about what happens in your app without polling. Admins of a tenant register endpoints; each endpoint gets a signed `POST` for the events it chose. Events are changes of the entity sets you opt in, workflow transitions, and events your own code publishes.

![The webhook page of an administrator: endpoints with owner, events and state, below them the latest deliveries (MyApp)](../assets/screenshots/webhooks-endpoints-light.webp){ .shot loading=lazy }

With the CLI: `coworkee new Shop --webhooks true` (off by default; the generated app sends events of every entity and offers the settings). By hand:

```csharp
[DependsOn(typeof(CoworkeeWebhooksModule))]
public sealed class MyAppDatabaseModule : CoworkeeModule
{
    public override void ConfigureServices(ModuleServiceContext context)
    {
        context.Services.AddCoworkeeWebhooks(webhooks => webhooks
            .AddAllEntities()                 // every entity set of the app, and every set watched with AddRealtimeWatch
            .Exclude<AuditNote>()             // ...but not these
            .Event("order.shipped", "An order left the warehouse")
            .WithAdminUI());                  // the tab Settings: administrators override the options below live
    }
}
```

Instead of `AddAllEntities()` you may name the sets one by one with `Entity<Product>()`. The module depends on the identity, background jobs and OData modules and needs the outbox processor (`AddCoworkeeOutboxProcessing`), all part of every generated app. It adds the tables `cw.WebhookSubscriptions` and `cw.WebhookDeliveries`; create a migration after adding it. `Entity<T>()` refuses an entity without a Guid `Id` at registration.

## Events

| Source | Event types | Data |
|---|---|---|
| `Entity<T>()` or `AddAllEntities()`, OData sets | `products.created`, `products.updated`, `products.deleted` (the set name in snake case) | the entity as its OData set returns it, read as the endpoint's owner |
| Sets watched with `AddRealtimeWatch` (with `AddAllEntities()` or `Entity<T>()`) | `shipments.created`, `shipments.updated` | as above |
| `IWebhookPublisher.PublishAsync(type, data)` | what you name, e.g. `order.shipped` | `data` as you pass it |
| Workflow transitions (with `Coworkee.Workflows`) | `workflow.transitioned` | the transition: entity type and id, from, to, transition, user, comment |
| [Rule alerts](alerts.md) (with `Coworkee.Alerts`) | `alert.raised`, `alert.cleared` | the alert: rule, severity, entity set and id, label, values, signal; only for rows the owner reads |
| Users, groups, roles and tenants (`SystemEntities`, on by default) | `users.created`, `groups.member_added`, `users.role_added`, `tenants.deleted`, ... | see [System events](#system-events) |
| Send test event | `webhook.test` | a short message |

An endpoint lists the events it wants: exact names, `products.*` for every event of a set, or `*` for all. The test event always goes through.

Your own events go out with the unit of work, like everything else written in a command:

```csharp
internal sealed class ShipOrderHandler(CoworkeeDbContext db, IWebhookPublisher webhooks) : IHandler<ShipOrderCommand, Result>
{
    public async Task<Result> HandleAsync(ShipOrderCommand command, CancellationToken cancellationToken)
    {
        var order = await db.Set<Order>().SingleAsync(o => o.Id == command.OrderId, cancellationToken);
        order.Ship();
        await webhooks.PublishAsync("order.shipped", new { order.Id, order.Number, order.Carrier }, cancellationToken);
        return Result.Success();
    }
}
```

Outside a command, call `SaveChangesAsync` yourself. The event is written to the outbox in the same transaction, so a rolled back command sends nothing.

Other modules' domain events can become webhook events too, without a reference between the modules: `Coworkee:Webhooks:DomainEvents` maps the type name of a domain event to an event type (`WorkflowTransitioned` → `workflow.transitioned`, `AlertRaised` → `alert.raised` and `AlertCleared` → `alert.cleared` are the defaults). A mapped event that carries `EntityType` and `EntityId` of an OData set only reaches owners who can see that entity. An event that implements `IEntityRowEvent` (Coworkee.Domain) names the fields of the row its data shows: owners who may not read all of them get it without those values (`WithoutFieldValues()`), and one with `WhenRowIsGone` still goes out, without the values, when the row was deleted, to owners who read the set.

## All entities and watched sets

`AddAllEntities()` takes every entity set registered with `AddODataEntity` by the app's modules whose entity has a Guid `Id`; the library's own sets (files, audit entries and so on) stay out; users, groups, roles and tenants come as [system events](#system-events). `Exclude<T>()` leaves a set out, also one named with `Entity<T>()`. The admin page offers whatever applies, grouped by entity.

Sets another system writes (rows that never pass the app's `SaveChanges`, such as the stock items of an ERP) send events too when they are watched with [`AddRealtimeWatch`](realtime.md#entity-changes). The webhook source hooks into what the watch already reads, there is no second poll: each look finds the rows whose changed-at column is newer than the last one, and every such row becomes `updated`; when the watch has a `CreatedAt` date in the window and has not sent the row before, it is `created`. A watched set cannot tell a deleted row, so it offers no `deleted`. While an active endpoint of any tenant wants events of a watched set, the watch reads it although no page follows it (the switch of the watch still turns it off). Rows of a set without `TenantId` go to every tenant with an endpoint for them; as always the owner's rights decide what is sent. Several instances find the same change: the event id comes from the set, the row and its date, so it is written and delivered once. A look that finds more rows than `MaxEvents` sends them, while an endpoint wants the set, in chunks of `MaxEvents`, oldest first (pages get one event for the whole set as before); only beyond 10,000 changed rows in one look is the window logged as a warning and its rows are not sent. A row of a watched set that the app itself saves is left to the watch, so it is not sent twice.

While an endpoint wants the set, the watch keeps its place in the app's database (table `cw.RealtimeWatchMarks`, forward only, shared by every instance): after a restart or deploy of all instances its first look goes on from there, so rows changed in between are sent too. It goes back at most `CatchUp` (24 hours, `watch.CatchUp(...)`); an older place starts at that limit and the skipped window is logged as a warning. Without the table (migration not applied) the place stays in memory and a restart starts from the newest rows.

`IRealtimeWatchListener` (Coworkee.Realtime) is the hook: a module that wants the changed rows registers one.

## What an endpoint receives

```http
POST /hooks/coworkee HTTP/1.1
content-type: application/json; charset=utf-8
webhook-id: 0199f0c4-6c55-7a1e-9c1a-5a8b3f0e2d11
webhook-timestamp: 1760620800
webhook-signature: v1,K5oZfzN95Z9UVu1EsfQmfVNQhnkZ2pj9o9NDN/H/pI4=

{"id":"0199f0c4-6c55-7a1e-9c1a-5a8b3f0e2d11","type":"products.updated","time":"2026-10-16T13:20:00+00:00","tenant":"0199…","data":{"id":"0199…","name":"Lamp","price":19.9}}
```

`id` is the event; it stays the same for every retry and for a redelivery, so receivers can drop duplicates. `tenant` is the tenant.

**The data is what the owner of the endpoint may read.** The owner is whoever created the endpoint; someone else who changes it (with `Webhooks.ManageAll`) does not take it over, so the data does not widen to the editor's permissions. An entity event is read through the entity set as that person: without the set's permission, or when a row filter (`IODataEntityFilter<T>`) hides the row, the endpoint gets nothing for it; hidden properties of the set and response filters (`ResponseFilter<T>`) apply as in the API, and navigation properties are left out. A hard deleted entity is sent as its id only. Data of `PublishAsync` is sent as it is, so leave out what not every admin may read.

## Filters

An endpoint may filter the changed rows it gets, per entity set, with the rules of the [data filter](../features/data-filters.md) editor: the same fields (also through references, `Brand.Name`), operators, value inputs and row pickers. Only a row that passes is sent. The match mode of the endpoint decides about updates:

| Mode | Created | Updated | Deleted |
|---|---|---|---|
| *Every change of matching rows* (`NewStateMatches`, default) | the new row passes | the row after the change passes | the row before the delete passed |
| *Only when a row starts to match* (`StartsToMatch`, rules on the row's own properties only) | the new row passes | the row did not pass before and passes now | the row before the delete passed |

The dialog shows the two as cards. *Every change of matching rows* keeps another system in sync with the rows of the filter: with `Status = Done`, also a later change of the comment of a done row is sent. *Only when a row starts to match* is a trigger: it sends once when the status becomes Done, and again only after the row has left the filter and comes back (send an invoice, raise an alert), so the receiver does not have to keep the old state itself. Neither sends an update that takes a row out of the filter: a receiver that keeps a copy does not learn from them that a row stopped matching.

The filter reads the state of the change, not a later one the row may have by the time the event leaves: when an endpoint of the tenant filters the set, the outbox message carries the values of the properties those filters name, before and after the change, and nothing else of the row; sets nobody filters carry no values. A value that cannot be written as JSON is left out, and a filter naming it then lets the change through for nobody. Related rows (`Brand.Name`) are read as they are when the event leaves, so *starts to match* refuses rules on related rows: it would miss the change of the reference itself. Relative dates (*today*, *in the last 7 days*) are read as of the change. A row a watch found has no old state: *starts to match* behaves like *new state matches* for it.

A hard deleted row is checked on its last values in memory. The owner's row filters and data filters cannot be applied to them, so while they narrow his rows of the set, a filtered endpoint gets no hard deletes of it (soft deletes are checked in the database as usual).

**A filter never reveals more than the owner may read.** It is read as the endpoint's owner, with his permissions, row filters and data filters, in his tenant: a row he cannot read never passes. A rule on a property he may not see (`HideUnless`) is refused when saving and lets nothing through should he lose the permission later; the filter editor does not offer such properties. A filter that no longer fits the model lets nothing through, like a broken data filter.

`WebhookOptions.Filters` (default `true`) and its setting switch filters off: the editor disappears and filters can no longer be added or changed. Stored filters keep applying, so switching off never gives an endpoint more than before; a change of an endpoint without `filters` keeps them.

```http
POST /api/v1/webhooks
{ "url": "https://erp.example.com/hooks", "events": ["products.*"],
  "filters": { "Products": "{\"kind\":\"group\",\"logic\":\"And\",\"children\":[{\"kind\":\"rule\",\"field\":\"Rate\",\"operator\":\"GreaterThan\",\"value\":\"4\"}]}" },
  "filterMode": "StartsToMatch" }
```

![The tab Filters: the match mode as two cards, only when a row starts to match chosen, Rate at least 100 and Barcode or Description empty, with the filter as text](../assets/screenshots/webhooks-dialog-filters-light.webp){ .shot loading=lazy }

## System events

Users, groups, roles and tenants send events by default, also without `AddAllEntities()`:

| Event types | Data |
|---|---|
| `users.created`, `users.updated`, `users.deleted` | the user as the `Users` set returns it |
| `groups.created`, `groups.updated`, `groups.deleted` | the group as the `Groups` set returns it (without its members) |
| `roles.created`, `roles.updated`, `roles.deleted` | the role as the `Roles` set returns it |
| `tenants.created`, `tenants.updated`, `tenants.deleted` | the tenant; for endpoints of the system tenant only |
| `groups.member_added`, `groups.member_removed` | `{"group": {...}, "user": {...}}` |
| `users.role_added`, `users.role_removed` (a role given to or taken from the user himself) | `{"user": {...}, "role": {...}}` |
| `groups.role_added`, `groups.role_removed` | `{"group": {...}, "role": {...}}` |

```json
{"id":"0199…","type":"groups.member_added","time":"2026-12-08T09:30:00+00:00","tenant":"0199…",
 "data":{"group":{"id":"0199…","name":"Sales","parentId":null,"code":null,"isDefault":false,…},
         "user":{"id":"0199…","userName":"lisa@acme.test","email":"lisa@acme.test","firstName":"Lisa","isActive":true,"lockoutEnd":null,…}}}
```

- **No secrets leave.** The data is the columns of the set as for every entity event, without what the set hides: password hash, password history, security stamp, concurrency stamp, the kept session and the normalized names. Authenticator keys, recovery codes and tokens live in tables of their own and are never read.
- **Read as the owner.** `users.*` needs `Users.View`, `groups.*` `Groups.View`, `roles.*` `Roles.View`, and a member or role event the permissions of both sets; the rows go through the owner's row filters, so an administrator of a group subtree only hears of the users and groups he reaches. The event picker offers only the system events the user may receive.
- **Tenants are the host's.** The `Tenants` set (features module, `Features.Tenants`) is read in the system tenant only. Their events go to the endpoints of the system tenant, whoever saved the tenant; no other tenant is offered them or gets them.
- **Per tenant.** Events of users, groups and roles go only to endpoints of the tenant they belong to, and are read there through the tenant's filters: a tenant never hears of another tenant's users.
- An update that changes nothing the event shows (a security stamp renewed at sign-in, only the audit columns, a sign-in or a failed one: `lastLoginAt`, `accessFailedCount`) is no event. A user locked, unlocked or deactivated is `users.updated`.
- A member or role event needs both rows: when a user or group is deleted together with its memberships, only `users.deleted` or `groups.deleted` goes out.
- Filters work on these sets as on others; member and role events pass the filter of their first set (the group of `groups.member_added`) in its current state.

Switching them off:

```csharp
context.Services.AddCoworkeeWebhooks(webhooks =>
{
    webhooks.AddAllEntities()
        .Exclude<User>();          // no users.*, no member events and no roles given to users; groups, roles and tenants stay
    // webhooks.SystemEntities = false;  // none of them
});
```

`SystemEntities` is also a key of `Coworkee:Webhooks` (`"SystemEntities": false`). Endpoints that want every event (`*`) get the system events too.

![The tab Events: the app's entities, below them under System groups, roles, tenants and users with readable names such as Member added to group and Role given to user](../assets/screenshots/webhooks-dialog-system-events-light.webp){ .shot loading=lazy }

## The admin page

*Administration → System → Webhooks* (`/cw/admin/webhooks`, permission `Webhooks.Manage`) lists the endpoints with their state and the latest deliveries.

**Who sees which endpoints.** `Webhooks.Manage` is for one's own endpoints: the list, the deliveries, the secret, test events, redeliveries, changing and deleting cover only the endpoints the user created. Someone else's endpoint is not found (404), its deliveries are not listed. So a user who may read only his group's rows can be given `Webhooks.Manage`: his endpoints receive only those rows, and he never sees what another endpoint was sent. `Webhooks.ManageAll` (implies `Webhooks.Manage`, the tenant's administrators hold it through the admin role) covers every endpoint of the tenant; the list then has the column *Owner*.

![The same page for Grace, who holds only Webhooks.Manage: her own endpoint, no owner column, no settings](../assets/screenshots/webhooks-own-endpoints-light.webp){ .shot loading=lazy }

The page:

- **Add endpoint** and the pencil open the endpoint dialog with its tabs:
    - *Endpoint*: address, description (at most 500 characters) and *Active*.
    - *Events*: *Every event* (`*`), or the events grouped by entity under the set's title ([its display name, else its name in words](pdf.md#values-and-names), `WebhookEventTypeDto.SetTitle`) with a search, a box for all events of an entity (saved as `products.*`, so later actions come along) and chips for created, updated and deleted; watched sets carry the mark *watched*. Below them, under *System*, users, groups, roles and tenants with readable names (*User created*, *Member added to group*, *Role given to user*). Domain events (`workflow.transitioned`) and the app's own events have groups of their own.
    - *Filters* (while filters are on): the match mode and a filter per chosen entity, see [Filters](#filters).
    - *Secret* (saved endpoints): *Show secret* and *Rotate secret*.
    - *Test* (saved endpoints): sends `webhook.test` and shows the status, the duration, the request (signature masked) and the answer of the first attempt.
    - *How to verify*: the three headers, why every delivery has another signature, and the samples below.

    The signing secret of a new endpoint is generated and shown once; *Show secret* shows it again later.
- **Rotate secret** creates a new secret and shows it once. For `SecretGracePeriod` (24 hours) every delivery carries two signatures, one with the new and one with the old secret, so the receiver can switch without losing a delivery; the list shows until when.
- **Send test event** queues a `webhook.test` delivery to the endpoint, even when it is switched off.
- **Deliveries** shows time, event, endpoint, status with the HTTP code and the attempts; a row opens the request and the response of the last attempt. **Redeliver** sends the same body again as a new delivery.
- **Settings** (with `WithAdminUI()`, for holders of `Settings.Manage` in the system tenant), see [Settings](#settings).

The list of endpoints updates live when someone else changes one.

The secret, the request and response bodies and the endpoints stay out of the AI tools and the MCP server. While someone is signed in as another user, adding and changing endpoints is refused (`auth.impersonating`).

The [personal data export](../security/privacy.md) has a section `webhooks` with the endpoints the user created. Erasing the user keeps them, switched off and owned by the erased-user placeholder, since deliveries were shaped by his permissions; saving such an endpoint again makes the administrator its owner and switches it back on.

![The tab Events: entities with created, updated and deleted chips, the domain events in their own group](../assets/screenshots/webhooks-dialog-events-light.webp){ .shot loading=lazy }

![The tab Test: HTTP 200 from the capture listener of Midway, the request with the masked signature and the answer](../assets/screenshots/webhooks-dialog-test-light.webp){ .shot loading=lazy }

![Deliveries with an opened request: headers, masked signature and the body of products.created, dark (Midnight)](../assets/screenshots/webhooks-delivery-dark.webp){ .shot loading=lazy }

## Delivery

Deliveries leave through the outbox and the background jobs, so a crash between saving and sending loses nothing. Each attempt waits at most `Timeout` for an answer; any 2xx counts as delivered. Redirects are not followed.

A failed attempt is retried with exponential backoff: 30 s, 1 min, 2 min, 4 min, 8 min (doubling from `FirstRetryDelay`, capped at `MaxRetryDelay`), `MaxAttempts` (six) attempts in all. When a delivery has failed for good, the endpoint counts it; after `DisableAfterFailures` failed deliveries in a row the endpoint is switched off, and its owner and the holders of the tenant's administrator role get the notification `webhooks.disabled` (with `Coworkee.Notifications` in the app; without it the switch-off is only logged). A successful delivery resets the count; switching the endpoint on again does too.

The log keeps the request with its headers (the signature masked as `v1,***`) and the answer, both cut after `LogBodyLimit` characters, for `LogRetentionDays` days: the job `coworkee-webhooks-log-cleanup` (daily at 03:17) deletes older deliveries, `0` keeps them. With the [Retention](retention.md) module that job does nothing and the setting `Retention.webhook-deliveries.Days` decides (default `LogRetentionDays`); the admin page *Retention* changes it or deletes at once.

## Protection against SSRF

Endpoints may not reach into your own network:

- only `https` and port 443, more ports through `AllowedPorts`;
- no user name or password in the address;
- the host name is resolved when sending and the connection goes only to public addresses, so loopback, private (10/8, 172.16/12, 192.168/16, fc00::/7), link-local (169.254/16 with the cloud metadata services, fe80::/10), carrier-grade NAT, multicast and reserved ranges are refused, also behind IPv4-mapped, NAT64 and 6to4 addresses; a DNS answer cannot change between check and connect;
- addresses that are loopback or private literally are already refused when saving;
- while the services send through [Midway](../hosting/midway.md) (setting *Route outgoing requests through Midway*), the destination is checked as above and the connection goes to exactly Midway's forward proxy, nowhere else.

## Configuration

`Coworkee:Webhooks` in the appsettings or the environment:

| Key | Default | |
|---|---|---|
| `RequireHttps` | `true` | `false` only for local tests |
| `AllowPrivateNetworks` | `false` | lets endpoints reach loopback and private networks, for tests and closed networks |
| `AllowedPorts` | `[]` | ports besides 443 (and 80 without `RequireHttps`) |
| `Timeout` | `00:00:10` | per attempt |
| `MaxAttempts` | `6` | attempts per delivery, the first included |
| `FirstRetryDelay`, `MaxRetryDelay` | `00:00:30`, `06:00:00` | backoff |
| `DisableAfterFailures` | `5` | failed deliveries in a row before the endpoint is switched off |
| `LogBodyLimit` | `4096` | characters of request and response in the log |
| `LogRetentionDays` | `30` | a daily job deletes older deliveries (`0` keeps them); with [Retention](retention.md) the default of `Retention.webhook-deliveries.Days` |
| `SecretGracePeriod` | `24:00:00` | how long the old secret signs next to the new one after *Rotate secret* |
| `DomainEvents` | `{ "WorkflowTransitioned": "workflow.transitioned", "AlertRaised": "alert.raised", "AlertCleared": "alert.cleared" }` | domain events of other modules that become webhook events |
| `Filters` | `true` | endpoints may add and change filters; off, stored filters keep applying |
| `SystemEntities` | `true` | users, groups, roles and tenants send events, see [System events](#system-events); `Exclude<User>()` leaves out one of them |
| `TrustedUrls` | `[]` | addresses of the system's own tools: an endpoint below one of them (same scheme, host and port, path below) skips the https, port and private network rules and is sent with the private client. The app host puts its n8n's webhook address there in a local run only (never in a deployment), and with [Midway](../hosting/midway.md) the address of its capture listener (`Coworkee:Midway:CaptureUrl`, added by the webhooks module itself, also in a deployment); it applies to that address in every organisation |
| `Provisioned:{name}` | | endpoints the migrations keep in the system organisation: `Url`, `Events`, `Secret`, `Owner` (a user name there; the events carry what it may read), `Description` (default `{name} (provisioned)`). Found again by the description or the address without its port and updated, duplicates removed; switched off by an admin they stay off. `SendWebhooksToN8n` of the app host sets them |

Tests that send to a local receiver set `RequireHttps=false`, `AllowPrivateNetworks=true` and the receiver's port in `AllowedPorts`.

## Testing with Midway

With [Midway](../hosting/midway.md) in the app host (`options.UseMidway()`), the endpoint dialog offers its capture listener under the address field: **Send to Midway** fills in `{capture listener}/webhooks`. The listener answers every delivery with `200 {"ok":true}` and Midway shows it with headers, signature and body, without a receiver of your own; Midway's rules make it slow or fail to try the retries. Only exactly that address of Midway is let through the network protection (see `TrustedUrls`); its API and forward proxy are not.

To see deliveries to the real receivers as well, switch *Route outgoing requests through Midway* on: every delivery then shows up in Midway on its way out, HTTPS included, and the delivery log of the webhook page stays as it is.

![A new endpoint: Send to Midway under the address field](../assets/screenshots/webhooks-dialog-midway-light.webp){ .shot loading=lazy }

## Settings

`WithAdminUI()` adds the settings group `Webhooks` and the tab *Settings* on the webhook page. Every value above is a global setting there (`WebhookSettingNames`), in sections *Network protection*, *Delivery*, *Log and secrets* and *Filters*; times are seconds and ports a list like `8443, 50000-60000`. The values in code and in `Coworkee:Webhooks` are the defaults: a setting only stores what differs, and *Reset to default* (per setting or for all) removes it. Changes are audited like every setting.

A saved setting applies at once on every instance: the webhook code reads the options per request, job and relay through the settings cache, which a save clears on every instance (with Redis immediately, without it within a minute). Open settings pages of other administrators reload. Deliveries check the address against the values that apply at that moment, so turning `RequireHttps` on stops deliveries to saved `http` endpoints.

The network protection (`RequireHttps`, `AllowPrivateNetworks`, `AllowedPorts`) can be changed too; its section warns about it, and a banner stays while one of them is weaker than the safe value. `DomainEvents` and the events and entities of the code are no settings. `LogRetentionDays` is the default of `Retention.webhook-deliveries.Days` only as configured in code.

![The tab Settings: network protection with its warning, delivery, log and secrets, filters, dark](../assets/screenshots/webhooks-settings-dark.webp){ .shot loading=lazy }

## Verifying the signature

The signature follows the [Standard Webhooks](https://www.standardwebhooks.com/) spec, so its libraries for many languages work as they are. **Every delivery has a different signature**, even two deliveries of the same event: the signed content includes the event id and the timestamp of the attempt, so a retry or a redelivery is signed anew. Compute the signature per request and never compare it with one you saw before. The tab *How to verify* of the endpoint dialog shows the same samples. The signed content is `{webhook-id}.{webhook-timestamp}.{raw body}`, the key is the base64 part of the `whsec_…` secret, the algorithm HMAC-SHA256, and the header holds `v1,{base64 signature}` (several separated by spaces while a secret changes). Check the **raw** body before you parse it, compare in constant time and reject old timestamps (five minutes is common).

=== "C#"

    With the package, `WebhookSignature.Verify` does it all:

    ```csharp
    app.MapPost("/hooks/coworkee", async (HttpRequest request, IConfiguration configuration) =>
    {
        using var reader = new StreamReader(request.Body);
        var body = await reader.ReadToEndAsync();
        var headers = request.Headers;
        var valid = WebhookSignature.Verify(configuration["Coworkee:WebhookSecret"]!, headers["webhook-id"]!, headers["webhook-timestamp"]!, body,
            headers["webhook-signature"]!, DateTimeOffset.UtcNow, TimeSpan.FromMinutes(5));
        return valid ? Results.Ok() : Results.Unauthorized();
    });
    ```

    Without it:

    ```csharp
    static bool Verify(string secret, string id, string timestamp, string body, string signatures)
    {
        if (!long.TryParse(timestamp, out var seconds) || Math.Abs(DateTimeOffset.UtcNow.ToUnixTimeSeconds() - seconds) > 300)
        {
            return false;
        }

        var key = secret.StartsWith("whsec_") ? Convert.FromBase64String(secret[6..]) : Encoding.UTF8.GetBytes(secret);
        var expected = Encoding.ASCII.GetBytes("v1," + Convert.ToBase64String(HMACSHA256.HashData(key, Encoding.UTF8.GetBytes($"{id}.{timestamp}.{body}"))));
        return signatures.Split(' ').Any(s => CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(s), expected));
    }
    ```

=== "Node"

    ```js
    import crypto from 'node:crypto';
    import express from 'express';

    function verify(secret, headers, rawBody, toleranceSeconds = 300) {
      const id = headers['webhook-id'], timestamp = headers['webhook-timestamp'], signatures = headers['webhook-signature'] ?? '';
      if (Math.abs(Date.now() / 1000 - Number(timestamp)) > toleranceSeconds) return false;
      const key = secret.startsWith('whsec_') ? Buffer.from(secret.slice(6), 'base64') : Buffer.from(secret);
      const expected = Buffer.from('v1,' + crypto.createHmac('sha256', key).update(`${id}.${timestamp}.`).update(rawBody).digest('base64'));
      return signatures.split(' ').some(s => s.length === expected.length && crypto.timingSafeEqual(Buffer.from(s), expected));
    }

    const app = express();
    app.post('/hooks/coworkee', express.raw({ type: 'application/json' }), (req, res) => {
      if (!verify(process.env.COWORKEE_WEBHOOK_SECRET, req.headers, req.body)) return res.sendStatus(401);
      const event = JSON.parse(req.body);
      console.log(event.type, event.data);
      res.sendStatus(204);
    });
    ```

=== "Python"

    ```python
    import base64, hashlib, hmac, os, time
    from flask import Flask, request, abort

    SECRET = os.environ["COWORKEE_WEBHOOK_SECRET"]

    def verify(secret: str, headers, body: bytes, tolerance: int = 300) -> bool:
        msg_id, timestamp = headers["webhook-id"], headers["webhook-timestamp"]
        if abs(time.time() - int(timestamp)) > tolerance:
            return False
        key = base64.b64decode(secret[6:]) if secret.startswith("whsec_") else secret.encode()
        digest = hmac.new(key, f"{msg_id}.{timestamp}.".encode() + body, hashlib.sha256).digest()
        expected = "v1," + base64.b64encode(digest).decode()
        return any(hmac.compare_digest(expected, s) for s in headers.get("webhook-signature", "").split())

    app = Flask(__name__)

    @app.post("/hooks/coworkee")
    def coworkee():
        if not verify(SECRET, request.headers, request.get_data()):
            abort(401)
        event = request.get_json()
        print(event["type"], event["data"])
        return "", 204
    ```

## n8n and Zapier

**n8n next to the app**: `options.UseN8n()` runs n8n in the app host, signed in through the auth server, with the app's API key as credential; `options.SendWebhooksToN8n("orders", "order.shipped")` adds, while the app host runs, an endpoint to n8n's webhook `/webhook/orders` whose secret n8n reads as `$env.APP_WEBHOOK_SECRET`, and the template's sample workflow verifies and handles `products.created` end to end. See [n8n](../hosting/n8n.md).

**n8n elsewhere**: add a *Webhook* node with the method `POST` and switch on *Raw Body* in its options. Enter its production URL as the endpoint's address (n8n must be reachable over https). A *Code* node verifies the signature before the workflow goes on; allow the module with `NODE_FUNCTION_ALLOW_BUILTIN=crypto` (the app host's n8n has it):

```js
const crypto = require('crypto');
const secret = $env.COWORKEE_WEBHOOK_SECRET;
const headers = $input.first().json.headers;
const body = (await this.helpers.getBinaryDataBuffer(0, 'data')).toString('utf8');
const key = Buffer.from(secret.slice(6), 'base64');
const expected = 'v1,' + crypto.createHmac('sha256', key).update(`${headers['webhook-id']}.${headers['webhook-timestamp']}.${body}`).digest('base64');
if (!headers['webhook-signature'].split(' ').includes(expected)) throw new Error('Invalid signature');
return [{ json: JSON.parse(body) }];
```

An *IF* node on `{{$json.type}}` then sends `products.created` one way and `order.shipped` another.

**Zapier**: use the trigger *Webhooks by Zapier → Catch Raw Hook* and enter its URL as the address. Raw hooks keep the body as it was sent and pass the headers along. Add *Code by Zapier → Run JavaScript*, map the raw body and the three `webhook-*` headers into its input data, and verify there as in the Node example; throw when the signature does not match, so the Zap stops. Then parse the body and use `type` and `data` in the following steps. With *Send test event* on the admin page you get a first sample into the Zap editor.

## Endpoints

| Endpoint | |
|---|---|
| `GET /api/v1/webhooks` | endpoints of the tenant |
| `POST /api/v1/webhooks` | add with `{ "url", "events", "description", "isActive", "secret"?, "filters"?, "filterMode"? }`, answers with the secret |
| `PUT/DELETE /api/v1/webhooks/{id}` | change (a `secret` replaces it at once, without grace period; without `filters` the stored filters stay, `{}` removes them) / delete with its deliveries |
| `GET /api/v1/webhooks/{id}/secret` | the signing secret |
| `POST /api/v1/webhooks/{id}/rotate-secret` | a new secret, answered once; the old one signs next to it for `SecretGracePeriod` (`previousSecretUntil` in the list) |
| `POST /api/v1/webhooks/{id}/test` | queue a test event, answers with the id of its delivery |
| `GET /api/v1/webhooks/event-types` | known event types with `kind` (`Entity`, `App`, `Domain`), `entitySet`, `action` and `watched` |
| `GET /api/v1/webhooks/info` | `{ "filters", "settings", "midwayCaptureUrl", "allEndpoints" }`: filters allowed, settings offered, Midway's capture address, the caller sees every endpoint |
| `GET /api/v1/webhooks/fields/{entitySet}?path=` | the properties a filter on the set may name, without those the caller may not read |
| `GET /api/v1/webhooks/deliveries?subscriptionId=&take=` | the latest deliveries (`take` 1 to 200, default 50) |
| `GET /api/v1/webhooks/deliveries/{id}` | one delivery (the endpoint dialog follows the test delivery with it) |
| `POST /api/v1/webhooks/deliveries/{id}/redeliver` | send a delivery again |

All of them need `Webhooks.Manage` and reach only the caller's own endpoints and their deliveries; with `Webhooks.ManageAll` every endpoint of the tenant (the list then carries `ownerId` and `owner`). An own `secret` is a `whsec_…` secret or at least 16 characters.
