# n8n

[n8n](https://n8n.io/) is workflow automation in the browser. It has hundreds of connectors (mail, Slack, Teams, ERP and CRM systems, databases, AI models) that administrators wire together without a deployment. `options.UseN8n()` runs it next to the app, signs people in through the app's auth server and passes it the addresses and credentials it needs.

**n8n or Workflows (Elsa)?** Use n8n to connect *other* systems: send a mail when an order ships, post to a chat, copy customers into a CRM, run an AI chain over a document. Administrators build and change all of that themselves. The app's *own* business processes (approvals, state machines, long running processes on its data, with permissions and audit) belong in [Workflows](../modules/workflows.md) and Elsa: they are code of the app, versioned and tested with it.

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
| `n8n-db` | n8n's database on the app's Postgres server, owned by a role `n8n` of its own (not the server's admin; password `{app}-n8n-db-password`). Next to SQL Server, SQLite or a database of your own n8n keeps its SQLite in its data volume (on Azure Files with `nobrl`, like Grafana; one replica) |

The key n8n encrypts its credentials with (`{app}-n8n-encryption-key`) is a generated secret. It is kept in the user secrets of the app host; in a deployment it is a parameter that `coworkee deploy` generates once and keeps. It must never change, or n8n can no longer read its stored credentials.

## Sign-in

n8n's community edition has no OpenID Connect, SAML or LDAP (they belong to its licensed edition) and does not trust user headers. The app host combines two pieces so that administrators sign in **once**, as with the other tools:

1. **oauth2-proxy** (`n8n-signin`) signs the browser in at the app's auth server. Only administrators of the system tenant get in (the client `{app}-n8n` is `SystemAdministratorsOnly`).
2. **n8n's auto-login** is an n8n external hook, added through the container's start command, so no image of your own is needed. It answers the editor's `GET /rest/login` when the browser has no n8n session. The hook asks the proxy's `/oauth2/auth` with the browser's cookies. If the proxy accepts them, the hook signs in as the owner through n8n's own `POST /rest/login`, with the browser's `browser-id` header (n8n binds its session token to it), and gives the browser n8n's session cookie.

n8n's owner is the app's administrator: `options.Administrator` while developing, the parameters `{app}-admin-email` and `{app}-admin-password` in a deployment. n8n sets the owner up from them on every start (`N8N_INSTANCE_OWNER_MANAGED_BY_ENV`), so the password in n8n always matches.

**Sign out** in n8n ends the session at the auth server and at the proxy. n8n's sign-out page leads to the auth server's end-session endpoint, which returns to the proxy's `/oauth2/sign_out`, and the next visit starts at the sign-in page. Otherwise the next page load would sign the browser in again at once.

**Sessions are checked again every five minutes.** The proxy holds a refresh token and refreshes the session at the auth server every five minutes (`--cookie-refresh`). The auth server then checks the user again: still an administrator of the system tenant, active, session not ended. An administrator who loses the role or the account loses access to n8n within minutes. The other sign-in proxies (Kibana, SigNoz, Redis tools, Prometheus) do the same.

**Webhooks stay open.** External systems call these paths without a browser session: `/webhook/…`, `/webhook-test/…`, `/webhook-waiting/…`, `/form/…`, `/form-test/…`, `/form-waiting/…`, the MCP trigger (`/mcp/…`) and a form's link preview `/static/og_image.png`. The proxy lets them through without sign-in, and the workflows protect them themselves (webhook authentication, signatures as in the [sample](#the-sample-workflow)).

!!! warning "A public trigger publishes what its workflow can do"
    A Webhook, Form or MCP Server Trigger with authentication *None* is reachable by anyone who knows its address, and the workflow behind it acts with its credentials. A workflow that uses *{App} API* gives the caller the permissions of n8n's service user.

    - Give every such trigger authentication: Header Auth with a secret, Basic Auth, or a signature check like the sample's.
    - Limit `WithN8nPermissions` to what the workflows need.
    - Remember that the app's audit shows what the service user does as *n8n@service.invalid*, not as the person who built the workflow.

    To stop it at once, revoke the key `n8n` under *Administration › Identity › API keys* (it stays revoked until the app host's secret changes) or deactivate the user.

!!! note "Limits"
    - Everyone the proxy lets in works as n8n's owner. There is no sign-in per user, and n8n's audit always shows the owner. Single sign-on per user needs n8n's licensed edition.
    - n8n allows five sign-ins a minute per email (not configurable). Every new browser session is one, and all of them are for the owner. The auto-login waits for n8n's `Retry-After` and tries again, so if several administrators open n8n at once, they wait a few seconds.
    - The auto-login uses n8n's internal `/rest/login`; that is why the image is pinned and the hook is covered by tests. Check the sign-in after raising the image tag.
    - Reaching n8n's own port directly (locally it is on a loopback port, in a deployment inside the network only) gives no auto-login: only requests with a session of the proxy are signed in.
    - License: n8n is under the [Sustainable Use License](https://docs.n8n.io/sustainable-use-license/): free for your own and your company's use, not for offering n8n itself as a hosted service to others.

![Opening n8n starts at the sign-in page of the app; afterwards the editor opens without the form of n8n](../assets/screenshots/tools-signin-dark.webp){ .shot loading=lazy }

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

n8n also gets **credentials**, which are written before every start. Changes you make to them in n8n's editor are replaced on the next start, so create your own credentials next to them:

| Credential | Type | |
|---|---|---|
| *{App} API* (`coworkeeapi00001`) | Header Auth | `X-Api-Key` with the [API key](../security/api-keys.md#keys-for-the-tools-of-the-system) of n8n's service user |
| *Ollama* (`coworkeeollama01`) | Ollama | the base URL of the app host's Ollama |
| *RabbitMQ* (`coworkeerabbit01`) | RabbitMQ | host, port, user and password of the broker (n8n's RabbitMQ trigger receives the app's messages) |

The API key belongs to the **service user** `n8n@service.invalid` of the system tenant. It has no password, and nobody signs in as it.

- The app host generates the secret (`{app}-n8n-api-key`), and n8n gets the same secret.
- The migrations keep user, key and grants up to date (`Coworkee:ApiKeys:Provisioned:n8n`, only the key's hash is stored).
- The running services renew the key before it expires.

The user holds exactly the permissions you give it, nothing else; the audit shows *n8n*:

```csharp
options.UseN8n();
// what n8n may do in the API; the migrations keep the grants in sync (others are removed)
options.WithN8nPermissions("Catalog.Products.View", "Catalog.Products.Edit");
```

Without `WithN8nPermissions` the key can only do what every signed-in user may. Add permissions there, not on the admin pages, because the next start would remove them again. If you revoke the key on the admin pages, it stays revoked until the secret changes.

Postgres and Redis get no credential. A workflow that writes the app's tables directly would bypass permissions, audit and realtime updates, so let it use the API.

`$env` shows no secret. The start command passes the database password, the encryption key and the owner's password hash to n8n as files (`DB_POSTGRESDB_PASSWORD_FILE`, `N8N_ENCRYPTION_KEY_FILE`, ...) and unsets the variables. It also unsets its own (the owner's password, the credential values, the database server's admin). n8n's file nodes reach only `~/.n8n-files` and its Execute Command node is off, so workflows cannot read those files either.

## AI models in n8n

n8n's AI nodes (Anthropic Chat Model, OpenAI Chat Model, AI Agent, ...) work with the provider and key of the app's [AI settings](../modules/ai.md#settings). For this the api writes a matching credential, *{Provider} (AI settings)*, into n8n when it starts and whenever provider, endpoint or key is saved on the AI page. Workflows pick it in the node or refer to it by its fixed id:

| Provider of the AI settings | n8n credential (type) | id |
|---|---|---|
| Anthropic | Anthropic (`anthropicApi`: key, address) | `coworkeeanthro01` |
| OpenAI, Together AI, Fireworks AI, LM Studio with a key, Custom | OpenAI (`openAiApi`: key, base address) | `coworkeeopenai01` |
| Azure OpenAI | Azure OpenAI (`azureOpenAiApi`: key, resource name and endpoint from the endpoint setting) | `coworkeeazureai1` |
| Google Gemini | Google Gemini (`googlePalmApi`) | `coworkeegemini01` |
| Mistral | Mistral Cloud (`mistralCloudApi`) | `coworkeemistral1` |
| Groq | Groq (`groqApi`) | `coworkeegroq0001` |
| DeepSeek | DeepSeek (`deepSeekApi`) | `coworkeedeepsek1` |
| OpenRouter | OpenRouter (`openRouterApi`) | `coworkeeopenrtr1` |
| xAI Grok | xAI (`xAiApi`) | `coworkeexai00001` |

If you clear the key or switch to a provider without one (Ollama, LM Studio), the credential is deleted. If you switch to another provider, the credential of the old type is deleted and one of the new type is written. A workflow built for Anthropic therefore shows its credential as missing once the app has moved to OpenAI. Changes made to the credential in n8n's editor are replaced at the next save or start.

The key then exists twice: in the app's settings and in n8n's credentials (each encrypted with its own key). Everyone who works in n8n can use it in workflows, and a public trigger whose workflow uses it spends the app's AI budget for whoever calls it.

This is how the credential gets into n8n:

1. The app host gives n8n a key for n8n's own public API that acts as n8n's owner but may only create, change and delete credentials (`{app}-n8n-public-api-key`, kept in n8n as *{App} services* on every start, Nextended's `WithOwnerApiKey`).
2. It gives the api n8n's address and that key (`Coworkee:N8n:Url`, `Coworkee:N8n:ApiKey`).
3. A change sink notices when a change to `Ai.Provider`, `Ai.Endpoint` or `Ai.ApiKey` has been committed, and a background service of the api writes the credential (`/api/v1/credentials`).

Without n8n the api has neither setting and writes nothing. While n8n is not reachable (it starts after the api), the api tries again every 30 seconds. If n8n refuses, the api logs n8n's message, never the key.

!!! note "Limits"
    - Some settings are not taken over: the endpoint of providers for which n8n has a fixed address (Gemini, Mistral, Groq, DeepSeek, OpenRouter, xAI), extra headers and the key header. Ollama gets the app host's credential *Ollama* instead.
    - Only the api writes the credential, also with several instances (each writes the same at its start).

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
// read the products it hears of and write their description
options.WithN8nPermissions("Catalog.Products.View", "Catalog.Products.Edit");
```

The workflow *{App}: describe new products*:

1. **App event**: n8n's Webhook node at `/webhook/coworkee-products` with *Raw Body*.
2. **Verify signature**: a Code node checks the [Standard Webhooks signature](../modules/webhooks.md#verifying-the-signature) with `$env.APP_WEBHOOK_SECRET` and the timestamp, and stops for products that already have a description.
3. **Write a description**: the local model writes a sentence when the app host runs Ollama; otherwise it is a fixed plain sentence.
4. **Read the product now**: `GET {APP_API_URL}/api/v1/products/{id}` with the credential *{App} API* (the model may take a while; someone may have edited the product meanwhile).
5. **Only if still empty** and **Save it in the app**: `PUT` of the current product with the new description, skipped if it got one in the meantime.

If you create a product without a description, it gets one a moment later. The run shows under *Executions* in n8n, the delivery on the app's webhooks page. The update sends `products.updated`, which the endpoint is not subscribed to, so there is no loop.

`SendWebhooksToN8n(path, events)` works while the app host runs. The migrations keep the endpoint `{n8n}/webhook/{path}` in the system tenant up to date. It is owned by n8n's service user, so the events contain what that user may read (`Coworkee:Webhooks:Provisioned`). The proxy gets another port on every start; the endpoint is found by its description and its address without the port, and is then updated instead of added again.

The services may deliver to n8n's local address (`Coworkee:Webhooks:TrustedUrls`), although http, a port and loopback are refused for every other address. This trust is set only in a local run, never in a deployment, and applies to that one address in every tenant of the local app. In a deployment you add the endpoints on the webhooks page, with n8n's public https address.

Products of other tenants send no events to the sample, because its endpoint belongs to the system tenant.

The workflows of `WithWorkflowsFromDirectory` are imported on every start of a local run and replace the workflow of the same id, so change a copy, not the sample. A deployment imports none. To keep the workflows you built with the code, export them (n8n's *Download*, or `n8n export:workflow`) into the folder.

![The sample workflow in the editor of n8n: App event, Verify signature, Write a description, Read the product now, Only if still empty, Save it in the app](../assets/screenshots/n8n-workflow-light.webp){ .shot loading=lazy }

![A run of the sample workflow: every node passed one item, dark](../assets/screenshots/n8n-execution-dark.webp){ .shot loading=lazy }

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

n8n is deployed like the other tools (`coworkee deploy … --without n8n` leaves it out). n8n itself is reachable only inside the network. The sign-in proxy has the public address `{app}-n8n-signin-url` (Docker Compose `127.0.0.1:8103`), which webhooks and forms use too.

Its data is in `{app}-n8n-data`. The database is on the app's Postgres server; n8n's start command creates its role `n8n` and the database, also where Aspire creates no databases. Next to SQL Server, n8n uses its SQLite in that volume.

On Azure Container Apps n8n gets 1 CPU and 2 GiB and does not enforce the permissions of its settings file, because Azure Files shows every file as 0777. Its volume is mounted with `nobrl` like every Azure Files volume of the app, so SQLite keeps its data across restarts (one replica). n8n trusts two proxies there (`N8N_PROXY_HOPS=2`: the ingress or reverse proxy, then oauth2-proxy), and one in a local run.

`coworkee deploy` generates the parameters `{app}-n8n-encryption-key`, `{app}-n8n-api-key`, `{app}-n8n-public-api-key` and `{app}-n8n-db-password` once and keeps them. n8n's owner is the administrator from the parameters `{app}-admin-email` and `-admin-password`. Without an auth server n8n itself gets the public address `{app}-n8n-url` (Compose `127.0.0.1:8103`), and you sign in as its owner.

The auto-login, the managed owner and the credentials need no bind mounts, so they work in every deployment target.

## n8n in the app

The admin page **Services** lists *n8n* with its health (the sign-in proxy's address), and the Aspire dashboard links `n8n-signin`. The app's webhooks reach n8n's production webhooks, and n8n calls the API with its key.

![The executions in n8n: one successful run per new product](../assets/screenshots/n8n-executions-light.webp){ .shot loading=lazy }
