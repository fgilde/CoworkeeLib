# Grafana und WebDataStudio

[![WebDataStudio](../assets/brands/webdatastudio.svg){ .cw-product-logo }](https://fgilde.github.io/WebDataStudio/)

Zwei Entwicklungstools laufen im Aspire-AppHost neben der App, in einer neuen App sind beide standardmäßig eingeschaltet:

- **Grafana** mit Prometheus, Loki, Tempo und einem OpenTelemetry-Collector: Metriken, Logs und Traces jedes Dienstes, die App-Datenbank und fertige Dashboards.
- **WebDataStudio**: die App-Datenbank im Browser, mit Tabellen, SQL, Diagrammen und Exporten.

An beiden meldest du dich mit dem Administrator der App an (dieselbe E-Mail und dasselbe Passwort wie in der App, siehe `LOGIN.md`). Die Administratoren des System-Mandanten können sich auch am Auth-Server der App anmelden (über [Keycloak](../security/authentication.md), wenn es an ist). Die Tools kommen aus den Paketen `Nextended.Aspire.Hosting.Grafana` und `Nextended.Aspire.Hosting.WebDataStudio`, die `Coworkee.Aspire` mitbringt.

![Grafana-Übersichtsdashboard](../assets/screenshots/grafana-overview-dark.webp)

## Was du bekommst

| Ressource | Aufgabe |
|---|---|
| `grafana` | Grafana mit den Datenquellen Prometheus, Loki, Tempo und *App database* und den Dashboards in einem Ordner mit dem Namen der App |
| `prometheus` | Metriken der Dienste, vom Collector geschickt (7 Tage) |
| `loki` | Logs der Dienste |
| `tempo` | Traces der Dienste, mit Verweisen auf ihre Logs |
| `otel-collector` | nimmt OTLP der Dienste an und gibt es an Prometheus, Loki und Tempo weiter |
| `postgres-exporter` | Metriken des Postgres-Servers (nur mit Postgres) |
| `webdatastudio` | WebDataStudio mit der Verbindung `MYAPP` zur App-Datenbank |

Mit einem Auth-Server im AppHost kannst du auch die eigene Weboberfläche von Prometheus öffnen. Sie liegt hinter einem Anmelde-Proxy (`prometheus-signin`, [oauth2-proxy](https://oauth2-proxy.github.io/oauth2-proxy/)) für die Administratoren des System-Mandanten. Die Seite Dienste führt sie als *Prometheus* auf, und ein Deployment veröffentlicht den Proxy (Docker Compose `127.0.0.1:8102`), außer mit `coworkee deploy --without prometheus`.

Hat die App einen Redis-Container, bekommt WebDataStudio auch dorthin eine Verbindung (`REDIS`). Im [Systemstatus](../features/blazor-ui.md#systemstatus) verlinkt die Karte Datenbank WebDataStudio und die Karte Cache WebDataStudio, Redis Commander und RedisInsight ([Redis](redis.md#redis-commander-und-redisinsight)).

Die Dienste senden weiter an das Aspire-Dashboard. Die erzeugten Service-Defaults schicken dieselben Metriken, Logs und Traces zusätzlich an den Collector (Einstellung `GRAFANA_OTLP_ENDPOINT`, die der AppHost setzt). Außerdem erfassen sie die Meter von Entity Framework Core und Npgsql.

![Prometheus hinter seinem Anmelde-Proxy: Anfragen pro Sekunde je Dienst](../assets/screenshots/prometheus-light.webp){ .shot loading=lazy }

### Dashboards

| Dashboard | Inhalt |
|---|---|
| Overview | Anfragen pro Sekunde, Server- und Client-Fehler, p95-Latenz, laufende Anfragen, Realtime-Verbindungen (SignalR); Verkehr, Statuscodes und Latenz je Dienst; meistgenutzte und langsamste Endpunkte; ausgehende Aufrufe; Log-Volumen, langsamste Traces, Warnungen und Fehler |
| .NET runtime | CPU, Working Set, GC-Heap, Allokationsrate, GC-Pausen und -Sammlungen, Threadpool, Lock-Konflikte, Ausnahmen nach Typ, JIT |
| Database access | Abfragen, SaveChanges und aktive Kontexte von Entity Framework Core, Cache kompilierter Abfragen, Konkurrenz- und Wiederholungsfehler; Befehlsdauer, Verbindungspool, langsamste Datenbank-Spans |
| PostgreSQL server | Verbindungen, Größe, Cache-Trefferquote, Deadlocks, Transaktionen und Zeilen je Datenbank (nur Postgres) |
| App data | Benutzer, aktive Benutzer, Anmeldungen heute und in dieser Woche, Mandanten, Rollen, Anmeldungen und neue Benutzer im Zeitverlauf, letzte Anmeldungen, Benutzer je Rolle, offene und fehlschlagende Outbox-Nachrichten, Ereignisse durch die Outbox, Hintergrundjobs nach Status, offene und fehlgeschlagene Jobs (Postgres und SQL Server) |
| Logs and traces | alle Logs mit Filtern für Dienst, Level und Text, Log-Volumen je Dienst, Traces mit Fehlern, langsamste Traces |

Jedes Dashboard lässt sich nach Dienst filtern und verweist auf die anderen. Die Dashboards werden bei jedem Start neu bereitgestellt; speichere deshalb eine Kopie (*Save as*), wenn du eine eigene Fassung behalten willst.

![Dashboard App data](../assets/screenshots/grafana-app-data-light.webp)

![Dashboard .NET runtime](../assets/screenshots/grafana-runtime-light.webp)

![Dashboard Database access](../assets/screenshots/grafana-database-dark.webp)

![Dashboard Logs and traces](../assets/screenshots/grafana-logs-dark.webp)

![Dashboard PostgreSQL server](../assets/screenshots/grafana-postgres-light.webp)

![WebDataStudio mit der App-Datenbank](../assets/screenshots/webdatastudio-dark.webp)

## Anmeldung

| | Lokale Anmeldung | Auth-Server der App |
|---|---|---|
| Grafana | E-Mail und Passwort des Administrators, als Grafana-Server-Admin | *Sign in with MyApp*: Administratoren des System-Mandanten, als Grafana-Admins |
| WebDataStudio | E-Mail und Passwort des Administrators, als Studio-Admin | die Schaltfläche der App: Administratoren des System-Mandanten, als Studio-Admins |

Der erzeugte AppHost liest den Administrator aus `src/MyApp.Migrations/DemoUsers.cs`, der Datei, die auch der Seed und der Keycloak-Realm lesen:

```csharp
var administrator = DemoUsers.All.First(u => u.IsAdmin);
options.Administrator = new(administrator.Email, administrator.Password);
```

Ohne `options.Administrator` bekommen beide Tools den Benutzer `admin` mit einem generierten Passwort: dem Parameter `myapp-admin-password` im Aspire-Dashboard.

Mit einem Auth-Server im AppHost bekommt jedes Tool dort einen vertraulichen Client (`myapp-grafana`, `myapp-webdatastudio`) mit seiner Redirect-Adresse, nicht im Launcher sichtbar. Der Auth-Server lässt nur Administratoren des System-Mandanten herein (`SystemAdministratorsOnly`), alle anderen bekommen `access_denied`. Wer sich auf diesem Weg anmeldet, ist also Admin des Tools, und ein Benutzer des Auth-Servers mit der E-Mail des Administrators ist derselbe Grafana-Benutzer.

Ist Keycloak an, leitet dich der Auth-Server wie bei der App zu Keycloak weiter; die Tools haben keine Clients im Realm. Die Container erreichen den Auth-Server über das Container-Netz, der Browser über dessen eigene Adresse, siehe [Tools melden sich am Auth-Server an](aspire.md#tools-melden-sich-am-auth-server-an).

## Ein- und ausschalten

### CLI

Beide Optionen sind an, solange du sie nicht abschaltest:

```bash
coworkee new Shop --grafana false --web-data-studio false
```

`coworkee options` beschreibt sie mit Vor- und Nachteilen.

### Studio

*Architektur* hat unter *Infrastruktur* je eine Karte; die Vorlagen *Business app*, *Collaboration*, *SaaS platform* und *Everything* schalten beide ein, *Local demo* nur WebDataStudio, *Minimal* keines. Die Container erscheinen in der Zusammenfassung rechts und auf der Prüfseite.

### Spezifikation

```json
{
  "name": "Shop",
  "options": {
    "grafana": true,
    "webDataStudio": false
  }
}
```

### AppHost

In einer bestehenden App schaltest du die Tools über die Zeilen in `src/MyApp.AppHost/AppHost.cs`. Zum Ausschalten löschst du die Zeile (oder rufst `WithoutGrafana()` / `WithoutWebDataStudio()` auf), zum Einschalten fügst du sie hinzu:

```csharp
var app = builder.AddCoworkeeApp("myapp", options =>
{
    var administrator = DemoUsers.All.First(u => u.IsAdmin);
    options.Administrator = new(administrator.Email, administrator.Password);
    options.UseGrafana();
    options.UseWebDataStudio();
});
```

`DemoUsers` braucht `using MyApp.Migrations;`. Beide Aufrufe akzeptieren einen Callback für die Ressource, z. B. `options.UseGrafana(grafana => grafana.WithDataVolume())` oder `options.UseWebDataStudio(studio => studio.WithReadOnly())`; danach sind `app.Grafana` und `app.WebDataStudio` die Resource-Builder.

Eine App, die vor diesen Optionen erzeugt wurde, braucht außerdem den zweiten Exporter in `MyApp.ServiceDefaults/Extensions.cs`, damit Grafana ihre Telemetrie bekommt:

```csharp
if (builder.Configuration["GRAFANA_OTLP_ENDPOINT"] is { Length: > 0 } grafana)
{
    // ein deployter Collector nimmt OTLP über HTTP, mit einem eigenen Pfad je Signal
    var http = builder.Configuration["GRAFANA_OTLP_PROTOCOL"] == "http/protobuf";
    Action<OtlpExporterOptions> Grafana(string signal) => o => (o.Endpoint, o.Protocol, o.Headers) = http
        ? (new Uri($"{grafana.TrimEnd('/')}/v1/{signal}"), OtlpExportProtocol.HttpProtobuf, string.Empty)
        : (new Uri(grafana), OtlpExportProtocol.Grpc, string.Empty);
    telemetry.WithLogging(l => l.AddOtlpExporter("grafana-logs", Grafana("logs"))).WithMetrics(m => m.AddOtlpExporter("grafana-metrics", Grafana("metrics")))
        .WithTracing(t => t.AddOtlpExporter("grafana-traces", Grafana("traces")));
}
```

`GRAFANA_OTLP_PROTOCOL` ist in einem Deployment `http/protobuf` (im lokalen Lauf gRPC). `telemetry` ist dabei der Builder von `builder.Services.AddOpenTelemetry()`, und der Exporter für das Aspire-Dashboard wird je Signal angehängt (`AddOtlpExporter()`) statt mit `UseOtlpExporter()`, das sich nicht mit einem zweiten Exporter verträgt.


## SigNoz

[![SigNoz](https://raw.githubusercontent.com/SigNoz/signoz/main/frontend/src/assets/Logos/signoz-brand-logo.svg){ .cw-product-logo }](https://signoz.io/)

`options.UseSigNoz()` fügt [SigNoz](https://signoz.io/) neben Grafana oder statt Grafana hinzu: Traces, Metriken und Logs jedes Dienstes in einer Oberfläche, mit Dashboards und Alerts. Standardmäßig ist es aus, weil sein ClickHouse 1–2 GB Arbeitsspeicher braucht. Es kommt aus dem Paket `Nextended.Aspire.Hosting.SigNoz`, das `Coworkee.Aspire` mitbringt.

```csharp
var app = builder.AddCoworkeeApp("myapp", options =>
{
    options.UseGrafana();      // bleibt der Standard
    options.UseSigNoz();       // optional, beide laufen auch zusammen
});
```

| Ressource | Aufgabe |
|---|---|
| `signoz` | SigNoz (Oberfläche, API, Alerts); legt bei jedem Start seinen Admin, die Dashboards und die Alert-Regeln an |
| `signoz-collector` | nimmt OTLP der Dienste an und schreibt nach ClickHouse |
| `signoz-clickhouse` | der Telemetriespeicher, mit ClickHouse Keeper darin (kein ZooKeeper-Container) |
| `signoz-signin` | oauth2-proxy vor SigNoz: die Anmeldung am Auth-Server der App (Apps mit Auth-Server) |

Die Dienste senden weiter an das Aspire-Dashboard und an Grafana. Die Service-Defaults senden dieselbe Telemetrie zusätzlich an SigNoz, über die Einstellungen `SIGNOZ_OTLP_ENDPOINT` und `SIGNOZ_OTLP_PROTOCOL`, die der AppHost nur setzt, wenn SigNoz läuft. Ohne `UseSigNoz()` startet davon nichts, und die Dienste exportieren nichts zusätzlich.

**Dashboards** (Tag `stack:aspire`, jedes nach Dienst filterbar):

- *HTTP services*: Anfragen, Fehlerquote und p50/p95/p99-Latenz je Dienst, Statuscodes, Routen, langsamste Endpunkte, ausgehende Aufrufe
- *.NET runtime*: CPU, Speicher, GC, Thread-Pool, Ausnahmen, Locks, JIT
- *Database calls*: Aufrufe, Latenz und Fehler je Dienst, langsamste Statements, Verbindungspool
- *Logs and traces*: Logs nach Level, die neuesten Fehler und fehlgeschlagenen Spans

![SigNoz: die Dienste der App mit Latenz, Fehlerquote und Operationen pro Sekunde](../assets/screenshots/signoz-services-dark.webp){ .shot loading=lazy }

![Das bereitgestellte Dashboard HTTP services](../assets/screenshots/signoz-http-dark.webp){ .shot loading=lazy }

![Die vier Dashboards mit dem Tag stack:aspire](../assets/screenshots/signoz-dashboards-dark.webp){ .shot loading=lazy }

**Alert-Regeln**: HTTP-Fehlerquote über 5 %, HTTP-p95 über 1 s, Datenbank-p95 über 500 ms, Fehler-Logs, Thread-Pool-Warteschlange. Die Regeln laufen über die Benachrichtigungsrichtlinien von SigNoz und schlagen deshalb sofort in der Oberfläche an. Wer benachrichtigt werden will, legt unter *Alerts → Configuration* einen Kanal und eine Richtlinie an.

Dashboards und Regeln werden angelegt, wenn sie fehlen. Ein gelöschtes kommt beim nächsten Start zurück.

**Anmeldung.** Das eigene Single Sign-on von SigNoz (OIDC, SAML) gehört zur Enterprise-Edition. Deshalb stellt der AppHost wie bei Kibana einen oauth2-proxy davor. Der Browser meldet sich am Auth-Server der App an (über Keycloak, wenn es an ist), nur Administratoren des System-Mandanten kommen durch, und jeder von ihnen arbeitet in SigNoz als dessen Admin. SigNoz selbst hat dann keine öffentliche Adresse.

Der Admin von SigNoz ist der Administrator der App, wenn dessen Passwort die Regel von SigNoz erfüllt: 12 Zeichen mit Groß- und Kleinbuchstaben, einer Ziffer und einem Sonderzeichen. Das Passwort des Templates und das eines Deployments erfüllen sie. Sonst ist der Admin `admin@signoz.local` mit dem erzeugten Parameter `signoz-password`.

`options.UseSigNoz(signoz => signoz.WithDashboards("./signoz"))` fügt eigene Dashboards hinzu; danach ist `app.SigNoz` der Resource-Builder. Eine App, die vor dieser Option erzeugt wurde, braucht den SigNoz-Exporter in `MyApp.ServiceDefaults/Extensions.cs` neben dem von Grafana (`coworkee update` weist darauf hin):

```csharp
if (builder.Configuration["SIGNOZ_OTLP_ENDPOINT"] is { Length: > 0 } signoz)
{
    var http = builder.Configuration["SIGNOZ_OTLP_PROTOCOL"] == "http/protobuf";
    Action<OtlpExporterOptions> SigNoz(string signal) => o => (o.Endpoint, o.Protocol, o.Headers) = http
        ? (new Uri($"{signoz.TrimEnd('/')}/v1/{signal}"), OtlpExportProtocol.HttpProtobuf, string.Empty)
        : (new Uri(signoz), OtlpExportProtocol.Grpc, string.Empty);
    telemetry.WithLogging(l => l.AddOtlpExporter("signoz-logs", SigNoz("logs"))).WithMetrics(m => m.AddOtlpExporter("signoz-metrics", SigNoz("metrics")))
        .WithTracing(t => t.AddOtlpExporter("signoz-traces", SigNoz("traces")));
}
```

Du kannst es auf jedem dieser Wege einschalten:

- `coworkee new Shop --signoz true`
- `coworkee add signoz`
- die Karte *SigNoz* in der Gruppe *Infrastructure* des Studios
- `"signoz": true` in einer Spezifikation

!!! note "In einem Deployment"
    `coworkee deploy` deployt SigNoz wie Grafana mit; `--without signoz` lässt es weg.

    - Konfiguration, Dashboards und Alert-Regeln stecken in den Images.
    - ClickHouse und SigNoz bekommen Volumes (`<app>-signoz-clickhouse-data`, `<app>-signoz-data`), der Proxy bekommt eine öffentliche Adresse.
    - Auf Azure bekommt ClickHouse kein Volume: Auf Azure Files über SMB kann es weder Dateizeiten setzen noch Hardlinks anlegen, deshalb scheitern seine Inserts. Die Telemetrie liegt im Container und ist nach einem Neustart weg; um sie zu behalten, brauchst du eine NFS-Freigabe (Premium-Storage, Umgebung in einem VNet).
    - Auf Azure bekommt ClickHouse 1 CPU und 2 GiB.
    - ClickHouse ist auf TCP 29000 veröffentlicht (19000 reserviert Container Apps) und der Collector nimmt OTLP über HTTP auf 14318 an, damit beide Stacks in eine Container-Apps-Umgebung passen.

## Datenbanken

| Datenbank | Grafana | WebDataStudio |
|---|---|---|
| Postgres | Datenquelle *App database*, postgres_exporter, alle Dashboards | Verbindung zur Datenbank |
| SQL Server | Datenquelle *App database* (Benutzer `sa`), alle Dashboards außer *PostgreSQL server* | Verbindung zur Datenbank |
| SQLite | keine Datenbank-Datenquelle und kein Dashboard *App data* | die Datenbankdatei, aus `.data` eingebunden |
| `UseDatabase(...)` | keine Datenbank-Datenquelle | Verbindung mit dem übergebenen Connection-String |

!!! note "In einem Deployment"
    `coworkee deploy` deployt beide Tools mit. Grafanas Konfiguration und die Dashboards der App stecken in seinen Images, und WebDataStudio bekommt ein Volume. Beide bekommen eine öffentliche Adresse hinter deinem Proxy und den Administrator aus den Deploy-Parametern (und die Anmeldung am Auth-Server). `coworkee deploy --without grafana` oder `DeployTool(CoworkeeTools.Grafana, false)` lässt eins weg, siehe [Deployment](deployment.md#tools). Generierte Konfigurationen landen in `src/MyApp.AppHost/observability/.generated` (von git ignoriert).
