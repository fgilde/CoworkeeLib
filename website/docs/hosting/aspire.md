# Aspire app host

With `Coworkee.Aspire` the app host is only a few lines long. You name the app, and Coworkee finds its services, adds the infrastructure each one needs and sets up the connections between them.

```csharp title="MyApp.AppHost/AppHost.cs"
var builder = DistributedApplication.CreateBuilder(args);

builder.AddCoworkeeApp("myapp", options =>
{
    options.DisplayName = "MyApp";
    options.LogoUrl = "/coworkee-icon.svg";
    options.UseKeycloak(keycloak => keycloak.Users.Add(new KeycloakUser("info@coworkee.de", "Administrator", "MyApp") { Password = "Dev-Passw0rd!" }));
}).AddProjects();

builder.Build().Run();
```

`LogoUrl` is the logo of the sign-in pages as long as the theme has none. A path is resolved on the web app (`{web}/coworkee-icon.svg`); an absolute address is used as it is.

`options.SignIn` configures the [sign-in pages](../security/sign-in-pages.md): layout, media, media side, page background, fills and the options of the layout (`Coworkee:Auth:Design` of the auth server). A path to a media file or a background is resolved on the web app, like `LogoUrl`:

```csharp
options.SignIn.Layout = SignInLayouts.Split;
options.SignIn.MediaUrl = "/media/welcome.mp4";
options.SignIn.MediaSide = SignInMediaSide.Right;
options.SignIn.BackgroundUrl = "/media/sky.jpg";
options.SignIn.BackgroundDim = 30;
options.SignIn.PanelFill = new SignInFill
{
    Gradient = new SignInGradient { Angle = 160, Stops = [new() { Color = "primary", Position = 0 }, new() { Color = "#ffc371", Position = 100 }] },
};
```

The app host passes the whole default design (`Coworkee__Auth__Design__*`) to the auth server and every api. That includes:

