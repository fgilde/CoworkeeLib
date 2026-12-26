---
title: ".NET Aspire-Hosting mit Grafana und Dev-Tools"
description: "Ein Aufruf von AddCoworkeeApp verbindet im .NET Aspire-AppHost Datenbank, Redis, Mailpit, Elasticsearch und Keycloak, dazu Grafana und ein Datenbank-Browser."
---

# Aspire und Observability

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

Das ist ein vollständiger AppHost. `AddProjects()` findet die referenzierten Projekte am Namen (`*_Migrations`, `*_Auth`, `*_Api`, `*_Worker`, `*_Web`, `*_AirWorks`, `*_ElsaStudio`) und richtet jedes für seine Rolle ein. Eine generierte App ruft stattdessen `AddMigrations`, `AddAuthServer`, `AddApi` und `AddWeb` einzeln auf. In beiden Fällen bekommt die API ihre Token-Authority, die Web-App ihren OIDC-Client am Auth-Server, und die Migrationen laufen, bevor etwas anderes die Datenbank nutzt. Passt der Name eines Projekts zu keinem dieser Muster, fügst du es mit einer weiteren Zeile hinzu, wie Sharemee seinen Processing-Worker: `app.AddWorker<Projects.Shareme_Processing_Host>("processing")`.

## Container aus den Paketen

Coworkee liest, welche Pakete ein Dienst verwendet, und startet nur die Container, die er braucht:

| Paket im Dienst | Er bekommt |
|---|---|
| `Coworkee.Infrastructure` | die App-Datenbank; wartet auf die Migrationen |
| `Coworkee.Realtime` | Redis als SignalR-Backplane und für die Cache-Invalidierung (`WithoutRedis()` lässt es weg) |
| `Coworkee.Mailing` | Mailpit mit Posteingang im Browser |
| `Coworkee.Storage` | den gemeinsamen Ordner `.data/blobs` |
| `Coworkee.Search.Elasticsearch` | Elasticsearch |
| `Coworkee.Search.OpenSearch` | OpenSearch |
| `Coworkee.Search.Meilisearch` | Meilisearch |

Standard ist PostgreSQL. `UseSqlServer()` wechselt zu SQL Server, `UseSqlite()` zu einer Datei neben `src`, ohne Container. `UseKeycloak(...)` fügt Keycloak mit einem nach der App benannten Realm und einer Anmeldeseite in ihren Farben hinzu. Alles lässt sich anpassen (`ConfigurePostgres`, `ConfigureRedis`) oder durch eine eigene Ressource ersetzen (`UseDatabase`, `UseRedis`, `UseSearch`).

Weitere Container kannst du dazunehmen:

- `UseLibreTranslate([...])` für die [maschinelle Übersetzung](localization.md)
- `coworkee new --ai-provider ollama` legt einen Ollama-Container in den AppHost. Er lädt das Modell für den [Assistenten](../modules/ai.md), und du brauchst keinen API-Schlüssel. `app.AddOpenWebUI(ollama)` ergänzt [Open WebUI](../hosting/aspire.md#open-webui), einen Chat mit dessen Modellen.
- `UseKibana()` stellt [Kibana](../hosting/aspire.md#kibana) neben Elasticsearch

Eigene Single-Page-Apps bekommen mit `app.AddSpaClient(...)` einen Client am Auth-Server ([Single-Page-Apps](../hosting/aspire.md#single-page-apps)).

## Grafana und WebDataStudio

![Grafana-Übersichtsdashboard mit Anfragen pro Sekunde, Fehlern, Latenz und Logvolumen je Dienst](../assets/screenshots/grafana-overview-dark.webp){ .shot loading=lazy }

`UseGrafana()` fügt Grafana hinzu, mit Prometheus, Loki, Tempo und einem OpenTelemetry Collector. Die Dienste melden weiter an das Aspire-Dashboard und schicken dieselbe Telemetrie zusätzlich an den Collector. Bei jedem Start werden sechs Dashboards eingespielt: Overview, .NET runtime, Database access (Abfragen von Entity Framework Core, Connection-Pool, langsamste Spans), PostgreSQL server, App data (Benutzer, Anmeldungen, Outbox, Hintergrundjobs) sowie Logs and traces.

[![WebDataStudio](../assets/brands/webdatastudio.svg){ .cw-product-logo }](https://fgilde.github.io/WebDataStudio/)

`UseWebDataStudio()` öffnet die App-Datenbank im Browser, mit Tabellen, SQL, Diagrammen und Exporten. Bei SQLite hängt es die Datenbankdatei ein.

`UseSigNoz()` fügt SigNoz neben Grafana oder statt Grafana hinzu: Traces, Metriken und Logs in einer Oberfläche, mit Dashboards für HTTP, die .NET-Laufzeit, die Datenbank und Logs sowie Alarmregeln, alles bei jedem Start angelegt. Du musst es selbst einschalten, weil ClickHouse 1–2 GB Speicher braucht. Siehe [SigNoz](../hosting/observability.md#signoz).

Bei beiden meldest du dich mit dem Administratorkonto der App an oder über den Auth-Server der App als Administrator des System-Mandanten. Dasselbe gilt für AspireUI, Kibana und Open WebUI.

## AspireUI und die Seite Dienste

[![AspireUI](../assets/brands/aspireui.svg){ .cw-product-logo }](https://fgilde.github.io/AspireUI/)

AspireUI hostet weitere Apps und Stacks neben deiner. Nach einem einzigen Aufruf kann sich der Administrator der App anmelden, die Administratoren des System-Mandanten sind über den Auth-Server der App AspireUI-Admins, und AspireUI bekommt im Deployment eine öffentliche Adresse:

```csharp
builder.AddAspireUI().WithCoworkee(app).WithRetrieveApi();
```

Jeder Dienst kennt die Adressen der anderen, dazu Aspire- und Hangfire-Dashboard, Mailpit und jeden Container mit Web-Endpunkt. Die Administrationsseite *Dienste* zeigt sie als Kacheln und prüft sie alle zehn Sekunden; mit `WithRetrieveApi()` kommen die Apps von AspireUI dazu.

![Die Administrationsseite Dienste mit einer Kachel je Dienst, seiner Adresse und ob er läuft](../assets/screenshots/services-dark.webp){ .shot loading=lazy }

## Deployment

`coworkee deploy compose|azure|k8s` veröffentlicht den AppHost für Docker Compose, Azure Container Apps oder Kubernetes, mit den Tools des AppHosts (Keycloak, Grafana, SigNoz, WebDataStudio, LibreTranslate, Ollama, AspireUI, Kibana, Open WebUI) und einer öffentlichen Adresse für jedes; `--without grafana` lässt eines weg. Siehe [Deployment](../hosting/deployment.md).

**Stand:** Docker Compose ist mit einer generierten App geprüft; die Ausgaben für Azure Container Apps und Kubernetes lassen sich bauen und validieren, ein echtes Deployment gab es damit aber noch nicht. Für mehr als eine Instanz brauchst du Redis und einen gemeinsamen Data-Protection-Schlüsselring.

Referenz: [Aspire-AppHost](../hosting/aspire.md), [Deployment](../hosting/deployment.md), [Grafana und WebDataStudio](../hosting/observability.md), [Skalieren mit Redis](../hosting/redis.md), [AspireUI](../hosting/aspire.md#aspireui).
