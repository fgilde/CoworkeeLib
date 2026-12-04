# n8n

[n8n](https://n8n.io/) is workflow automation in the browser: hundreds of connectors (mail, Slack, Teams, ERP and CRM systems, databases, AI models) that administrators wire together without a deployment. `options.UseN8n()` runs it next to the app, signed in through the app's auth server, and tells it everything it needs to know about the system.

**n8n or Workflows (Elsa)?** n8n is integration glue to *other* systems: send a mail when an order ships, post to a chat, copy customers into a CRM, run an AI chain over a document, all built and changed by administrators. The app's *own* business processes (approvals, state machines, long running processes on its data, with permissions and audit) belong in [Workflows](../modules/workflows.md) and Elsa: they are code of the app, versioned and tested with it.

## Turning it on

```csharp
var app = builder.AddCoworkeeApp("myapp", options =>
{
    // n8n's owner is the app's administrator while developing; a deployment takes the administrator of its parameters
    options.Administrator = new("admin@myapp.local", "Passw0rd!");
    options.UseN8n();
});
```

`coworkee new --n8n`, `coworkee add n8n` (and `coworkee remove n8n`), the option `"n8n": true` of a spec and the card *n8n* in the Studio do the same. With the samples and the webhooks module the template adds a [sample workflow](#the-sample-workflow).

What the app host starts:

| Resource | |
|---|---|
| `n8n` | n8n (image `n8nio/n8n:3.4.3`, pinned) with its data directory in a volume, no fixed host port |
| `n8n-signin` | oauth2-proxy in front of it, the way in for browsers ([sign-in](#sign-in)) |
| `n8n-db` | n8n's database: on the app's Postgres server; next to SQL Server or a database of your own in a Postgres container `n8n-pg` of its own (with a volume); next to SQLite n8n's own SQLite in its volume |

The credential encryption key (`{app}-n8n-encryption-key`) is a generated secret: kept in the user secrets of the app host, and a parameter of a deployment that `coworkee deploy` generates once and keeps. It must never change, or the credentials stored in n8n can no longer be read.

## Sign-in

n8n's community edition has no OpenID Connect, SAML or LDAP (they belong to its licensed edition) and trusts no user headers. The app host combines two pieces so administrators sign in **once**, like at the other tools:

1. **oauth2-proxy** (`n8n-signin`) signs the browser in at the app's auth server. Only administrators of the system tenant get in (the client `{app}-n8n` is `SystemAdministratorsOnly`).
2. **n8n's auto-login**: an n8n external hook (shipped through the container's start command, no image of your own) answers the editor's `GET /rest/login` when the browser has no n8n session. It asks the proxy's `/oauth2/auth` with the browser's cookies; when the proxy vouches for them, the hook signs in through n8n's own `POST /rest/login` as the owner, with the browser's `browser-id` header (n8n binds its session token to it), and hands the browser n8n's session cookie.

n8n's owner is the app's administrator: `options.Administrator` while developing, the parameters `{app}-admin-email` and `{app}-admin-password` in a deployment. n8n sets the owner up from them on every start (`N8N_INSTANCE_OWNER_MANAGED_BY_ENV`), so its password in n8n cannot drift.

**Sign out** in n8n ends the session at the auth server and at the proxy: n8n's sign-out page leads to the auth server's end-session endpoint, which returns to the proxy's `/oauth2/sign_out`, and the next visit starts at the sign-in page. Without that the next page load would sign the browser in again at once.

**Webhooks stay open.** External systems call `/webhook/…`, `/webhook-test/…`, `/webhook-waiting/…`, `/form/…`, `/form-test/…`, `/form-waiting/…` and the MCP trigger (`/mcp/…`) without a browser session: the proxy lets these paths through without sign-in, and the workflows protect them themselves (webhook authentication, signatures as in the [sample](#the-sample-workflow)).

!!! note "Limits"
    - Everyone the proxy lets in works as n8n's owner: there is no sign-in per user, and n8n's audit shows the owner. Single sign-on per user needs n8n's licensed edition.
    - The auto-login uses n8n's internal `/rest/login`; the image is pinned for that reason and the hook is covered by tests. Check the sign-in after raising the image tag.
    - Reaching n8n's own port directly (locally it is on a loopback port, in a deployment inside the network only) gives no auto-login: only requests with a session of the proxy are signed in.
    - License: n8n is under the [Sustainable Use License](https://docs.n8n.io/sustainable-use-license/): free for your own and your company's use, not for offering n8n itself as a hosted service to others.

## What n8n knows of the system

Workflows read the addresses with `{{ $env.NAME }}` (n8n's Variables are part of its licensed edition, so the app host allows `$env` with `N8N_BLOCK_ENV_ACCESS_IN_NODE=false`):

| Variable | |
|---|---|
| `APP_NAME` | the app's display name |
| `APP_API_URL` | the api as n8n reaches it (container network; plain http inside a deployment) |
| `APP_WEB_URL`, `APP_AUTH_URL` | the web app and the auth server as browsers reach them, for links in messages |
| `APP_N8N_URL` | n8n's own public address (the sign-in proxy) |
| `APP_OLLAMA_URL` | Ollama, when the app host runs a resource named `ollama` |
| `APP_REDIS_HOST`, `APP_REDIS_PORT` | the app's Redis container |
| `APP_RABBITMQ_HOST`, `APP_RABBITMQ_PORT` | the broker of `UseRabbitMq()` |
| `APP_WEBHOOK_SECRET` | the signing secret of the endpoints of `SendWebhooksToN8n` (local run) |

n8n also gets **credentials**, written before every start (changes made in n8n's editor are replaced on the next start; create your own credentials next to them):

| Credential | Type | |
|---|---|---|
| *{App} API* (`coworkeeapi00001`) | Header Auth | `X-Api-Key` with a [personal API key](../security/api-keys.md) of the administrator |
| *Ollama* (`coworkeeollama01`) | Ollama | the base URL of the app host's Ollama |
| *RabbitMQ* (`coworkeerabbit01`) | RabbitMQ | host, port, user and password of the broker (n8n's RabbitMQ trigger hears the app's messages) |

The API key: the app host generates the secret (`{app}-n8n-api-key`), the migrations keep a key named `n8n` for the administrator with it (`Coworkee:ApiKeys:Provisioned:n8n`, only its hash is stored, the expiry is renewed on every run), and n8n gets the same secret. The key acts as the administrator, so n8n can do in the API what the administrator can; revoked on the admin pages it stays revoked until the secret changes. Postgres and Redis get no credential: a workflow that writes the app's tables directly would bypass its permissions, audit and realtime updates, use the API.

`$env` shows every variable of the container, the database password and the encryption key included; the app host's own secrets of the setup (the owner's password, the credential values) are removed before n8n starts. Only administrators of the system tenant reach n8n.

## The sample workflow

With `--n8n`, `--samples` and `--webhooks` the template adds `src/MyApp.AppHost/n8n/coworkee-products.json` and:

```csharp
options.UseN8n(n8n =>
{
    // imported (and published) on every start of a local run
    n8n.WithWorkflowsFromDirectory(Path.Combine(builder.AppHostDirectory, "n8n"));
    n8n.WithEnvironment("APP_OLLAMA_MODEL", "llama3.2");   // with the Ollama provider
});
// while running, the app sends new products to it, signed
options.SendWebhooksToN8n("coworkee-products", "products.created");
```

The workflow *{App}: describe new products*:

1. **App event**: n8n's Webhook node at `/webhook/coworkee-products` with *Raw Body*.
2. **Verify signature**: a Code node checks the [Standard Webhooks signature](../modules/webhooks.md#verifying-the-signature) with `$env.APP_WEBHOOK_SECRET` and the timestamp, and stops for products that already have a description.
3. **Write a description**: a sentence from the local model when the app host runs Ollama, a plain sentence otherwise.
4. **Save it in the app**: `PUT {APP_API_URL}/api/v1/products/{id}` with the credential *{App} API*.

Create a product without a description and it gets one a moment later; the run shows under *Executions* in n8n, the delivery on the app's webhooks page. The update sends `products.updated`, which the endpoint does not take, so there is no loop.

`SendWebhooksToN8n(path, events)` works while the app host runs: the migrations keep the endpoint `{n8n}/webhook/{path}` in the tenant of the administrator, owned by him (`Coworkee:Webhooks:Provisioned`), and the services may deliver to n8n's local address (`Coworkee:Webhooks:TrustedUrls`; http, a port and loopback are refused for every other address). A deployment adds its endpoints on the webhooks page, with n8n's public https address.

The workflows of `WithWorkflowsFromDirectory` are imported on every start of a local run and replace the workflow of the same id: change a copy, not the sample. A deployment imports none; export the workflows you built (n8n's *Download*, or `n8n export:workflow`) into the folder to keep them with the code.

## Your own settings

The callback of `UseN8n` gets the n8n resource of [Nextended.Aspire.Hosting.N8n](https://fgilde.github.io/Nextended/projects/aspire-n8n):

```csharp
options.UseN8n(n8n => n8n
    .WithTimezone("Europe/Berlin")
    .WithEnvironment("N8N_LOG_LEVEL", "debug")
    // a credential with a value only the app host knows
    .WithCredential("crmapi0000000001", "CRM", "httpHeaderAuth", new Dictionary<string, object>
    {
        ["name"] = "Authorization",
        ["value"] = ReferenceExpression.Create($"Bearer {crmToken}"),
    }));
```

`options.WithoutN8n()` takes it out again; the app host itself exposes `app.N8n` and `app.N8nSignIn`.

## Deployment

n8n goes along like the other tools (`coworkee deploy … --without n8n` leaves it out): n8n inside the network only, the sign-in proxy with the public address `{app}-n8n-signin-url` (Docker Compose `127.0.0.1:8103`), webhooks and forms at that address too. Its data lives in `{app}-n8n-data`, the database on the app's Postgres server (or its own). On Azure Container Apps n8n gets 1 CPU and 2 GiB and does not enforce the permissions of its settings file (Azure Files shows every file as 0777); n8n's own Postgres (next to SQL Server) keeps its data in the container there, like RabbitMQ.

The parameters `{app}-n8n-encryption-key` and `{app}-n8n-api-key` are generated once and kept by `coworkee deploy`. The administrator and the owner of n8n are the parameters `{app}-admin-email` and `-admin-password`; the auto-login, the managed owner and the credentials work without bind mounts, so they work in every deployment target.

## The app knows n8n

The admin page **Services** lists *n8n* with its health (the sign-in proxy's address), and the Aspire dashboard links `n8n-signin`. The app's webhooks reach n8n's production webhooks, and n8n calls the API with its key.