- the [look blocks](../security/sign-in-pages.md#look-blocks) (`BackgroundVideoUrl`, `FieldStyle`, `Font`, `FontUrl`, `Corners`, `LogoUrl`, `CardLogoUrl`, `CardLogoDarkUrl`, `LogoPlacement`, `Accent`, `LanguageSwitch`, `ProviderPlacement`, `ProviderButtons`, ...)
- the named designs of `options.SignIn.Designs` (`Designs__{i}__Key`, `Name` and their blocks)
- `ActiveDesign`

Every address that is a path (`/sign-in/bg.mp4`, a logo, a font file) is resolved on the web app, which serves it from its `wwwroot`:

```csharp
options.SignIn.BackgroundVideoUrl = "/media/harbor.mp4";
options.SignIn.Font = "Montserrat";
options.SignIn.Corners = SignInCorners.Soft;
options.SignIn.LanguageSwitch = SignInLanguageSwitch.Globe;
options.SignIn.Designs.Add(new NamedSignInDesign { Key = "night", Name = "Night", Layout = SignInLayouts.Spotlight, Accent = "#7c4dff", CardLogoUrl = "/media/wordmark.svg" });
options.SignIn.ActiveDesign = "night";
```

`ButtonLabel` sets the text on the button of a sign-in provider (`options.UseSignInProvider(ExternalProviderType.Google, configure: p => p.ButtonLabel = "Sign in with your company account")`). Only the auth server gets it.

A project whose name follows no convention is added by hand afterwards, like this worker in Sharemee:

```csharp
var app = builder.AddCoworkeeApp("shareme", ...).AddProjects();
app.AddWorker<Projects.Shareme_Processing_Host>("processing");
```

## Projects by convention

`AddProjects()` looks at the `Projects.*` types Aspire generates for the projects the app host references and adds them by name, in this order:

| Type name | Added with | Resource |
|---|---|---|
| `*_Migrations` | `AddMigrations` | `{name}-migrations` |
| `*_Auth` | `AddAuthServer` | `{name}-auth` |
| `*_Api` | `AddApi` | `{name}-api` |
| `*_Worker*`, `*Worker` | `AddWorker` | `{name}-worker` |
| `*_Web` | `AddWeb` | `{name}-web` |
| `*_AirWorks` | `AddAirWorks` | `{name}-airworks` |
| `*_ElsaStudio` | `AddElsaStudio` (in a deployment only while the tool `elsastudio` is on) | `{name}-elsastudio` |

The suffix is the part after the first underscore, lower case with dashes: `MyApp_Jobs_Worker` becomes `myapp-jobs-worker`. Other projects are left alone.

```csharp
builder.AddCoworkeeApp("myapp", options =>
{
    options.Configure("api", api => api.WithReplicas(2)); // by suffix, also for explicitly added services
    options.Skip("web", "MyApp_Admin_Api");                // by suffix or type name
}).AddProjects();
```

Explicit calls still work and take precedence: a project added before `AddProjects()` is not added again. To give a discovered project another role or suffix, skip it and add it yourself afterwards.

## Roles

| Method | Resource | Wiring |
|---|---|---|
| `AddMigrations<T>()` | `{name}-migrations` | database, waits for the database server, the modules it references like any service (blob storage for seeded files, ...), dashboard commands |
| `AddAuthServer<T>()` | `{name}-auth` | external endpoints, no job server, public auth URL, development certificates in Development, Keycloak provider |
| `AddApi<T>()` | `{name}-api` | token authority and audience `{name}_api`, API scope at the auth server, setup token (local run: the same for every service, shown on the console and in the dashboard while the system is not set up, see [Setup wizard](../security/authentication.md#setup-wizard-or-seed)) |
| `AddWorker<T>(suffix)` | `{name}-{suffix}` | infrastructure only, no public endpoints |
| `AddWeb<T>()` | `{name}-web` | BFF settings, OIDC client at the auth server with redirect URIs, reference to the API, links to the API docs and the jobs dashboard |
| `AddAirWorks<T>()` | `{name}-airworks` | like `AddWeb`: BFF settings, the next OIDC client at the auth server, its own session cookie name; for the [AirWorks client](../web/airworks.md) |
| `AddBffClient<T>(suffix)` | `{name}-{suffix}` | another Blazor client with its own host (Coworkee.Bff), e.g. a customer frontend next to the web app: the next OIDC client at the auth server (same users, groups, permissions), its own session cookie `{name}-{suffix}`, the first api behind it, `/hubs` forwarded (or the `forwardedPrefixes` you pass), with `allowImpersonation: true` impersonated sessions work there and `/bff/stop-impersonation` ends them; its own container in a deployment, see [Another Blazor client](#another-blazor-client) |
| `AddElsaStudio<T>()` | `{name}-elsastudio` | the next OIDC client at the auth server, its own session cookie, the Elsa API of the first api, `Coworkee:Workflows:Elsa:StudioUrl` of the apis; for the [workflow designer](../modules/workflows-elsa.md#elsa-studio) |

Call them in this order (`AddProjects()` does). Calling `AddWeb` before `AddAuthServer` throws an exception that says so.

### Another Blazor client

This is a second Blazor WebAssembly app of the same system with a host of its own, for example a customer frontend that looks different from the internal web app. Add it after the api:

```csharp
app.AddWeb<Projects.Shop_Web>();
app.AddBffClient<Projects.Shop_Portal_Host>("portal", "Shop (customer portal)", allowImpersonation: true);
```

| What | Value |
|---|---|
| Resource and client id | `{name}-{suffix}` (`shop-portal`); display name `displayName`, default `{Title} ({suffix})` |
| Cookie | `{name}-{suffix}`: browsers send cookies to every port of localhost, so the name of its own keeps the session apart from the web app's |
| Forwarded | `/api`, `/odata` and `forwardedPrefixes` (default `/hubs`, the realtime hub) to the first api with the user's token |
| Impersonation | `allowImpersonation: true`: a session started with [Log in as](../features/identity.md#log-in-as-another-user) in the web app works there too, `/bff/stop-impersonation` ends it; without it the client rejects impersonated sessions |
| Deployment | its own container (on Azure Container Apps its own app with its own address); the redirect addresses follow `PublicUrl` |

The client app uses Coworkee's startup code with a layout of its own ([`CoworkeeAppShell`](../ui/customizing.md#a-layout-of-your-own)) and can leave out all library pages (`options.Pages.Only()`).

### Single-page apps

A browser app that signs in at the auth server itself and sends its access token to the API without a BFF (a React or Angular app, for example) is a public client. `AddSpaClient` registers it for any resource with an HTTP endpoint. Call it after the api has been added:

```csharp
var app = builder.AddCoworkeeApp("shop").AddProjects();
var spa = builder.AddJavaScriptApp("spa", "../../frontend", "dev").WithHttpEndpoint(port: 4200, env: "PORT");
app.AddSpaClient("spa", spa, scopes: ["files"], apiScopeAliases: ["Shop"], allowImpersonation: true);
```

| What | Value |
|---|---|
| Client | `spa`, public (no secret), authorization code with PKCE plus refresh tokens, implicit consent |
| Redirect and post-logout address | the address of the endpoint (`endpointName`, default `http`) exactly, plus `redirectPath` when given; home address in the launcher |
| Scopes | the api's scope `{name}_api`, the `scopes` you pass and the aliases |
| API scope aliases | each alias is a further scope with the api's audience (`Coworkee:Auth:ApiScopes:Shop = shop_api`), for apps that ask for a scope with their own name; a standard scope (`openid`, `profile`, `email`, `roles`, `offline_access`), the api's scope or an alias that is already taken throws an exception |
| Impersonation | `allowImpersonation: true` lets [Log in as](../features/identity.md#log-in-as-another-user) reach the app |
| CORS | the origin goes into `Coworkee:Cors:Origins` of the auth server and of every api, also of apis added later (see [CORS](../security/clients.md#cross-origin-calls-cors)) |

In a deployment the address comes from the parameter `{name}-{resource}-url` (e.g. `https://spa.example.com`), like the public addresses of the services. With `publicUrl:` you pass an expression of your own instead, e.g. `app.PublicUrl(api)` for a page the api serves.

`app.WithWidgets(api)` does that for the popup sign-in of the web components (see [Web components](../web/web-components.md)). It sets up:

- the public client `widgets` with the redirect `{api}/widgets/login`, the same address as the api's `Coworkee:Widgets:PublicUrl`
- the app name, and the web app as `AppOrigins`
- the api in the web app's `frame-src`

It writes `Coworkee:Widgets:AppOrigins:0` and index 100 of `frame-src`. Your own origins therefore start at index 1, and your own frame sources are kept. The redirect is always `/widgets/login`, so an api that changes `Coworkee:Widgets:BasePath` has to register its own client.

The app itself needs the addresses of the auth server and the api, and often its own. Pass them with `WithEnvironment`, under the names the app reads:

- `app.SpaClientUrl(spa)` is the app's own address: the endpoint in a local run, the parameter in a deployment.
- `app.PublicUrl(service)` is the address of a service.

`SpaClientUrl` throws for a resource that was not added with `AddSpaClient`. `AddSpaClient` throws when you call it before the auth server or the api has been added.

```csharp
spa.WithEnvironment("APP_URL", app.SpaClientUrl(spa))
    .WithEnvironment("API_URL", app.PublicUrl(app.Apis[0]))
    .WithEnvironment("AUTH_URL", app.PublicUrl(app.AuthServer!));
```

## Infrastructure from the packages

Before wiring a service, Coworkee reads the service's `obj/project.assets.json` and looks at the packages and projects it uses, directly or through other projects:

| Package in the service | It gets |
|---|---|
| `Coworkee.Infrastructure` | connection string of the app database and `Coworkee:Database:Provider`, waits until the migrations finished |
| `Coworkee.Realtime` | Redis for the SignalR backplane, presence, cache invalidation and session changes between instances ([Scaling out with Redis](redis.md)); `options.WithoutRedis()` leaves it out |
| `Coworkee.Mailing` | Mailpit as default SMTP server; in a deployment the mail server of the deploy parameters (see [Deployment](deployment.md#mail)) |
| `Coworkee.Storage` | the shared blob folder `.data/blobs` (`options.BlobRoot` for another one); in a deployment the volume `{name}-files`; with `options.UseAntivirus()` the ClamAV address `ConnectionStrings:antivirus` (not the migrations), see [Virus scan](../modules/storage.md#virus-scan) |
| `Coworkee.Search.Elasticsearch` | Elasticsearch (connection string `elasticsearch`) |
| `Coworkee.Search.OpenSearch` | OpenSearch (connection string `opensearch`), see [Search](../modules/search.md#opensearch) |
| `Coworkee.Search.Meilisearch` | Meilisearch with a master key (connection string `meilisearch`), see [Search](../modules/search.md#meilisearch) |
| `Coworkee.Pdf` | Gotenberg (a container `gotenberg`, also in a deployment) as `ConnectionStrings:gotenberg` (not the migrations); `options.ConfigureGotenberg(...)` changes the container, `options.UseGotenberg(...)` uses a Gotenberg of your own, see [Document templates](../modules/pdf.md#gotenberg-in-the-app-host) |
| `Coworkee.Notifications` | links in digest mails point to the web app; with `options.UsePush()` the Web Push key pair (parameters `{name}-push-public-key` and `-private-key`, made at the first start, see [Phones and push](../ui/phones-and-pwa.md)) |
| `Coworkee.Localization` | the translation service of `options.UseTranslation(...)` or `options.UseLibreTranslate([...])` (a LibreTranslate container) and `options.TranslationSource` as setting defaults, see [Localization](../modules/localization.md) |
| `Coworkee.Extraction` | with `options.UseTextExtraction()` the address of the Apache Tika server `ConnectionStrings:tika` and `Coworkee:Extraction:OcrLanguages` (not the migrations), see [Document extraction](../modules/extraction.md#ocr-and-text-extraction-apache-tika) |
| `Coworkee.EventBus.RabbitMq` | with `options.UseRabbitMq()` the connection string `rabbitmq` of the broker, and it waits for the broker, see [RabbitMQ](#rabbitmq) |

Tools and a few more containers each have an option of their own:

- `options.UseGrafana()`: Grafana with Prometheus, Loki, Tempo and a collector, see [Grafana and WebDataStudio](observability.md)
- `options.UseWebDataStudio()`: WebDataStudio, on the same page
- `options.UseKibana()`: Kibana, see [Kibana](#kibana)
- `options.UseN8n()`: n8n, workflow automation for integrations with other systems, see [n8n](n8n.md)
- `options.UseMidway()`: Midway, a debugging proxy for the services' outgoing calls and for webhook tests, see [Midway](midway.md)
- `options.UseUptimeKuma()`: Uptime Kuma, uptime monitoring of every service with a public status page, see [Uptime Kuma](uptime-kuma.md)
- `options.UseStirlingPdf()`: Stirling-PDF, PDF tools for the users (merge, split, compress, OCR, sign), see [PDF tools](stirling-pdf.md)
- `options.UseRedisCommander()` and `options.UseRedisInsight()`: Redis Commander and RedisInsight, see [Redis Commander and RedisInsight](redis.md#redis-commander-and-redisinsight)
- `options.UseRabbitMq()`: the broker of the event bus with its management UI, see [RabbitMQ](#rabbitmq)
- `options.UseAntivirus()`: ClamAV, which scans every upload (a container `clamav`, also in a deployment). For a clamd of your own: `options.UseAntivirus(builder.AddConnectionString("antivirus"))`. See [Virus scan](../modules/storage.md#clamav-in-the-app-host)
- `options.UseTextExtraction("eng+deu")`: Apache Tika, which reads the text of PDFs, Office files, scans and pictures (with OCR) for the document extraction (a container `tika`, also in a deployment, there as an internal app with 2 GiB). For a Tika server of your own: `options.UseTextExtraction(builder.AddConnectionString("tika"))`. See [Document extraction](../modules/extraction.md#ocr-and-text-extraction-apache-tika)

Containers are only created when a service needs them. Postgres, SQL Server, Redis, Elasticsearch, OpenSearch, Meilisearch and Keycloak keep their data in volumes (Meilisearch not on Azure Container Apps, see [Search](../modules/search.md#meilisearch)). With `--Coworkee:EphemeralInfrastructure=true` they start empty; the tests use that.

### Kibana

`options.UseKibana()` adds Kibana next to the Elasticsearch container. It does not apply with `UseSearch`: an Elasticsearch of your own brings its own Kibana.

With OpenSearch it adds OpenSearch Dashboards instead, set up the same way: the proxy `opensearch-dashboards` (client `<app>-opensearch-dashboards`, Compose port 8107) with `opensearch-dashboards-server` behind it, see [OpenSearch](../modules/search.md#opensearch). With Meilisearch it adds nothing, because Meilisearch has its own search preview during development.

Kibana's single sign-on (OpenID Connect, SAML) needs a paid Elastic license, so the app host puts [oauth2-proxy](https://oauth2-proxy.github.io/oauth2-proxy/) in front of it:

- The resource `kibana` is the proxy and the address you open. It signs in at the app's auth server (client `<app>-kibana`). With Keycloak on, the auth server sends you on to Keycloak, as it does for the app.
- The auth server lets only administrators of the system tenant through (`AuthClientOptions.SystemAdministratorsOnly`). Everybody else gets `access_denied`.
- `kibana-server` is Kibana itself. It lets every request in as the Elasticsearch user `elastic` (its anonymous provider, part of the free license), so nothing but the proxy should reach it. The dashboard shows no link to it, and a deployment does not publish its port (in a local run the port stays on the loopback address). `kibana-setup` sets the password of the built-in user `kibana_system` once Elasticsearch answers.
- Kibana uses the image version of the Elasticsearch container. Its saved objects live in Elasticsearch, so they share its volume.

Without an auth server Kibana keeps its own login: user `elastic` with the password of Elasticsearch (parameter `elasticsearch-password`). `coworkee new --elasticsearch --kibana` (template option `kibana`, off by default) adds the call.

![The console of Kibana on the Elasticsearch of the app after the sign-in at the auth server](../assets/screenshots/kibana-console-light.webp){ .shot loading=lazy }

### RabbitMQ

`options.UseRabbitMq()` adds the broker for [`Coworkee.EventBus.RabbitMq`](../fundamentals/events.md#rabbitmq): the container `rabbitmq` (image `rabbitmq:4.4-management`) with its management plugin and a data volume. On Azure it has no volume, because Azure Files keeps Erlang from starting (see [Deployment](deployment.md#tools)).

Every service that references the package gets the connection string `rabbitmq` and waits for the broker. `options.UseRabbitMq(rabbitMq => ...)` configures the resource; afterwards `app.RabbitMq` is its builder. `coworkee new --event-bus rabbitMq` writes the call.

With an auth server, the management UI signs in there through RabbitMQ's own [OAuth 2.0 backend](https://www.rabbitmq.com/docs/oauth2), without a proxy in between:

- The UI is a public client of the auth server (`{app}-rabbitmq`, authorization code with PKCE in the browser). It is not shown in the launcher and lets in only administrators of the system tenant (`SystemAdministratorsOnly`). With Keycloak on, the auth server sends you on to Keycloak, as it does for the app.
- Only this client may ask for the scope `rabbitmq-admin`. Tokens with this scope have the audience `rabbitmq`, which RabbitMQ maps to its administrator tag and full rights on every virtual host.
- The UI offers only the Coworkee sign-in (`management.oauth_disable_basic_auth = true`). The services still use user and password over AMQP (`auth_backends` is `oauth2`, then `internal`).
- RabbitMQ reads the keys of the auth server over the container network; the browser uses the auth server's own address.

Without an auth server the UI keeps the broker's login (user `guest`, password from the parameter `rabbitmq-password`), and a deployment publishes no address for it.

With an auth server, a deployment publishes the management UI like a tool (Docker Compose `127.0.0.1:8101`, Azure an external ingress). `coworkee deploy --without rabbitmq` leaves the UI out; the broker itself is always deployed. RabbitMQ fetches the auth server's keys over https only, so the auth server needs a public https address in a deployment. With a plain http auth URL in a Docker Compose deployment, nobody can sign in to the management UI.

The management UI is listed under Services as *RabbitMQ* and linked on the message bus card of the [System status](../features/blazor-ui.md#system-status).

An app host from before `UseRabbitMq` wires the broker itself (`builder.AddRabbitMQ("rabbitmq")` and `app.Modules.Add("Coworkee.EventBus.RabbitMq", ...)`). That still works, only without the sign-in. `coworkee update` to 0.1.20 points it out.

![The management UI of RabbitMQ, signed in as the administrator of the app through the auth server](../assets/screenshots/rabbitmq-overview-light.webp){ .shot loading=lazy }

![The exchanges of the event bus in RabbitMQ](../assets/screenshots/rabbitmq-exchanges-light.webp){ .shot loading=lazy }

### Modules of your own

`app.Modules` holds this wiring by package or project name. App modules declare what they need the same way; every service that references the project, directly or transitively, gets it:

```csharp
var app = builder.AddCoworkeeApp("myapp");
var stripe = builder.AddConnectionString("stripe");
app.Modules.Add("MyApp.Billing", (app, service) => service.WithReference(stripe));
app.AddProjects();
```

Register modules before adding the services. `app.Modules[CoworkeeModules.Search] = ...` replaces a built-in wiring, `app.Modules.Remove(...)` drops it.

## Your own infrastructure

Every piece can be configured, replaced or switched off:

```csharp
builder.AddCoworkeeApp("myapp", options =>
{
    options.ConfigurePostgres(postgres => postgres.WithPgAdmin())
        .ConfigureRedis(redis => redis.WithLifetime(ContainerLifetime.Persistent))
        .ConfigureMail(mail => mail.WithLifetime(ContainerLifetime.Persistent))
        .ConfigureSearch(search => search.WithEnvironment("ES_JAVA_OPTS", "-Xmx1g"))
        .ConfigureKeycloak(keycloak => keycloak.WithLifetime(ContainerLifetime.Persistent));

    // services with Coworkee.Search.Elasticsearch get no Elasticsearch
    options.Without(CoworkeeModules.Search);
}).AddProjects();
```

| Option | Instead of |
|---|---|
| `UseDatabase(resource)` | the database container; any resource with a connection string, e.g. `builder.AddConnectionString("myapp")` |
| `UseSqlServer(configure)` | Postgres: a SQL Server container (`app.SqlServer`), or with `UseDatabase` a SQL Server of your own |
| `UseSqlite(path)` | Postgres: a SQLite file, `.data/<name>.db` next to `src` unless given; no container |
| `UseRedis(resource)` | the Redis container |
| `UseSearch(resource)` | the container of the search engine (Elasticsearch, OpenSearch or Meilisearch) |
| `UseMail(endpoint)` | Mailpit; the SMTP endpoint of another resource |
| `UseKeycloak(resource, ...)` | the Keycloak container; your Keycloak gets the realm |

`UseSqlServer` and `UseSqlite` also set `Coworkee:Database:Provider` on the services; the migrations of the app must be made for that provider (see [Database providers](../fundamentals/persistence.md#database-providers)).

The services get your own resources under the names they expect (`ConnectionStrings:myapp`, `redis`, `elasticsearch`, `opensearch`, `meilisearch`). Coworkee does not wait for them; add `WaitFor` through `options.Configure` if you need it.

```csharp
// production: the connection string comes from configuration (ConnectionStrings:myapp) or is asked for on deploy
var database = builder.AddConnectionString("myapp");
builder.AddCoworkeeApp("myapp", options => options.UseDatabase(database)).AddProjects();
```

## Dashboard

When the app host runs locally in Development, the migrations resource has two commands:

- **Re-run migrations** starts the migrations project again: new migrations and the demo data seed.
- **Reset database** drops the app database after a confirmation and runs the migrations again. It is only offered for the built-in Postgres container, never for SQL Server, SQLite or a supplied database and never outside Development.

The web resource links to the **API docs** (`/api-docs`, the developer portal or the default reference UI) and, when an API uses `Coworkee.BackgroundJobs`, to the Hangfire dashboard (**Jobs**, `/admin/jobs`). Mailpit shows its inbox as **Mailpit UI**.

![The Aspire dashboard of the app with its resources](../assets/screenshots/aspire-dashboard-light.webp){ .shot loading=lazy }

## Service addresses

Every service of the app gets the addresses of the others under `Coworkee:Services:<resource>`:

- the Aspire dashboard (`dashboard`) and the Hangfire dashboard (`jobs`)
- each project (`myapp-api`, `myapp-auth`, `myapp-web`, with `HealthPath` `/health`)
- every container with an http endpoint (`mail`, `pgadmin`, `keycloak`, ...), also resources added after `AddCoworkeeApp`

Inject them as `IOptionsMonitor<CoworkeeServicesOptions>`. The admin page **Services** shows them with their live state (see [Settings](../modules/settings.md#services)). A deployment lists the public addresses of its tools there; you add further ones in appsettings.

For its tools the app host also passes the name the page shows (`Title`: *Grafana*, *Redis Commander*, *RabbitMQ*, ...). A tool behind a sign-in proxy is listed with the address of its proxy (`rediscommander-signin`), never with the one that bypasses it. The Aspire dashboard follows the same rule: while a proxy guards Redis Commander or RedisInsight, the Redis container shows no *Manage* link straight to them.

### The Aspire dashboard on the Services page

As long as the Aspire dashboard answers, the Services page shows it at the top as a highlighted card with an **Open dashboard** button, separate from the tiles. The app host passes its address as `Coworkee:Services:dashboard` (`CoworkeeServicesOptions.Dashboard`):

| Where the app runs | Address of the dashboard |
|---|---|
| Local run (`coworkee run`, F5, `aspire run`) | the app host's `ASPNETCORE_URLS` (the `applicationUrl` of its launch profile), https first, with the browser token: `https://localhost:17100/login?t=…`, so the link signs in like the one on the console. Without `ASPNETCORE_URLS` Aspire picks a random port and the services get no address. |
| Azure Container Apps (`coworkee deploy azure`) | Aspire 17 runs the dashboard as a component of the Container Apps environment (`aspire-dashboard`, on by default, off with `WithDashboard(false)` or `AsExpress()`): `https://aspire-dashboard.ext.<default domain of the environment>`, the address Aspire prints after a deployment. The container apps get it from the environment's output; Azure asks for an Azure sign-in with access to the environment before it opens. |
| Docker Compose | not shown: the dashboard container (`compose-dashboard`) publishes port 18888 on a random port of the host, with no public address (`docker compose port compose-dashboard 18888` names it). |
| Kubernetes | not shown: the chart's dashboard (`k8s-dashboard-service`, port 18888) is a cluster-internal service; `kubectl port-forward` reaches it. |

Behind a reverse proxy of your own, set the address yourself and the card appears:

```json
{ "Coworkee": { "Services": { "dashboard": { "Url": "https://dashboard.example.com" } } } }
```

The api asks the dashboard at most every 30 seconds, with a timeout of 1.5 seconds, so the page never waits for it. Any answer below 500 counts, including a redirect to its sign-in. A dashboard that does not answer is not shown.

If the app host has an AspireUI, the apps and stacks you host *yourself* with it appear on the same page. All you need is `builder.AddAspireUI().WithRetrieveApi()`: the app host then passes the address and the key to every service as `Coworkee:AspireUI:Url` and `ApiKey`. When the key given to `WithRetrieveApi(...)` is a parameter, it stays a reference and is never resolved to a string; a literal key is passed as text.

The app host uses the first AspireUI with the retrieve API and ignores one without it. A published app gets nothing, so set `Coworkee:AspireUI` in its appsettings. Services find the apps and stacks through `IServiceDirectory` (see [Settings](../modules/settings.md#service-directory)).

![The Services page with the Aspire dashboard card and the tiles of the tools (Aubergine)](../assets/screenshots/services-aubergine-light.webp){ .shot loading=lazy }

## Typed settings

You set values through the configuration tree, not through strings:

```csharp
api.WithSetting(s => s.Coworkee.Storage.Provider, "S3")
   .WithSetting(s => s.Coworkee.Settings.Defaults["Mail.Smtp.Host"], "smtp.example.com")
   .WithSettings(s => s.Coworkee.Bff.ForwardedPrefixes, "/admin/jobs", "/hubs");
```

`s => s.Coworkee.Bff.Scopes[0]` becomes the environment variable `Coworkee__Bff__Scopes__0`. Values can be strings, numbers, booleans, endpoint references, reference expressions or parameters. `CoworkeeSettings` mirrors the real options classes from `Coworkee.Contracts.Configuration`, so a renamed property breaks the build of the app host, not the running app.

## Keycloak

`UseKeycloak` adds a Keycloak container with a realm named after the app:

- a confidential client `{name}-auth` whose secret is a generated parameter (`{name}-keycloak-client-secret`),
- the users you list, each with its `Password`; users without one share a generated password (`{name}-keycloak-user-password`, shown in the dashboard and kept in the user secrets of the app host). `KeycloakUser.Roles` are realm roles, created when missing; every client of the realm gets them in the `roles` claim.

`Realm` sets the name of the realm (default: the app's name) and `DisplayName` the text on the button of the sign-in page (default *Keycloak*). With `TrustEmail` (default `true`) the realm's email addresses count as verified, so a sign-in is linked to the local account with the same email.

The realm is brought up to date on **every start**, once Keycloak is healthy and before the auth server starts. A missing realm is created. An existing one (kept in the data volume) gets the current client secrets, redirect addresses, users and passwords through the admin API. A changed secret parameter or password therefore takes effect with the next start, and users or clients you added in the Keycloak console stay. The resource log of Keycloak says `Realm myapp is up to date: clients ..., users ...`.

The auth server gets the provider settings and offers **Sign in with Keycloak**. `LoginMode` decides whether people sign in either way, only externally or only internally. It is the default of the setting `Auth.LoginMode`, which applies until administrators choose the sign-in methods at runtime (`Auth.SignInMethods`, see [Sign-in methods at runtime](../security/registration.md#sign-in-methods-at-runtime)). `Port` fixes the host port if you want a stable URL.

Google, Microsoft, GitHub and the other sign-in providers have methods of their own (`options.UseGoogleSignIn()`, ...), see [Sign-in providers](../security/sign-in-providers.md#with-the-aspire-app-host).

The setting is served by the api hosts, so it has to be defined there too. They therefore get `Coworkee:Auth:External:Mode` and the display name of the provider as well. The client secret and the other provider settings stay with the auth server.

Browsers send the cookies of `localhost` to every port, so Keycloak gets the cookies of all local apps too. Over HTTPS Keycloak uses HTTP/2, where it accepts only 8 KB of request headers by default and answers **431 Request Header Fields Too Large** beyond that. The container therefore gets `QUARKUS_HTTP_LIMITS_MAX_HEADER_LIST_SIZE=65536`, the 64 KB it accepts over HTTP/1.1. If the browser still shows 431, delete the `localhost` cookies of other apps; the auth server and the web app (Kestrel) accept 32 KB.

### Sign-in page in the app's design

Keycloak's own sign-in page looks like the app: the colors of the default theme (light and dark), its logo (or `LogoUrl`), the app's `DisplayName` above the form and the layout and media of `SignIn` (card, split or slide). For this Coworkee writes a login theme `coworkee-{name}`, a child of Keycloak's `keycloak.v2` theme with a stylesheet, a small script and the title message. It has no templates of its own, so it keeps working with newer Keycloak versions.

- The app host mounts `src/MyApp.AppHost/.coworkee/keycloak-themes` as `/opt/keycloak/themes` into the Keycloak container (the template's `.gitignore` leaves `.coworkee/` out). On the first start it writes the theme there, with the Ocean colors and the options of `AddCoworkeeApp`; paths like `/logo.svg` or `/media/welcome.mp4` become addresses of the web app. If the folder cannot be written, a warning is logged and the realm is set up anyway.
- Every start sets the realm's `loginTheme`, `displayName` and `displayNameHtml`, for a new realm and for one kept in the data volume.
- The api hosts get `Coworkee:Keycloak:ThemeDirectory`, `ThemeName`, `AppName`, `LogoUrl` and `BaseUrl` (the web app). They rewrite the theme at start, on *Apply to Keycloak*, and a second after an administrator saves the *Sign-in page* design or a theme change is committed (saving a theme, making another one the default). See [Theming](../modules/theming.md#keycloak-sign-in-page).
- `start-dev` does not cache themes, so a change shows with the next page load.

Turn it off with `options.UseKeycloak(k => k.LoginTheme = false)`. Then there is no mount and no theme, and the realm keeps the theme it has (Keycloak falls back to its own when the folder is gone). A Keycloak of your own (`UseKeycloak(resource, ...)`) gets the realm's display name but no theme; mount the folder yourself if you want it.

### Other clients and the users

Other resources of the app host can sign in through the same realm and reuse its users, for example a dashboard with OpenID Connect:

```csharp
var app = builder.AddCoworkeeApp("myapp", options => options.UseKeycloak(k => k.Users.AddRange(users))).AddProjects();
var grafana = builder.AddContainer("grafana", "grafana/grafana").WithHttpEndpoint(targetPort: 3000);
var client = app.AddKeycloakClient("myapp-grafana", [ReferenceExpression.Create($"{grafana.GetEndpoint("http")}/login/generic_oauth")]);
grafana.WithEnvironment("GF_AUTH_GENERIC_OAUTH_CLIENT_ID", client.ClientId)
    .WithEnvironment("GF_AUTH_GENERIC_OAUTH_CLIENT_SECRET", client.Secret)
    .WithEnvironment("GF_AUTH_GENERIC_OAUTH_AUTH_URL", ReferenceExpression.Create($"{app.KeycloakAuthority}/protocol/openid-connect/auth"));
```

| Member of `CoworkeeApp` | |
|---|---|
| `AddKeycloakClient(clientId, redirectUris?, secret?)` | another confidential client of the realm; without a secret a generated one (`{clientId}-secret`), without redirect addresses any local address |
| `KeycloakClients` | the clients of the realm, the auth server's first |
| `KeycloakAuthority` | issuer address of the realm, `{keycloak}/realms/{realm}` |
| `KeycloakUsers`, `KeycloakPassword(user)` | the users and each one's password as reference expression, e.g. for the local login of another resource |

Call them after `UseKeycloak` and `AddAuthServer` (or `AddProjects`).

### AspireUI

[![AspireUI](../assets/brands/aspireui.svg){ .cw-product-logo }](https://fgilde.github.io/AspireUI/)

[AspireUI](https://fgilde.github.io/AspireUI/) signs in at the app's auth server with one call after `AddAuthServer` (or `AddProjects`); the administrators of the system tenant become AspireUI admins:

```csharp
using Nextended.Aspire.Hosting.AspireUI;

var app = builder.AddCoworkeeApp("myapp").AddProjects();
builder.AddAspireUI().WithCoworkeeSignOn(app);
```

The call registers the client `{app}-{resource}` at the auth server with the redirect address `/api/auth/sso/callback` and uses the `role` claim for the groups. With Keycloak on, the auth server sends you on to Keycloak, as it does for the app. AspireUI only fills settings that are still empty, so the call also forces the app host's settings (`ASPIREUI_SET_FORCE`). Otherwise a data volume from an earlier client would keep the old sign-in.

![AspireUI signed in through the app: the app host as a stack](../assets/screenshots/aspireui-stacks-dark.webp){ .shot loading=lazy }

### Tools sign in at the auth server

Grafana, WebDataStudio, AspireUI, Open WebUI, Midway and the sign-in proxies of Kibana, Redis Commander, RedisInsight, Prometheus and Uptime Kuma (`{tool}-signin`, [oauth2-proxy](https://oauth2-proxy.github.io/oauth2-proxy/)) sign in at the app's auth server, with or without Keycloak. Each gets a confidential client `{app}-{tool}` that is not in the launcher and lets in only the administrators of the system tenant (`SystemAdministratorsOnly`); they are admins of the tool. The local administrator login of each tool stays.

Two tools work differently:

- **PDF tools.** Their sign-in proxy (`stirlingpdf-signin`) is for users. Its client has `Permission = "PdfTools.Use"` (`AuthClientOptions.Permission`), and the auth server lets in users of every tenant who hold that permission. It checks the database again at every sign-in and refresh, so a revoked permission takes effect at the next refresh even without Redis. A client with both `Permission` and `SystemAdministratorsOnly` requires both ([PDF tools](stirling-pdf.md#sign-in)).
- **RabbitMQ.** The management UI signs in itself with a public client (see [RabbitMQ](#rabbitmq)).

A tool behind a proxy has no address of its own: the dashboard links to the proxy, and a deployment publishes only the proxy.

The sign-in proxies (and SigNoz's) ask for a refresh token and refresh the session at the auth server every five minutes. For a client with `SystemAdministratorsOnly` the auth server refuses the refresh to anyone who is no longer an administrator of the system tenant. Whoever loses the role or the account therefore loses the tool's session within minutes, not only after the cookie's seven days.

While the app host runs, the auth server uses the browser's address as its issuer (`Coworkee:Auth:Issuer`). With `Coworkee:Auth:DynamicBackchannel` it gives containers token, user info and keys at the address they asked by, so the containers reach it over the container network and the browser over the host. A deployment uses the public address for both.

![Every tool starts at the sign-in page of the app (the auth server), here dark](../assets/screenshots/tools-signin-dark.webp){ .shot loading=lazy }

### Open WebUI

[Open WebUI](https://openwebui.com/) is a chat in the browser over the models of an Ollama container:

```csharp
var ollama = builder.AddOllama("ollama");
app.AddOpenWebUI(ollama);
```

The app's administrator signs in locally (`WEBUI_ADMIN_EMAIL`); nobody can sign up through the form. With the auth server, the administrators of the system tenant sign in through it as admins of Open WebUI (client `{app}-openwebui`, PKCE). The settings come from the app host (`ENABLE_PERSISTENT_CONFIG=false`), because Open WebUI would otherwise keep the addresses of its first start in its database. The data is in the volume `{app}-openwebui-data`.

`coworkee new --ai-provider ollama --open-web-ui` (template option `openWebUI`) adds the call; `coworkee deploy --without openwebui` leaves it out of a deployment.

![Open WebUI with llama3.2 from the Ollama of the app host](../assets/screenshots/openwebui-chat-light.webp){ .shot loading=lazy }

### AspireUI in a generated app

`coworkee new --aspire-ui` (template option `aspireUI`, off by default) adds AspireUI as a tool of the app: the code in `src/MyApp.AppHost/AppHost.cs`, the package reference `Nextended.Aspire.Hosting.AspireUI` in the app host and a section in `LOGIN.md`. The Studio shows the option next to Grafana and WebDataStudio; the preset *Everything* switches it on.

`WithCoworkee(app)` does more than `WithCoworkeeSignOn`:

- The app's administrator (`options.Administrator`, in a deployment the deploy parameters) signs in locally.
- The data volume is the app's own (`{app}-aspireui-data`).
- A deployment gives it a public address (`{app}-aspireui-url`).
- With an auth server it adds the sign-on above.

```csharp
if (app.Deploys(CoworkeeTools.AspireUI))
{
    var aspireUi = builder.AddAspireUI().WithCoworkee(app).WithRetrieveApi();
    if (builder.ExecutionContext.IsRunMode)
    {
        aspireUi.WithSeedFromDirectory(builder.AppHostDirectory);
    }
}
```

## Publishing

`coworkee deploy compose|azure|k8s` publishes the app host for Docker Compose, Azure Container Apps or Kubernetes. Public addresses, token certificates, the first administrator and the mail server become parameters, and there are no demo users. The tools of the app host (Keycloak, Grafana, WebDataStudio, LibreTranslate, Ollama, Open WebUI, Kibana, AspireUI) are deployed too, unless you switch them off with `DeployTool` or `coworkee deploy --without`.

`PublishToDockerCompose(configure)` still configures the Compose environment (`compose => compose.WithDashboard(false)`). If the app host adds an environment itself before `AddCoworkeeApp`, it replaces the one of `Coworkee:Deploy:Target`. Everything else, including what has been verified, is in [Deployment](deployment.md).
