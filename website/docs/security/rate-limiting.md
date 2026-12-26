# Rate limiting

Coworkee limits how many requests a caller may send. A limit applies per route, per [policy](#built-in-rules) or to all routes, in a fixed or sliding window, and is counted per caller or per IP address. Administrators of the system tenant change the limits at runtime on the page *Rate limits*. There they can also give chosen roles and groups more, and see for every route of the API what applies to whom. The rules are stored in the database and apply on every instance within seconds. With Redis all instances share one budget per caller.

![The page Rate limits: the rules for all routes and policies, the search over the routes and the routes of the products with their limits, a raise for partners in green](../assets/screenshots/rate-limits-light.webp){ .shot loading=lazy }

## How a request is limited

A **rule** has a target, a limit (requests per window), a window from one second to one day, an algorithm, a partition, optionally an audience, a switch and a note.

| Target | Applies to |
|---|---|
| *All API routes* | every request, on top of the route's own limit; not the SignalR hubs (long polling sends a request per message) |
| *Policy* | the endpoints of a named policy, `RequireCoworkeeRateLimit("ai")` |
| *Route* | one route pattern as the route list shows it (`/api/v1/products/{id:guid}`), one method or all; a slash at the end does not matter |

Up to two **limits** apply to a request: the limit for all routes, and the limit of its route or its policy. They are counted separately, and a request must pass both. A route that allows 120 per minute still stops a caller who used up the 1,000 per minute for all routes.

Within a limit, the caller gets **the most generous rule that applies to them**:

- A rule without audience is the **baseline**: it applies to everyone.
- A rule with an **audience** (roles, groups) applies to users who have one of the roles or are in one of the groups or their sub-groups. It can only **raise** a baseline. The editor and the API refuse an audience rule whose target has no baseline (for all routes, the policy, or the route or its policy). If the baseline is removed or disabled later, the page flags the audience rule.
- **Anonymous callers** get the baseline only.
- A route rule without audience **replaces** the baseline of the route's policy; the policy's audience rules still apply to the route.

Audiences are **roles and groups of the system tenant**. Role and group ids belong to one tenant, but the rules apply to the whole installation. In a multi-tenant app a rule for the role *Partners* therefore reaches only the system tenant's partners. Users of other tenants get the baseline, even if they have a role of the same name. The editor says so next to the pickers.

A raise on a route does not lift the limit for all routes. Partners who may send 600 product reads a minute also need a rule for all routes if the limit for all routes is lower.

These are **never limited**: endpoints with `DisableRateLimiting()`, health checks, and the probes `/health`, `/alive` and `/metrics` with every path below them, even when they have no endpoint (a metrics middleware). This also applies to your own routes under these paths, so keep API routes under `/api`. A catch-all route (`MapFallback`, `{*path}`) that answers such a path is counted like any other route.

### Partitions and algorithms

| Partition | Whose budget a request uses |
|---|---|
| *Per caller* | the API key of the request, otherwise the signed-in user, otherwise the service client (client credentials, per tenant), otherwise the IP address |
| *Per IP address* | the IP address, also for signed-in callers |
| *Per origin* | the site the request comes from (its `Origin` header), for anonymous [web components](../web/web-components.md#anonymous-use) on other sites: all visitors of one site share a budget. The app's own origins (its public address, `Coworkee:Widgets:AppOrigins`, the request's own scheme and host) count per IP address instead, so the visitors of the app's own pages do not share one. A request without `Origin` counts as the site `none` |

Behind a proxy, the IP address is that of the client as far as the proxies are trusted: the rightmost entry of `X-Forwarded-For` that a trusted proxy did not write (`Coworkee:ForwardedHeaders:TrustedProxies`, by default loopback and the private networks), see [IP and domain restrictions](ip-and-domain-restrictions.md#the-client-address-behind-proxies). The backend for frontend appends the address it received the request from (behind an ingress, that one has appended the browser's), so calls through the web app count per browser.

If clients reach the API directly from private addresses, the default trusted proxies let them choose that address. Set the exact proxies in this case, see [When the defaults are unsafe](ip-and-domain-restrictions.md#the-client-address-behind-proxies).

An IPv6 caller counts per /64 subnet (the block a line usually gets), so its many addresses share one budget. An IPv4 address mapped into IPv6 counts as the IPv4 address.

| Algorithm | |
|---|---|
| *Fixed window* | all permits are renewed at once, one window after the first request |
| *Sliding window* | requests of the previous window count in proportion to the part of it that still lies inside the window (a two-window approximation), so there is no burst at the edge of two windows |

### Counters

With Redis (Coworkee.Realtime and a `redis` connection string, as in the template) the counters are kept in Redis. They are counted with one script per request and by Redis' clock, so all instances of the API share one budget per caller. Without Redis every instance counts on its own: with three instances a caller gets up to three times the limit.

When Redis does not answer, requests are not refused: each instance counts on its own for a short while, logs one warning per outage and tries Redis again. A rate limit never turns into a `500`.

The in-memory counters (without Redis, or during an outage) hold at most `MaxMemoryCounters` callers and rules with a running window at once, 100,000 by default. Many changing IP addresses under a per-IP rule with a long window therefore cannot fill the memory.

While the counters are full, requests of new callers pass uncounted, and callers already counted keep their budget. A warning goes to the log once a minute, and the page *Rate limits* shows a notice while the counters of the instance that answered are full (`GET /api/v1/rate-limits/status`, `CountersFull`). Expired counters are removed in the background.

### Response and headers

A rejected request gets `429 Too Many Requests` as problem details with the code `rate_limited` and a `Retry-After` header (seconds). For every request on a limited route, the headers of the IETF draft *RateLimit header fields for HTTP* list the limits it passed, one item per limit:

```http
RateLimit-Policy: "global";q=1000;w=60, "ai";q=30;w=60
RateLimit: "global";r=998;t=41, "ai";r=29;t=60
```

`q` is the limit, `w` the window in seconds, `r` the requests left and `t` the seconds until the window renews. The name is the built-in rule's name or the id of a rule of your own.

## Built-in rules

The named policies of earlier versions are **built-in rules**. If you change nothing, an app limits the same endpoints with the same values as before:

| Rule | Default | Applied to |
|---|---|---|
| `auth` | 60 per minute | sign-in, registration and password pages of the auth server, `POST /api/v1/identity/me/email`, `PUT /api/v1/identity/me/password` |
| `ai` | 30 per minute | assistant sessions (`/api/v1/ai/sessions`), listing models and testing an AI connection, `/mcp`, and every [`@AI` in a chat](../modules/chat.md#the-assistant-in-a-chat) |
| `apiKeys` | 10 per minute | creating API keys (`POST /api/v1/identity/api-keys`) |
| `clientRegistration` | 20 per minute, per IP address | dynamic client registration of MCP clients (`POST /connect/register`) |
| `upload` | 120 per minute | nothing built in; for your upload endpoints |
| `tokens` | 120 per minute | anonymous token links: temporary file and attachment links, export downloads |
| `widgets` | 60 per minute, per IP address | endpoints opened with `AllowWidgetAnonymous()`: the boot call, the captcha and origin checks of the web components, and your anonymous endpoints |
| `widgetsOrigin` | 600 per minute, per origin | the same endpoints, per site |
| `global` | off | every request, once `Global` is configured |

You give an endpoint a policy as before:

```csharp
uploads.MapPost("/", ...).RequireCoworkeeRateLimit(CoworkeeRateLimitOptions.Upload);
```

An endpoint can have several policies; every request counts against each of them, for example per visitor and per site:

```csharp
quotes.MapPost("/", ...).RequireCoworkeeRateLimits(CoworkeeRateLimitOptions.Widgets, CoworkeeRateLimitOptions.WidgetsOrigin);
```

The routes page names the first policy of such an endpoint. An audience rule on the route finds its baseline in any of them.

The origin budget relies on the `Origin` header, and only browsers send that honestly. A script outside a browser can send another site's origin and use that site's budget, or send the app's own origin and be counted per address. The budget per IP address applies to it either way, which is why `AllowWidgetAnonymous` uses both.

The configuration keys still work. They change the built-in rules or add policies:

```json title="appsettings.json"
{
  "Coworkee": {
    "RateLimiting": {
      "Enabled": true,
      "MaxMemoryCounters": 100000,
      "Global": { "PermitLimit": 1000, "Window": "00:01:00" },
      "Policies": { "ai": { "PermitLimit": 10 }, "reports": { "PermitLimit": 5, "Window": "00:10:00" } }
    }
  }
}
```

The values for the anonymous web components come from several places. The first one that exists applies:

1. a rule stored on the page *Rate limits*
2. `Coworkee:RateLimiting:Policies:widgets` (or `widgetsOrigin`)
3. `Coworkee:Widgets:Anonymous:PermitLimit` (60) and `OriginPermitLimit` (600)
4. the defaults

`Enabled: false` leaves the middleware out; the page keeps the rules and says that nothing is limited.

On the page a built-in rule has one of these labels:

- *Built-in*: the library's values.
- *Configured*: values from the configuration.
- *Built-in, changed*: an administrator changed it. *Reset to default* brings back the library or configuration values, *Reset built-in rules* does so for all of them; both ask first.
- *Orphaned*: a change of a policy the configuration no longer has, or of `global` once it is unset. It is not applied, and you can delete it.

Administrators can change a built-in rule's limit, window, algorithm, partition, switch and note. Its target stays, and it has no audience: to give chosen roles more, add a rule of your own on the same policy. A built-in rule cannot be deleted.

Some work does not arrive as a request of its own. You count it against a policy with `RateLimitPolicyCounter.AcquireAsync(services, policy, caller, ct)`. This uses the same rule and counter as the policy's endpoints for that caller, and returns `null` when allowed, otherwise how long to wait (rules for all routes do not count there). The chat counts every `@AI` against `ai` this way:

```csharp
if (await RateLimitPolicyCounter.AcquireAsync(services, CoworkeeRateLimitOptions.Ai, currentUser, ct) is { } wait)
{
    return Error.Conflict("reports.busy", $"Try again in {wait.TotalSeconds:0} seconds.");
}
```

The token endpoint is not limited, because behind the backend for frontend all refreshes come from one address.

## The page Rate limits

*Administration > System > Rate limits* (`/cw/admin/rate-limits`, page key `rate-limits`, permission `RateLimits.Manage`). The limits apply to every tenant, so you manage the page from the system tenant. In other tenants the menu does not offer it, and the page itself only explains why. The system administrator role has the permission.

- **Rules for all routes and policies**: at the top, each with its limit chip (`60/min · per caller`), audience, algorithm, source and note, and with buttons to switch it off and on, edit, reset (built-in) or delete (own).
- **Routes**: every route of the API host with method, pattern, module (the first OpenAPI tag), the limits a caller without audience gets (the limit for all routes is marked with a globe), the raises for roles and groups in green, *Never limited*, and the source of the route's own limit. You narrow and group the list with the search, the module filter, *Only limited* and *By module*. A click on a row opens its own rules, and the plus adds a rule for the route, prefilled with its current limit. On a phone each route is a compact card.
- **Who gets what**: pick a user, and the limits column shows what this user gets with their roles and groups; raised limits are green.

After an upgrade, the built-in rules keep working even before the app has added the migration of `cw.RateLimits`. Until then the page, `GET /api/v1/rate-limits` and every change of a rule say that the migration is missing (`409`, code `rate_limits.table_missing`). The routes, the request log's limits and the preview keep answering with the built-in rules, because those are the ones that apply.

The route list shows the routes of the API host. The auth server's sign-in pages are not in it; they are limited by the built-in rule `auth`, and changes to it apply there too.

In the **rule editor** you set the target (a route picked from the routes of the API, filtered by the method; a policy; all API routes), the limit with presets (1 s, 1 min, 1 h, 1 d) or a window of your own, the algorithm, the partition, roles and groups, the switch and a note. While you type, it checks the same things as the server: from 1 to 1,000,000 requests, a whole number of seconds from one second to one day, and a baseline for an audience rule. *Save* stays disabled until the rule is valid.

![The rule editor with an audience: 5,000 requests a minute for all routes for the role Partners, dark](../assets/screenshots/rate-limit-editor-dark.webp){ .shot loading=lazy }

![Who gets what: the limits Paula Weber gets with the role Partners, raised limits in green](../assets/screenshots/rate-limits-preview-light.webp){ .shot loading=lazy }

![The routes on a phone, one card per route](../assets/screenshots/rate-limits-phone-dark.webp){ .shot loading=lazy }

### Live changes

A saved rule applies on every instance within seconds. The API caches the rules for a minute; saving clears that cache on its own instance and, through Redis, on the others (without Redis the other instances pick the rule up within a minute). The caller's roles and groups are cached per user and cleared when permissions or groups change, so after the first request no database is read. The page itself reloads when another administrator changes a rule. Every change is an audited entity change of `RateLimit` (the audit log shows the enums by name).

## In the request log

The [request log](../modules/auditing.md#request-log) shows the route of each request with the limits a caller without audience gets on it, with the same chips as on the routes page. Rejected requests (`429`) stand out with a red bar and tint and a red status chip. To see the chips you only need `Audit.Requests`, in the system tenant; tenants never see the installation-wide limits. With `RateLimits.Manage` you also get **Create limit for this route** next to them, which opens the rule editor prefilled with the route, the method and the current limit.

![The request log with the route and its limits, three 429 rows highlighted, dark](../assets/screenshots/request-log-limits-dark.webp){ .shot loading=lazy }

The highlight comes from `RowClassFunc` of [`CoworkeeDataTable`](../ui/data-table.md#row-classes), with the class `cw-row-error`.

## API

`/api/v1/rate-limits` (tag *Rate limits* in the OpenAPI document), permission `RateLimits.Manage`, system tenant only (`403` elsewhere):

| Endpoint | |
|---|---|
| `GET /` | all rules: built-in (as changed), own, orphaned (`RateLimitRuleDto`) |
| `POST /`, `PUT /{id}`, `DELETE /{id}` | add, change, delete a rule of your own (`RateLimitRuleRequest`); `DELETE` also removes an orphaned change |
| `PUT /built-in/{name}` | change a built-in rule (target and audience stay) |
| `DELETE /built-in/{name}`, `DELETE /built-in` | reset one built-in rule, all of them |
| `GET /status` | whether rate limiting is on (`Coworkee:RateLimiting:Enabled`, `RateLimitingStatusDto`) |
| `GET /routes` | every route with the rules that apply and the effective limits (`RateLimitRouteDto`) |
| `GET /routes/effective` | read-only for the request log: routes with their effective limits, no rules and no notes; permission `Audit.Requests` instead |
| `GET /preview?userId=&tenantId=&route=&method=` | per limit the rule a user (none: anonymous) gets on a route |

```json title="POST /api/v1/rate-limits"
{
  "target": "Route",
  "route": "/api/v1/products/{id:guid}",
  "method": "GET",
  "permitLimit": 600,
  "window": "00:01:00",
  "algorithm": "SlidingWindow",
  "partition": "Caller",
  "roleIds": ["0193f1a2-…"],
  "note": "Partner integrations"
}
```

Enums are sent by name (`AllRoutes`, `Policy`, `Route`; `FixedWindow`, `SlidingWindow`; `Caller`, `IpAddress`, `Origin`). The endpoints dispatch application requests (`GetRateLimitRules`, `CreateRateLimitRule`, ...), so the assistant and MCP can use them with the same permission.

If you want other rules altogether, register your own `IRateLimitRuleSource` (`GetAsync` returns a `RateLimitRuleSet`). Coworkee.Settings registers the stored rules; a host without it applies the configuration only.
