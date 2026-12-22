# API keys

Personal API keys let scripts and AI clients work with the app as their user; [publishable keys](#publishable-keys) let pages of other sites show its web components. Personal keys reach the REST endpoints, OData, the realtime hub and the [MCP server](../modules/mcp.md). A key acts with at most the permissions of its user, and only with those it was given.

## Creating a key

Users with `ApiKeys.Create` open *My profile › API keys* (`/profile/api-keys`) and create a key with

- a name and an optional description, e.g. *Claude Desktop on my laptop*,
- an expiry of 7 to 365 days (the API accepts at most 366),
- the permissions of the key, picked from what the user may do right now: with an active role chosen in the app, only that role's permissions. Other permissions are not offered, and the API refuses them (`403 api_keys.scopes`),
- optionally the groups the key is [restricted to](#restricted-to-groups).

A user has at most 20 keys that are neither revoked nor expired (`Coworkee:ApiKeys:MaxActivePerUser`, `409 api_keys.limit` beyond), and creating keys is rate limited (policy `apiKeys`, 10 per minute and user). Someone signed in as another user ([Log in as](../features/identity.md#log-in-as-another-user)) cannot create, change, revoke or delete keys for him (`403 auth.impersonating`).

The key is shown once: `cwk_` and 64 hex characters (256 random bits). The server stores only its SHA-256 hash and compares hashes in fixed time; the first 10 characters stay visible so people can tell their keys apart. A lost key cannot be shown again: revoke it and create a new one.

The page uses these endpoints; all need `ApiKeys.Create`:

```http
GET  /api/v1/identity/api-keys                → [ApiKeyDto]  own keys
GET  /api/v1/identity/api-keys/scopes?kind=Personal|Publishable  → [PermissionGroupDto]  what a new key may get
POST /api/v1/identity/api-keys                { name, description, expiresAt, scopes, kind, origins, allowedIpRanges, groupIds } → { key, secret }
PUT  /api/v1/identity/api-keys/{id}           { scopes, groupIds } → ApiKeyDto   change an active key of your own
POST /api/v1/identity/api-keys/{id}/revoke
DELETE /api/v1/identity/api-keys/{id}         delete a revoked key
```

## Changing and deleting a key

*Edit* on an active key of your own opens the dialog with its permissions and groups: change them and save. The next request with the key has the new ones; its secret, name and expiry stay. The same rule as on creating holds: only permissions you have right now (`403 api_keys.scopes`) and only groups you reach (`403 api_keys.groups`). A revoked or expired key cannot be changed (`409 api_keys.inactive`), keys of others are not found (`404`), and a key cannot change keys.

A revoked key can be deleted for good: *Delete* (after a question) on your page, or on the administration page for the keys of the tenant (`ApiKeys.Manage`). An active key is revoked first (`409 api_keys.active`). The audit trail keeps the key's creation, changes, revocation and deletion.

## Restricted to groups

A key can be restricted to [groups](../features/identity.md#group-tree-and-scope) (organisations, branches, teams; at most 100): requests with it see the data of those groups only, as if the user had selected exactly them in the group picker, and the picker cannot widen it. Without groups the key reaches every group its user reaches. The dialog offers the groups you reach; an administrator who may see every group (`Identity.Groups.ScopeAll`) can restrict a key to any group of the tenant. Groups of another tenant, or ones you do not reach, are refused (`403 api_keys.groups`).

The restriction narrows the group scope (`IGroupScope.AccessibleAsync`, `SelectedAsync`, `ActiveAsync`) and is a fixed selection also for users whose lists show all records while nothing is selected; an empty or foreign selection under it (a job's saved selection, `GroupScope.Selection`) is its groups, never all. It never widens: a group the user leaves drops out of the key, and a key whose user reaches none of its groups any more, or whose groups were all deleted, is refused (`401`).

What would otherwise widen a view follows it too: `Identity.Groups.ScopeAll` and group row sources that see all do not skip the group data filters of its groups, administration (users, groups, their data filters) reaches its groups and their sub-groups only, also for an administrator and whether or not group-scoped administration is on, the group picker lists its groups, the chat lists the chats of its groups only, and a restricted key cannot start an impersonation (`403`). Code of your own that checks `Identity.Groups.ScopeAll` or widens a view on its own checks `IGroupScope.RestrictionAsync` first. The restriction belongs to the key's user: code that acts as another user inside the request (notifications, fan-out) gets that user's groups. Memberships (rate limits) stay those of the user.

The restriction is for API keys only: OAuth tokens (the BFF, MCP clients such as ChatGPT and Claude) carry no group restriction and reach what their user reaches.

![Changing the permissions and groups of a key](../assets/screenshots/api-key-edit-light.png){ .shot }

![Groups to restrict a key to, from the group tree](../assets/screenshots/api-key-groups-picker-light.png){ .shot }

![Keys with their groups: edit active ones, delete revoked ones](../assets/screenshots/api-keys-groups-light.png){ .shot }

![New API key with permissions picked from your own](../assets/screenshots/mcp-api-key-dialog-light.png){ .shot }

![The key is shown once, with the MCP setup](../assets/screenshots/mcp-api-keys-light.png){ .shot }

## Using a key

```bash
curl -H "Authorization: Bearer cwk_..." https://api.myapp.example/api/v1/identity/permissions/me
curl -H "X-Api-Key: cwk_..." https://api.myapp.example/odata/Products?$top=5
```

Both headers work against the API host and through the web host; an empty `X-Api-Key` header is ignored. The web host forwards a request with a key (`/api`, `/odata`, `/openapi`, the API docs) without the browser session and needs no CSRF header for it: it acts as the key alone, also in a browser that is signed in. So scripts and the SDKs of the [developer portal](../web/developer-portal.md) call the app's own address; the MCP server is reachable under both addresses.

### In the API docs

Swagger UI, Scalar and Redoc list the scheme *ApiKey* (header `X-Api-Key`) next to the bearer token. Signed in, requests you try out run with your session and need nothing. Where an administrator made the docs public (setting `Developer.PortalAccess`), visitors who are not signed in enter a key under *Authorize* (Swagger UI) or *Authentication* (Scalar); the web host never sends anyone's session for them. Enter only keys with the permissions you mean to try out, and revoke a key that was typed on a shared machine.

`AddCoworkeeApiAuthentication` sets the keys up in the API host. Hosts with their own authentication, and tests, add them with `services.AddCoworkeeApiKeys()`: requests with a key go to the key handler, all others keep the default scheme.

## What a key may do

The key's effective permissions are its permissions (with the permissions they imply) intersected with the **current** permissions of its user, evaluated on every request. When an administrator takes a role away from the user, the key loses it too. The key stops working at once when

- it is revoked or expired,
- its user is deactivated or locked out, or the tenant is deactivated,
- its user loses `ApiKeys.Create`.

A key is never created with more than the creating session has at that moment, active role included. Later, keys ignore the active role the user picks in the app and work within all roles of the user: a key is made for a purpose, its permissions are already the narrowing, and a key that changed with every role switch in the browser would break the scripts using it. Its limits also hold inside code that acts for the caller in its own user scope.

Keys cannot create or revoke keys, also not with `ApiKeys.Create` among their permissions: for that the user signs in to the app. The requests for keys are never AI tools, so a key's secret never reaches a model.

## Overview and audit

The list shows when and from which IP address each key was last used (updated at most once a minute) and the groups a key is restricted to. Creating, changing, revoking and deleting keys is recorded in the audit trail; the hash of the secret never is. MCP tool calls record the key in the AI tool call audit. Rate limits count calls with a key per key, so each key has a budget of its own (see [Rate limiting](rate-limiting.md#partitions-and-algorithms)).

Administrators with `ApiKeys.Manage` (which includes `ApiKeys.Create`) see the keys of all users of their tenant under *Administration › Identity › API keys* (`/cw/admin/api-keys`, the OData set `ApiKeys` without the hash): owner, permissions, created, expiry, last use and status, with search, filters, export and live updates, revoke them and delete revoked ones. Keys of other tenants stay invisible.

The personal data export of a user contains the user's keys in the section `apiKeys` (name, prefix, permissions, dates, last address), without secrets; deleting the account deletes them.

![All keys of the tenant for administrators](../assets/screenshots/mcp-admin-api-keys-dark.png){ .shot }

## Publishable keys

A **publishable key** is meant for a page that embeds the app's [web components](../web/web-components.md): it sits in the page's `data-key` for every visitor to read, so it is limited by design.

- It starts with `pk_` and 64 hex characters, and works only from the sites listed under **Origins** (1 to 20, `https://shop.example.com`, normalized: lower case, no default port, no path). The request's `Origin` header must be one of them, else the origin of its `Referer`; the API's own address passes too. A request without either is refused.
- It carries **the app's view permissions only**: the `.View` permissions outside the library's permission groups (`Coworkee:ApiKeys:PublishableDeniedGroups`, by default every group of the library: `Identity`, `ApiKeys`, `Settings`, `Audit`, `Backups`, `Features`, `RateLimits`, `Retention`, `Jobs`, `Ai`, `Mail`, `Files`, `Alerts`, `ApiDocs`, `Chat`, `Cms`, `DataFilters`, `DataTransfer`, `DynamicEntities`, `Elsa`, `ExternalApis`, `Extraction`, `Localization`, `Notifications`, `Pdf`, `PdfTools`, `Realtime`, `Reports`, `Social`, `Texts`, `Themes`, `Webhooks`, `Workflows`, because each holds administration or personal data, such as `Files.Registrations.View`, the registration documents of all users), plus what `Coworkee:ApiKeys:PublishableScopes` names: an app opts a library permission back in there by name (`"PublishableScopes": ["Reports.View"]`). The dialog offers only those (`GET …/scopes?kind=Publishable`), and the API refuses others. The rule is checked when the key is created and again on every request: a scope the rule refuses now (an app moved a permission into a denied group, or a group was added to the list) stops counting at once, also for keys created before. Besides that, as for every key, its permissions meet the current permissions of its owner on each request. Groups configured in `Coworkee:ApiKeys:PublishableDeniedGroups` are added to the default list, so configuration can only deny more; an app that wants a group back removes it in code (`services.PostConfigure<ApiKeyOptions>(o => o.PublishableDeniedGroups.Remove("Mail"))`).
- It works on the **app's endpoints** (also requests mapped from their `[Get]`/`[Post]`/...), the library's **OData sets**, the endpoints of the web components and `GET /api/v1/identity/permissions/me`. The library's other endpoints answer `401` (*This key does not work here.*): chats, files, search, notifications and the rest act on the owner's own data without a permission. The dispatcher sends a request of such a key only when it carries `[RequiresPermission]` (or is a resource request) or `[NoPermissionRequired]`; any other request answers `403` (`auth.publishable_key`), application service methods without `[RequiresPermission]` too. The rule is for what the key sends: requests a handler sends in turn and `ISystemDispatcher` work pass. On the realtime hub it follows only rows (`type:` and `entity:` topics, checked against its scopes), never its owner's own messages or the tenant's events, and its connection does not show the owner online.
- Creating one needs `ApiKeys.CreatePublishable` (it includes `ApiKeys.Create`); the dialog shows the switch *Personal / Publishable* only with it. A key loses its effect when its owner loses that permission.
- Its secret stays readable for its owner: the list has a copy button, because the key is public anyway. Personal keys stay hash-only.
- Like every key it cannot create or revoke keys. Requests carry the claim `coworkee:api_key_kind` (`Publishable`), and `ICurrentUser.IsPublishableKey` tells code that the caller is a page, not a person (the permission check keeps such a key alive with `ApiKeys.CreatePublishable` of its owner, not `ApiKeys.Create`). Own `ICurrentUser` implementations behind publishable keys override it.

The site check compares scheme, host and port of the browser's origin with the list, and with the API's own address (a page on another port of the API's host is another site). Behind a proxy the API must see the forwarded scheme, host and port: from a trusted proxy it reads `X-Forwarded-Proto`, `X-Forwarded-Host` and the port of that host, else `X-Forwarded-Port`, else the default port of the scheme (see [IP and domain restrictions](ip-and-domain-restrictions.md#the-client-address-behind-proxies)). An internationalised domain is listed in its ASCII form (`xn--…`).

!!! warning "What a publishable key reaches runs as its owner"
    The key is public, and its origin check stops browsers only. Every endpoint it reaches runs as the key's owner, for anyone. The dispatcher's checks guard requests; nothing guards code that skips them. Audit what your app exposes:

    - endpoints that do not dispatch a request (a raw `MapGet` that reads `ICurrentUser` or the `DbContext`), MVC actions, and assemblies of other libraries that map endpoints (OData's `$metadata`, `MapOpenApi` in Development);
    - handlers that hand back the result of an inner request without a permission: the inner request passes, as it is not the key's own.

    Guard such endpoints with a permission (`RequireAuthorization` with a permission policy, `IPermissionChecker`) or refuse `ICurrentUser.IsPublishableKey`. Middleware that answers without an endpoint never sees the key's owner: there the key counts as no sign-in.

![The API keys of the profile with a publishable key, its sites and allowed IP ranges, dark](../assets/screenshots/web-components-keys-dark.webp){ .shot loading=lazy }

## Allowed IP ranges

Every key, personal or publishable, can name **Allowed IP ranges**: one address or CIDR range per line (`203.0.113.0/24`, `2001:db8::/32`), at most 50. From any other address the key answers `401` (*This key is not allowed from this address.*); an empty list allows every address. The client address is found behind trusted proxies, and an entry that does not read admits nobody. See [IP and domain restrictions](ip-and-domain-restrictions.md).

![The key dialog with the kind Publishable, the sites and the allowed IP ranges, light](../assets/screenshots/web-components-keys-light.webp){ .shot loading=lazy }

## Keys for the tools of the system

The app host can hand a tool of the system a key, for example its [n8n](../hosting/n8n.md): `Coworkee:ApiKeys:Provisioned:{name}` with `Secret` (`cwk_` and at least 32 more characters, a generated secret of the app host; on the migrations only), `ServiceUser` (default `{name}@service.invalid`), `Permissions`, optional `Scopes` (permission names the key is narrowed to besides) and `Description`. On every run the migrations keep a **service user** of the system organisation with that user name (no password, so nobody signs in as it), grant it exactly `Permissions` and `ApiKeys.Create`, without which no key of a user works (direct grants, others removed; keys never create keys), and keep a key named `{name}` of it with this secret, narrowed to `Scopes` or else to `Permissions`: only the hash is stored, a new secret replaces the old one, and a key revoked on the admin page stays revoked until the secret changes. Keys of other users stay untouched, also one a person named the same; a user name taken in another organisation stops the key with a warning. The running app (every host with the identity module and `ServiceUser` configured, no secret needed) renews keys that expire within a month, twice a day, so a deployment that is not redeployed keeps its key.

```json
{
  "Coworkee": {
    "ApiKeys": {
      "Provisioned": {
        "n8n": { "Secret": "cwk_…", "ServiceUser": "n8n@service.invalid", "Permissions": [ "Catalog.Products.View" ], "Description": "n8n of the app host" }
      }
    }
  }
}
```

`options.UseN8n()` sets this up for n8n with the permissions of `options.WithN8nPermissions(...)` and hands n8n the same secret as a Header Auth credential.
