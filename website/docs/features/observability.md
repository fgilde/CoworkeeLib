---
title: ".NET Aspire hosting with Grafana and dev tools"
description: "One AddCoworkeeApp call wires databases, Redis, Mailpit, Elasticsearch and Keycloak in the .NET Aspire app host, with Grafana dashboards and a database browser."
---

# Aspire and observability

```csharp title="MyApp.AppHost/AppHost.cs"
var builder = DistributedApplication.CreateBuilder(args);

builder.AddCoworkeeApp("myapp", options =>
{
    options.DisplayName = "MyApp";
    options.UseGrafana();
    options.UseWebDataStudio();
}).AddProjects();

builder.Build().Run();
```

That is a complete app host. `AddProjects()` finds the referenced projects by name (`*_Migrations`, `*_Auth`, `*_Api`, `*_Worker`, `*_Web`, `*_AirWorks`, `*_ElsaStudio`) and sets up each one for its role. A generated app calls `AddMigrations`, `AddAuthServer`, `AddApi` and `AddWeb` one by one instead. Either way the API gets its token authority, the web app gets its OIDC client at the auth server, and the migrations run before anything else uses the database. If a project's name fits none of these patterns, you add it with one more line, as Sharemee does for its processing worker: `app.AddWorker<Projects.Shareme_Processing_Host>("processing")`.

## Containers from the packages

Coworkee reads which packages each service uses and starts only the containers they need:

| Package in the service | It gets |
|---|---|
| `Coworkee.Infrastructure` | the app database; waits for the migrations |
| `Coworkee.Realtime` | Redis as SignalR backplane and for cache invalidation (`WithoutRedis()` leaves it out) |
| `Coworkee.Mailing` | Mailpit with a web inbox |
| `Coworkee.Storage` | the shared folder `.data/blobs` |
| `Coworkee.Search.Elasticsearch` | Elasticsearch |
| `Coworkee.Search.OpenSearch` | OpenSearch |
| `Coworkee.Search.Meilisearch` | Meilisearch |

PostgreSQL is the default. `UseSqlServer()` switches to SQL Server, `UseSqlite()` to a file next to `src`, without a container. `UseKeycloak(...)` adds Keycloak with a realm named after the app and a sign-in page in its colors. Anything can be tuned (`ConfigurePostgres`, `ConfigureRedis`) or replaced with your own resource (`UseDatabase`, `UseRedis`, `UseSearch`).

You can add more containers:

- `UseLibreTranslate([...])` for [machine translation](localization.md)
- `coworkee new --ai-provider ollama` puts an Ollama container into the app host. It pulls the model for the [assistant](../modules/ai.md), and you need no API key. `app.AddOpenWebUI(ollama)` adds [Open WebUI](../hosting/aspire.md#open-webui), a chat with its models.
- `UseKibana()` puts [Kibana](../hosting/aspire.md#kibana) next to Elasticsearch

Your own single-page apps get a client at the auth server with `app.AddSpaClient(...)` ([single-page apps](../hosting/aspire.md#single-page-apps)).

## Grafana and WebDataStudio

![Grafana overview dashboard with requests per second, errors, latency and log volume per service](../assets/screenshots/grafana-overview-dark.webp){ .shot loading=lazy }

`UseGrafana()` brings Grafana with Prometheus, Loki, Tempo and an OpenTelemetry collector. The services keep reporting to the Aspire dashboard and also send the same telemetry to the collector. Six dashboards are provisioned on each start: Overview, .NET runtime, Database access (Entity Framework Core queries, connection pool, slowest spans), PostgreSQL server, App data (users, sign-ins, outbox, background jobs) and Logs and traces.

[![WebDataStudio](../assets/brands/webdatastudio.svg){ .cw-product-logo }](https://fgilde.github.io/WebDataStudio/)

`UseWebDataStudio()` opens the app database in the browser, with tables, SQL, charts and exports. On SQLite it mounts the database file.

`UseSigNoz()` adds SigNoz next to Grafana or instead of it: traces, metrics and logs in one UI, with dashboards for HTTP, the .NET runtime, the database and logs, and alert rules, all provisioned on each start. You have to turn it on yourself because ClickHouse needs 1–2 GB of memory. See [SigNoz](../hosting/observability.md#signoz).

In both tools you sign in with the app's administrator account, or through the app's auth server as an administrator of the system tenant. The same goes for AspireUI, Kibana and Open WebUI.

## AspireUI and the Services page

[![AspireUI](../assets/brands/aspireui.svg){ .cw-product-logo }](https://fgilde.github.io/AspireUI/)

AspireUI hosts further apps and stacks next to yours. With one call, the app's administrator can sign in, the administrators of the system tenant become AspireUI admins through the app's auth server, and AspireUI gets a public address in a deployment:

```csharp
builder.AddAspireUI().WithCoworkee(app).WithRetrieveApi();
```

Every service knows the addresses of the others, plus the Aspire and Hangfire dashboards, Mailpit and any container with a web endpoint. The admin page *Services* shows them as tiles and checks them every ten seconds; with `WithRetrieveApi()` the AspireUI apps join the list.

![The Services admin page with tiles for each service, its address and whether it is running](../assets/screenshots/services-dark.webp){ .shot loading=lazy }

## Deployment

`coworkee deploy compose|azure|k8s` publishes the app host for Docker Compose, Azure Container Apps or Kubernetes, with the tools of the app host (Keycloak, Grafana, SigNoz, WebDataStudio, LibreTranslate, Ollama, AspireUI, Kibana, Open WebUI) and a public address for each of them; `--without grafana` leaves one out. See [Deployment](../hosting/deployment.md).

**Status:** Docker Compose is verified with a generated app; the output for Azure Container Apps and Kubernetes builds and validates, but has not been used for a real deployment yet. Running more than one instance needs Redis and a shared Data Protection key ring.

Reference: [Aspire app host](../hosting/aspire.md), [Deployment](../hosting/deployment.md), [Grafana and WebDataStudio](../hosting/observability.md), [scaling out with Redis](../hosting/redis.md), [AspireUI](../hosting/aspire.md#aspireui).
