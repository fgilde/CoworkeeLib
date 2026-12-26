# Aspire-AppHost

Mit `Coworkee.Aspire` besteht der AppHost aus wenigen Zeilen. Du nennst die App, und Coworkee findet ihre Dienste, ergänzt die Infrastruktur, die jeder davon braucht, und stellt die Verbindungen zwischen ihnen her.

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

`LogoUrl` ist das Logo der Anmeldeseiten, solange das Theme keines hat. Ein Pfad wird auf der Web-App aufgelöst (`{web}/coworkee-icon.svg`), eine absolute Adresse unverändert verwendet.

Mit `options.SignIn` stellst du die [Anmeldeseiten](../security/sign-in-pages.md) ein: Layout, Medium, Seite des Mediums, Seitenhintergrund, Füllungen und die Optionen des Layouts (`Coworkee:Auth:Design` des Auth-Servers). Ein Pfad zum Medium oder Hintergrund wird wie `LogoUrl` auf der Web-App aufgelöst:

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

Der AppHost gibt das ganze Standarddesign (`Coworkee__Auth__Design__*`) an den Auth-Server und jede API weiter. Dazu gehören:

- die [Bausteine des Aussehens](../security/sign-in-pages.md#bausteine-des-aussehens) (`BackgroundVideoUrl`, `FieldStyle`, `Font`, `FontUrl`, `Corners`, `LogoUrl`, `CardLogoUrl`, `CardLogoDarkUrl`, `LogoPlacement`, `Accent`, `LanguageSwitch`, `ProviderPlacement`, `ProviderButtons`, ...)
- die benannten Designs aus `options.SignIn.Designs` (`Designs__{i}__Key`, `Name` und ihre Bausteine)
- `ActiveDesign`

Jede Adresse, die ein Pfad ist (`/sign-in/bg.mp4`, ein Logo, eine Schriftdatei), wird auf der Web-App aufgelöst, die sie aus ihrem `wwwroot` ausliefert:

```csharp
options.SignIn.BackgroundVideoUrl = "/media/harbor.mp4";
options.SignIn.Font = "Montserrat";
options.SignIn.Corners = SignInCorners.Soft;
options.SignIn.LanguageSwitch = SignInLanguageSwitch.Globe;
options.SignIn.Designs.Add(new NamedSignInDesign { Key = "night", Name = "Night", Layout = SignInLayouts.Spotlight, Accent = "#7c4dff", CardLogoUrl = "/media/wordmark.svg" });
options.SignIn.ActiveDesign = "night";
```

`ButtonLabel` setzt den Text auf der Schaltfläche eines Anmeldeanbieters (`options.UseSignInProvider(ExternalProviderType.Google, configure: p => p.ButtonLabel = "Mit dem Firmenkonto anmelden")`). Nur der Auth-Server bekommt ihn.

Ein Projekt, dessen Name keiner Konvention folgt, fügst du danach selbst hinzu, wie hier den Worker in Sharemee:

```csharp
var app = builder.AddCoworkeeApp("shareme", ...).AddProjects();
app.AddWorker<Projects.Shareme_Processing_Host>("processing");
```

## Projekte nach Konvention

`AddProjects()` schaut sich die `Projects.*`-Typen an, die Aspire für die referenzierten Projekte des AppHosts erzeugt, und fügt sie nach Namen in dieser Reihenfolge hinzu:

| Typname | Hinzugefügt mit | Ressource |
|---|---|---|
| `*_Migrations` | `AddMigrations` | `{name}-migrations` |
| `*_Auth` | `AddAuthServer` | `{name}-auth` |
| `*_Api` | `AddApi` | `{name}-api` |
| `*_Worker*`, `*Worker` | `AddWorker` | `{name}-worker` |
| `*_Web` | `AddWeb` | `{name}-web` |
| `*_AirWorks` | `AddAirWorks` | `{name}-airworks` |
| `*_ElsaStudio` | `AddElsaStudio` (in einem Deployment nur, solange das Tool `elsastudio` an ist) | `{name}-elsastudio` |

Das Suffix ist der Teil nach dem ersten Unterstrich, kleingeschrieben mit Bindestrichen: Aus `MyApp_Jobs_Worker` wird `myapp-jobs-worker`. Andere Projekte bleiben unberührt.

```csharp
builder.AddCoworkeeApp("myapp", options =>
{
    options.Configure("api", api => api.WithReplicas(2)); // nach Suffix, auch für explizit hinzugefügte Dienste
    options.Skip("web", "MyApp_Admin_Api");                // nach Suffix oder Typname
}).AddProjects();
```

Explizite Aufrufe funktionieren weiter und haben Vorrang: Ein Projekt, das vor `AddProjects()` hinzugefügt wurde, kommt nicht doppelt hinzu. Soll ein gefundenes Projekt eine andere Rolle oder ein anderes Suffix bekommen, überspringst du es und fügst es danach selbst hinzu.

## Rollen

| Methode | Ressource | Verdrahtung |
|---|---|---|
| `AddMigrations<T>()` | `{name}-migrations` | Datenbank, wartet auf den Datenbankserver, die referenzierten Module wie jeder Dienst (Blob-Speicher für Dateien aus dem Seed, ...), Dashboard-Befehle |
| `AddAuthServer<T>()` | `{name}-auth` | externe Endpunkte, kein Job-Server, öffentliche Auth-URL, Entwicklungszertifikate in Development, Keycloak-Anbieter |
| `AddApi<T>()` | `{name}-api` | Token-Authority und Audience `{name}_api`, API-Scope am Auth-Server, Setup-Token (lokal: dasselbe für alle Dienste, in Konsole und Dashboard sichtbar, solange das System nicht eingerichtet ist, siehe [Setup-Assistent](../security/authentication.md#setup-assistent-oder-seed)) |
| `AddWorker<T>(suffix)` | `{name}-{suffix}` | nur Infrastruktur, keine öffentlichen Endpunkte |
| `AddWeb<T>()` | `{name}-web` | BFF-Einstellungen, OIDC-Client am Auth-Server mit Redirect-URIs, Referenz auf die API, Links zur API-Doku und zum Job-Dashboard |
| `AddAirWorks<T>()` | `{name}-airworks` | wie `AddWeb`: BFF-Einstellungen, der nächste OIDC-Client am Auth-Server, ein eigener Name des Sitzungs-Cookies; für den [AirWorks-Client](../web/airworks.md) |
| `AddBffClient<T>(suffix)` | `{name}-{suffix}` | ein weiterer Blazor-Client mit eigenem Host (Coworkee.Bff), etwa ein Kunden-Frontend neben der Web-App: der nächste OIDC-Client am Auth-Server (dieselben Benutzer, Gruppen, Berechtigungen), ein eigenes Sitzungs-Cookie `{name}-{suffix}`, die erste API dahinter, `/hubs` weitergeleitet (oder die übergebenen `forwardedPrefixes`), mit `allowImpersonation: true` funktionieren übernommene Sitzungen dort und `/bff/stop-impersonation` beendet sie; im Deployment ein eigener Container, siehe [Ein weiterer Blazor-Client](#ein-weiterer-blazor-client) |
| `AddElsaStudio<T>()` | `{name}-elsastudio` | der nächste OIDC-Client am Auth-Server, ein eigenes Sitzungs-Cookie, die Elsa-API der ersten API, `Coworkee:Workflows:Elsa:StudioUrl` der APIs; für den [Workflow-Designer](../modules/workflows-elsa.md#elsa-studio) |

Ruf sie in dieser Reihenfolge auf (`AddProjects()` tut das). Rufst du `AddWeb` vor `AddAuthServer` auf, bekommst du eine Exception, die genau das sagt.

### Ein weiterer Blazor-Client

Das ist eine zweite Blazor-WebAssembly-App desselben Systems mit eigenem Host, zum Beispiel ein Kunden-Frontend, das anders aussieht als die interne Web-App. Füge sie nach der API hinzu:

```csharp
app.AddWeb<Projects.Shop_Web>();
app.AddBffClient<Projects.Shop_Portal_Host>("portal", "Shop (Kundenportal)", allowImpersonation: true);
```

| Was | Wert |
|---|---|
| Ressource und Client-ID | `{name}-{suffix}` (`shop-portal`); Anzeigename `displayName`, Standard `{Title} ({suffix})` |
| Cookie | `{name}-{suffix}`: Browser schicken Cookies an jeden Port von localhost, der eigene Name trennt die Sitzung also von der der Web-App |
| Weitergeleitet | `/api`, `/odata` und `forwardedPrefixes` (Standard `/hubs`, der Realtime-Hub) an die erste API mit dem Token des Benutzers |
| Übernahme | `allowImpersonation: true`: eine mit [Anmelden als](../features/identity.md#als-anderer-benutzer-anmelden) in der Web-App begonnene Sitzung funktioniert auch dort, `/bff/stop-impersonation` beendet sie; ohne diese Angabe lehnt der Client übernommene Sitzungen ab |
| Deployment | ein eigener Container (auf Azure Container Apps eine eigene App mit eigener Adresse); die Redirect-Adressen folgen `PublicUrl` |

Die Client-App nutzt den Startcode von Coworkee mit einem eigenen Layout ([`CoworkeeAppShell`](../ui/customizing.md#ein-eigenes-layout)) und kann alle Seiten der Bibliothek weglassen (`options.Pages.Only()`).

### Single-Page-Apps

Eine Browser-App, die sich selbst am Auth-Server anmeldet und ihr Access Token ohne BFF an die API schickt (etwa eine React- oder Angular-App), ist ein öffentlicher Client. `AddSpaClient` registriert sie für jede Ressource mit HTTP-Endpunkt. Ruf es auf, nachdem die API hinzugefügt ist:

```csharp
var app = builder.AddCoworkeeApp("shop").AddProjects();
var spa = builder.AddJavaScriptApp("spa", "../../frontend", "dev").WithHttpEndpoint(port: 4200, env: "PORT");
app.AddSpaClient("spa", spa, scopes: ["files"], apiScopeAliases: ["Shop"], allowImpersonation: true);
```

| Was | Wert |
|---|---|
| Client | `spa`, öffentlich (ohne Secret), Authorization Code mit PKCE plus Refresh-Tokens, implizite Zustimmung |
| Redirect- und Abmelde-Adresse | genau die Adresse des Endpunkts (`endpointName`, Standard `http`), plus `redirectPath`, wenn angegeben; Startadresse im Launcher |
| Scopes | der Scope der API `{name}_api`, die übergebenen `scopes` und die Aliase |
| API-Scope-Aliase | jeder Alias ist ein weiterer Scope mit der Audience der API (`Coworkee:Auth:ApiScopes:Shop = shop_api`), für Apps, die einen Scope mit eigenem Namen anfordern; ein Standard-Scope (`openid`, `profile`, `email`, `roles`, `offline_access`), der Scope der API oder ein schon vergebener Alias löst eine Exception aus |
| Übernahme | `allowImpersonation: true` lässt [Anmelden als](../features/identity.md#als-anderer-benutzer-anmelden) die App erreichen |
| CORS | der Origin steht dann in `Coworkee:Cors:Origins` des Auth-Servers und jeder API, auch später hinzugefügter (siehe [CORS](../security/clients.md#aufrufe-von-anderen-origins-cors)) |

In einem Deployment kommt die Adresse aus dem Parameter `{name}-{resource}-url` (z. B. `https://spa.example.com`), wie die öffentlichen Adressen der Dienste. Mit `publicUrl:` gibst du stattdessen einen eigenen Ausdruck an, etwa `app.PublicUrl(api)` für eine Seite, die die API ausliefert.

`app.WithWidgets(api)` tut das für die Popup-Anmeldung der Web-Komponenten (siehe [Web-Komponenten](../web/web-components.md)). Der Aufruf richtet ein:

- den öffentlichen Client `widgets` mit der Redirect-Adresse `{api}/widgets/login`, derselben Adresse wie `Coworkee:Widgets:PublicUrl` der API
- den App-Namen und die Web-App als `AppOrigins`
- die API im `frame-src` der Web-App

Er schreibt `Coworkee:Widgets:AppOrigins:0` und den Index 100 von `frame-src`. Eigene Origins beginnen deshalb bei Index 1, und eigene Frame-Quellen bleiben erhalten. Die Redirect-Adresse ist immer `/widgets/login`; eine API, die `Coworkee:Widgets:BasePath` ändert, muss also einen eigenen Client registrieren.

Die App selbst braucht die Adressen von Auth-Server und API, oft auch ihre eigene. Gib sie ihr mit `WithEnvironment` unter den Namen mit, die sie liest:

- `app.SpaClientUrl(spa)` ist die eigene Adresse der App: im lokalen Lauf der Endpunkt, im Deployment der Parameter.
- `app.PublicUrl(service)` ist die Adresse eines Dienstes.

`SpaClientUrl` löst bei einer Ressource, die nicht mit `AddSpaClient` hinzugefügt wurde, eine Exception aus. Dasselbe gilt für `AddSpaClient`, wenn du es vor dem Auth-Server oder der API aufrufst.

```csharp
spa.WithEnvironment("APP_URL", app.SpaClientUrl(spa))
    .WithEnvironment("API_URL", app.PublicUrl(app.Apis[0]))
    .WithEnvironment("AUTH_URL", app.PublicUrl(app.AuthServer!));
```

## Infrastruktur aus den Paketen

Bevor Coworkee einen Dienst verdrahtet, liest es dessen `obj/project.assets.json` und schaut, welche Pakete und Projekte er nutzt, direkt oder über andere Projekte:

| Paket im Dienst | Er bekommt |
|---|---|
| `Coworkee.Infrastructure` | Connection-String der App-Datenbank und `Coworkee:Database:Provider`, wartet, bis die Migrationen fertig sind |
| `Coworkee.Realtime` | Redis für die SignalR-Backplane, Anwesenheit, Cache-Invalidierung und Sitzungsänderungen zwischen Instanzen ([Skalieren mit Redis](redis.md)); `options.WithoutRedis()` lässt es weg |
| `Coworkee.Mailing` | Mailpit als Standard-SMTP-Server; im Deployment der Mailserver aus den Deploy-Parametern (siehe [Deployment](deployment.md#mail)) |
| `Coworkee.Storage` | den gemeinsamen Blob-Ordner `.data/blobs` (`options.BlobRoot` für einen anderen); im Deployment das Volume `{name}-files`; mit `options.UseAntivirus()` die ClamAV-Adresse `ConnectionStrings:antivirus` (nicht die Migrationen), siehe [Virenscan](../modules/storage.md#virenscan) |
| `Coworkee.Search.Elasticsearch` | Elasticsearch (Connection-String `elasticsearch`) |
| `Coworkee.Search.OpenSearch` | OpenSearch (Connection-String `opensearch`), siehe [Suche](../modules/search.md#opensearch) |
| `Coworkee.Search.Meilisearch` | Meilisearch mit Master-Key (Connection-String `meilisearch`), siehe [Suche](../modules/search.md#meilisearch) |
| `Coworkee.Pdf` | Gotenberg (ein Container `gotenberg`, auch im Deployment) als `ConnectionStrings:gotenberg` (nicht die Migrationen); `options.ConfigureGotenberg(...)` ändert den Container, `options.UseGotenberg(...)` verwendet ein eigenes Gotenberg, siehe [Dokumentvorlagen](../modules/pdf.md#gotenberg-im-app-host) |
| `Coworkee.Notifications` | Links in Zusammenfassungsmails zeigen auf die Web-App; mit `options.UsePush()` das Web-Push-Schlüsselpaar (Parameter `{name}-push-public-key` und `-private-key`, beim ersten Start erzeugt, siehe [Smartphones und Push](../ui/phones-and-pwa.md)) |
| `Coworkee.Localization` | der Übersetzungsdienst aus `options.UseTranslation(...)` oder `options.UseLibreTranslate([...])` (ein LibreTranslate-Container) und `options.TranslationSource` als Vorgaben der Einstellungen, siehe [Lokalisierung](../modules/localization.md) |
| `Coworkee.Extraction` | mit `options.UseTextExtraction()` die Adresse des Apache-Tika-Servers `ConnectionStrings:tika` und `Coworkee:Extraction:OcrLanguages` (nicht die Migrationen), siehe [Dokumentextraktion](../modules/extraction.md#ocr-und-textextraktion-apache-tika) |
| `Coworkee.EventBus.RabbitMq` | mit `options.UseRabbitMq()` den Connection-String `rabbitmq` des Brokers, und er wartet auf den Broker, siehe [RabbitMQ](#rabbitmq) |

Tools und einige weitere Container haben jeweils eine eigene Option:

- `options.UseGrafana()`: Grafana mit Prometheus, Loki, Tempo und einem Collector, siehe [Grafana und WebDataStudio](observability.md)
- `options.UseWebDataStudio()`: WebDataStudio, auf derselben Seite
- `options.UseKibana()`: Kibana, siehe [Kibana](#kibana)
- `options.UseN8n()`: n8n, Workflow-Automatisierung für Integrationen mit anderen Systemen, siehe [n8n](n8n.md)
- `options.UseMidway()`: Midway, ein Debugging-Proxy für die ausgehenden Aufrufe der Dienste und für Webhook-Tests, siehe [Midway](midway.md)
- `options.UseUptimeKuma()`: Uptime Kuma, die Verfügbarkeitsüberwachung jedes Dienstes mit öffentlicher Statusseite, siehe [Uptime Kuma](uptime-kuma.md)
- `options.UseStirlingPdf()`: Stirling-PDF, PDF-Werkzeuge für die Benutzer (zusammenfügen, teilen, komprimieren, OCR, signieren), siehe [PDF-Werkzeuge](stirling-pdf.md)
- `options.UseRedisCommander()` und `options.UseRedisInsight()`: Redis Commander und RedisInsight, siehe [Redis Commander und RedisInsight](redis.md#redis-commander-und-redisinsight)
- `options.UseRabbitMq()`: der Broker des Event-Bus mit seiner Management-Oberfläche, siehe [RabbitMQ](#rabbitmq)
- `options.UseAntivirus()`: ClamAV, das jeden Upload prüft (ein Container `clamav`, auch im Deployment). Für einen eigenen clamd: `options.UseAntivirus(builder.AddConnectionString("antivirus"))`. Siehe [Virenscan](../modules/storage.md#clamav-im-apphost)
- `options.UseTextExtraction("eng+deu")`: Apache Tika, das für die Dokumentextraktion den Text von PDFs, Office-Dateien, Scans und Bildern (per OCR) liest (ein Container `tika`, auch im Deployment, dort als interne App mit 2 GiB). Für einen eigenen Tika-Server: `options.UseTextExtraction(builder.AddConnectionString("tika"))`. Siehe [Dokumentextraktion](../modules/extraction.md#ocr-und-textextraktion-apache-tika)

Container werden nur angelegt, wenn ein Dienst sie braucht. Postgres, SQL Server, Redis, Elasticsearch, OpenSearch, Meilisearch und Keycloak speichern ihre Daten in Volumes (Meilisearch nicht in Azure Container Apps, siehe [Suche](../modules/search.md#meilisearch)). Mit `--Coworkee:EphemeralInfrastructure=true` starten sie leer; so laufen die Tests.

### Kibana

`options.UseKibana()` stellt Kibana neben den Elasticsearch-Container. Bei `UseSearch` gilt das nicht: Ein eigenes Elasticsearch bringt sein eigenes Kibana mit.

Mit OpenSearch kommt stattdessen OpenSearch Dashboards dazu, auf dieselbe Weise eingerichtet: der Proxy `opensearch-dashboards` (Client `<app>-opensearch-dashboards`, Compose-Port 8107) und dahinter `opensearch-dashboards-server`, siehe [OpenSearch](../modules/search.md#opensearch). Mit Meilisearch kommt nichts dazu, weil Meilisearch während der Entwicklung seine eigene Suchvorschau hat.

Das Single Sign-on von Kibana (OpenID Connect, SAML) braucht eine kostenpflichtige Elastic-Lizenz, deshalb setzt der AppHost [oauth2-proxy](https://oauth2-proxy.github.io/oauth2-proxy/) davor:

- Die Ressource `kibana` ist der Proxy und die Adresse, die du öffnest. Er meldet dich am Auth-Server der App an (Client `<app>-kibana`). Ist Keycloak an, leitet dich der Auth-Server wie bei der App zu Keycloak weiter.
- Der Auth-Server lässt nur Administratoren des System-Mandanten durch (`AuthClientOptions.SystemAdministratorsOnly`). Alle anderen bekommen `access_denied`.
- `kibana-server` ist Kibana selbst. Es lässt jede Anfrage als Elasticsearch-Benutzer `elastic` herein (sein Anonymous-Provider, Teil der freien Lizenz), deshalb sollte nur der Proxy es erreichen. Das Dashboard zeigt keinen Link darauf, und ein Deployment veröffentlicht seinen Port nicht (im lokalen Lauf bleibt der Port auf der Loopback-Adresse). `kibana-setup` setzt das Passwort des eingebauten Benutzers `kibana_system`, sobald Elasticsearch antwortet.
- Kibana verwendet die Image-Version des Elasticsearch-Containers. Seine gespeicherten Objekte liegen in Elasticsearch und damit in dessen Volume.

Ohne Auth-Server behält Kibana seine eigene Anmeldung: Benutzer `elastic` mit dem Passwort von Elasticsearch (Parameter `elasticsearch-password`). `coworkee new --elasticsearch --kibana` (Template-Option `kibana`, standardmäßig aus) fügt den Aufruf hinzu.

![Die Konsole von Kibana auf dem Elasticsearch der App nach der Anmeldung am Auth-Server](../assets/screenshots/kibana-console-light.webp){ .shot loading=lazy }

### RabbitMQ

`options.UseRabbitMq()` fügt den Broker für [`Coworkee.EventBus.RabbitMq`](../fundamentals/events.md#rabbitmq) hinzu: den Container `rabbitmq` (Image `rabbitmq:4.4-management`) mit seinem Management-Plugin und einem Daten-Volume. Auf Azure hat er kein Volume, weil Erlang auf Azure Files nicht startet (siehe [Deployment](deployment.md#tools)).

Jeder Dienst, der das Paket referenziert, bekommt den Connection-String `rabbitmq` und wartet auf den Broker. `options.UseRabbitMq(rabbitMq => ...)` konfiguriert die Ressource, danach ist `app.RabbitMq` ihr Builder. `coworkee new --event-bus rabbitMq` schreibt den Aufruf.

Mit Auth-Server meldet dich die Management-Oberfläche dort an, über das eigene [OAuth-2.0-Backend](https://www.rabbitmq.com/docs/oauth2) von RabbitMQ und ohne Proxy dazwischen:

- Die Oberfläche ist ein öffentlicher Client des Auth-Servers (`{app}-rabbitmq`, Authorization Code mit PKCE im Browser). Sie steht nicht im Launcher und lässt nur Administratoren des System-Mandanten herein (`SystemAdministratorsOnly`). Ist Keycloak an, leitet dich der Auth-Server wie bei der App zu Keycloak weiter.
- Nur dieser Client darf den Scope `rabbitmq-admin` anfordern. Tokens mit diesem Scope haben die Audience `rabbitmq`, der RabbitMQ sein Administrator-Tag und volle Rechte auf jedem virtuellen Host zuordnet.
- Die Oberfläche bietet nur die Coworkee-Anmeldung an (`management.oauth_disable_basic_auth = true`). Die Dienste verwenden über AMQP weiter Benutzer und Passwort (`auth_backends` ist `oauth2`, dann `internal`).
- RabbitMQ liest die Schlüssel des Auth-Servers über das Container-Netz, der Browser verwendet die eigene Adresse des Auth-Servers.

Ohne Auth-Server behält die Oberfläche die Anmeldung des Brokers (Benutzer `guest`, Passwort aus dem Parameter `rabbitmq-password`), und ein Deployment veröffentlicht keine Adresse dafür.

Mit Auth-Server veröffentlicht ein Deployment die Management-Oberfläche wie ein Tool (Docker Compose `127.0.0.1:8101`, Azure ein externer Ingress). `coworkee deploy --without rabbitmq` lässt die Oberfläche weg, der Broker selbst wird immer deployt. RabbitMQ holt die Schlüssel des Auth-Servers nur über https, deshalb braucht der Auth-Server in einem Deployment eine öffentliche https-Adresse. Hat er in einem Docker-Compose-Deployment nur eine http-Adresse, kann sich niemand an der Management-Oberfläche anmelden.

Die Management-Oberfläche steht unter Dienste als *RabbitMQ* und ist auf der Karte Nachrichtenbus des [Systemstatus](../features/blazor-ui.md#systemstatus) verlinkt.

Ein AppHost aus der Zeit vor `UseRabbitMq` verdrahtet den Broker selbst (`builder.AddRabbitMQ("rabbitmq")` und `app.Modules.Add("Coworkee.EventBus.RabbitMq", ...)`). Das funktioniert weiter, nur ohne die Anmeldung. `coworkee update` auf 0.1.20 weist darauf hin.

![Die Management-Oberfläche von RabbitMQ, angemeldet als Administrator der App über den Auth-Server](../assets/screenshots/rabbitmq-overview-light.webp){ .shot loading=lazy }

![Die Exchanges des Event-Busses in RabbitMQ](../assets/screenshots/rabbitmq-exchanges-light.webp){ .shot loading=lazy }

### Eigene Module

`app.Modules` enthält diese Verdrahtung nach Paket- oder Projektname. App-Module melden ihren Bedarf genauso an; jeder Dienst, der das Projekt direkt oder transitiv referenziert, bekommt ihn:

```csharp
var app = builder.AddCoworkeeApp("myapp");
var stripe = builder.AddConnectionString("stripe");
app.Modules.Add("MyApp.Billing", (app, service) => service.WithReference(stripe));
app.AddProjects();
```

Registriere Module, bevor du die Dienste hinzufügst. `app.Modules[CoworkeeModules.Search] = ...` ersetzt eine eingebaute Verdrahtung, `app.Modules.Remove(...)` entfernt sie.

## Eigene Infrastruktur

Jedes Teil lässt sich konfigurieren, ersetzen oder abschalten:

```csharp
builder.AddCoworkeeApp("myapp", options =>
{
    options.ConfigurePostgres(postgres => postgres.WithPgAdmin())
        .ConfigureRedis(redis => redis.WithLifetime(ContainerLifetime.Persistent))
        .ConfigureMail(mail => mail.WithLifetime(ContainerLifetime.Persistent))
        .ConfigureSearch(search => search.WithEnvironment("ES_JAVA_OPTS", "-Xmx1g"))
        .ConfigureKeycloak(keycloak => keycloak.WithLifetime(ContainerLifetime.Persistent));

    // Dienste mit Coworkee.Search.Elasticsearch bekommen kein Elasticsearch
    options.Without(CoworkeeModules.Search);
}).AddProjects();
```

| Option | Statt |
|---|---|
| `UseDatabase(resource)` | des Datenbank-Containers; jede Ressource mit Connection-String, z. B. `builder.AddConnectionString("myapp")` |
| `UseSqlServer(configure)` | von Postgres: ein SQL-Server-Container (`app.SqlServer`), oder mit `UseDatabase` ein eigener SQL Server |
| `UseSqlite(path)` | von Postgres: eine SQLite-Datei, ohne Angabe `.data/<name>.db` neben `src`; kein Container |
| `UseRedis(resource)` | des Redis-Containers |
| `UseSearch(resource)` | des Containers der Suchmaschine (Elasticsearch, OpenSearch oder Meilisearch) |
| `UseMail(endpoint)` | von Mailpit; der SMTP-Endpunkt einer anderen Ressource |
| `UseKeycloak(resource, ...)` | des Keycloak-Containers; dein Keycloak bekommt den Realm |

`UseSqlServer` und `UseSqlite` setzen bei den Diensten auch `Coworkee:Database:Provider`; die Migrationen der App müssen für diesen Provider erstellt sein (siehe [Datenbank-Provider](../fundamentals/persistence.md#datenbank-provider)).

Die Dienste bekommen eigene Ressourcen unter den Namen, die sie erwarten (`ConnectionStrings:myapp`, `redis`, `elasticsearch`, `opensearch`, `meilisearch`). Coworkee wartet nicht auf sie; ergänze bei Bedarf `WaitFor` über `options.Configure`.

```csharp
// Produktion: der Connection-String kommt aus der Konfiguration (ConnectionStrings:myapp) oder wird beim Deployment abgefragt
var database = builder.AddConnectionString("myapp");
builder.AddCoworkeeApp("myapp", options => options.UseDatabase(database)).AddProjects();
```

## Dashboard

Läuft der AppHost lokal in Development, hat die Migrations-Ressource zwei Befehle:

- **Re-run migrations** startet das Migrationsprojekt erneut: neue Migrationen und der Seed der Demodaten.
- **Reset database** löscht nach einer Rückfrage die App-Datenbank und führt die Migrationen erneut aus. Den Befehl gibt es nur für den eingebauten Postgres-Container, nie für SQL Server, SQLite oder eine eigene Datenbank und nie außerhalb von Development.

Die Web-Ressource verlinkt die **API-Doku** (`/api-docs`, das Entwicklerportal oder die Standardreferenz) und, wenn eine API `Coworkee.BackgroundJobs` nutzt, das Hangfire-Dashboard (**Jobs**, `/admin/jobs`). Mailpit zeigt seinen Posteingang als **Mailpit UI**.

![Das Aspire-Dashboard der App mit seinen Ressourcen](../assets/screenshots/aspire-dashboard-light-de.webp){ .shot loading=lazy }

## Dienstadressen

Jeder Dienst der App bekommt die Adressen der anderen unter `Coworkee:Services:<Ressource>`:

- das Aspire-Dashboard (`dashboard`) und das Hangfire-Dashboard (`jobs`)
- jedes Projekt (`myapp-api`, `myapp-auth`, `myapp-web`, mit `HealthPath` `/health`)
- jeden Container mit http-Endpunkt (`mail`, `pgadmin`, `keycloak`, ...), auch Ressourcen, die nach `AddCoworkeeApp` hinzukommen

Injiziere sie als `IOptionsMonitor<CoworkeeServicesOptions>`. Die Admin-Seite **Dienste** zeigt sie mit ihrem aktuellen Zustand (siehe [Einstellungen](../modules/settings.md#dienste)). Ein Deployment trägt dort die öffentlichen Adressen seiner Tools ein, weitere ergänzt du in appsettings.

Für seine Tools gibt der AppHost auch den Namen mit, den die Seite zeigt (`Title`: *Grafana*, *Redis Commander*, *RabbitMQ*, ...). Ein Tool hinter einem Anmelde-Proxy steht dort mit der Adresse seines Proxys (`rediscommander-signin`), nie mit der, die an ihm vorbeiführt. Das Aspire-Dashboard folgt derselben Regel: Solange ein Proxy Redis Commander oder RedisInsight schützt, zeigt der Redis-Container keinen *Manage*-Link direkt dorthin.

### Das Aspire-Dashboard auf der Seite Dienste

Solange das Aspire-Dashboard antwortet, zeigt die Seite Dienste es oben als hervorgehobene Karte mit der Schaltfläche **Dashboard öffnen**, getrennt von den Kacheln. Der AppHost gibt seine Adresse als `Coworkee:Services:dashboard` (`CoworkeeServicesOptions.Dashboard`) weiter:

| Wo die App läuft | Adresse des Dashboards |
|---|---|
| Lokal (`coworkee run`, F5, `aspire run`) | `ASPNETCORE_URLS` des AppHosts (die `applicationUrl` seines Startprofils), https zuerst, mit dem Browser-Token: `https://localhost:17100/login?t=…`, der Link meldet dich also an wie der auf der Konsole. Ohne `ASPNETCORE_URLS` wählt Aspire einen zufälligen Port und die Dienste bekommen keine Adresse. |
| Azure Container Apps (`coworkee deploy azure`) | Aspire 17 betreibt das Dashboard als Komponente der Container-Apps-Umgebung (`aspire-dashboard`, standardmäßig an, aus mit `WithDashboard(false)` oder `AsExpress()`): `https://aspire-dashboard.ext.<Standarddomäne der Umgebung>`, die Adresse, die Aspire nach einem Deployment ausgibt. Die Container-Apps bekommen sie aus der Ausgabe der Umgebung; Azure verlangt vor dem Öffnen eine Azure-Anmeldung mit Zugriff auf die Umgebung. |
| Docker Compose | nicht angezeigt: Der Dashboard-Container (`compose-dashboard`) veröffentlicht Port 18888 auf einem zufälligen Port des Hosts, ohne öffentliche Adresse (`docker compose port compose-dashboard 18888` nennt ihn). |
| Kubernetes | nicht angezeigt: Das Dashboard des Charts (`k8s-dashboard-service`, Port 18888) ist ein clusterinterner Dienst; mit `kubectl port-forward` erreichst du ihn. |

Hinter einem eigenen Reverse-Proxy setzt du die Adresse selbst, dann erscheint die Karte:

```json
{ "Coworkee": { "Services": { "dashboard": { "Url": "https://dashboard.example.com" } } } }
```

Die API fragt das Dashboard höchstens alle 30 Sekunden ab, mit einem Zeitlimit von 1,5 Sekunden, die Seite wartet also nie darauf. Jede Antwort unter 500 zählt, auch eine Weiterleitung zu seiner Anmeldung. Ein Dashboard, das nicht antwortet, wird nicht angezeigt.

Gibt es im AppHost ein AspireUI, erscheinen die Apps und Stacks, die du *selbst* damit hostest, auf derselben Seite. Dafür genügt `builder.AddAspireUI().WithRetrieveApi()`: Der AppHost gibt dann Adresse und Schlüssel als `Coworkee:AspireUI:Url` und `ApiKey` an jeden Dienst weiter. Ist der Schlüssel in `WithRetrieveApi(...)` ein Parameter, bleibt er eine Referenz und wird nie zu einem String aufgelöst; ein Schlüssel im Klartext wird als Text weitergegeben.

Der AppHost verwendet das erste AspireUI mit Retrieve-API und ignoriert eines ohne. Eine veröffentlichte App bekommt nichts, dort setzt du `Coworkee:AspireUI` in appsettings. Dienste finden die Apps und Stacks über `IServiceDirectory` (siehe [Einstellungen](../modules/settings.md#dienstverzeichnis)).

![Die Seite Dienste mit der Karte des Aspire-Dashboards und den Kacheln der Tools (Aubergine)](../assets/screenshots/services-aubergine-light.webp){ .shot loading=lazy }

## Typisierte Einstellungen

Du setzt Werte über den Konfigurationsbaum, nicht über Zeichenketten:

```csharp
api.WithSetting(s => s.Coworkee.Storage.Provider, "S3")
   .WithSetting(s => s.Coworkee.Settings.Defaults["Mail.Smtp.Host"], "smtp.example.com")
   .WithSettings(s => s.Coworkee.Bff.ForwardedPrefixes, "/admin/jobs", "/hubs");
```

Aus `s => s.Coworkee.Bff.Scopes[0]` wird die Umgebungsvariable `Coworkee__Bff__Scopes__0`. Werte können Zeichenketten, Zahlen, Wahrheitswerte, Endpunkt-Referenzen, Referenzausdrücke oder Parameter sein. `CoworkeeSettings` spiegelt die echten Options-Klassen aus `Coworkee.Contracts.Configuration`; eine umbenannte Eigenschaft fällt also beim Build des AppHosts auf und nicht erst in der laufenden App.

## Keycloak

`UseKeycloak` fügt einen Keycloak-Container mit einem Realm hinzu, der wie die App heißt:

- ein vertraulicher Client `{name}-auth`, dessen Secret ein generierter Parameter ist (`{name}-keycloak-client-secret`),
- die angegebenen Benutzer, jeder mit seinem `Password`; Benutzer ohne eigenes Passwort teilen sich ein generiertes Passwort (`{name}-keycloak-user-password`, im Dashboard sichtbar und in den User-Secrets des AppHosts gespeichert). `KeycloakUser.Roles` sind Realm-Rollen, die bei Bedarf angelegt werden; jeder Client des Realms bekommt sie im Claim `roles`.

`Realm` legt den Namen des Realms fest (Standard: der Name der App) und `DisplayName` den Text auf der Schaltfläche der Anmeldeseite (Standard *Keycloak*). Mit `TrustEmail` (Standard `true`) gelten die E-Mail-Adressen des Realms als bestätigt, sodass eine Anmeldung mit dem lokalen Konto derselben E-Mail verknüpft wird.

Der Realm wird bei **jedem Start** auf den aktuellen Stand gebracht, sobald Keycloak bereit ist und bevor der Auth-Server startet. Ein fehlender Realm wird angelegt. Ein vorhandener (im Daten-Volume) bekommt über die Admin-API die aktuellen Client-Secrets, Redirect-Adressen, Benutzer und Passwörter. Ein geänderter Secret-Parameter oder ein geändertes Passwort gilt also ab dem nächsten Start, und Benutzer oder Clients, die du in der Keycloak-Konsole angelegt hast, bleiben erhalten. Das Ressourcen-Log von Keycloak meldet `Realm myapp is up to date: clients ..., users ...`.

Der Auth-Server bekommt die Anbieter-Einstellungen und bietet **Sign in with Keycloak** an. `LoginMode` legt fest, ob die Anmeldung auf beiden Wegen, nur extern oder nur intern möglich ist. Es ist der Standard der Einstellung `Auth.LoginMode`, die gilt, bis Administratoren die Anmeldemethoden zur Laufzeit wählen (`Auth.SignInMethods`, siehe [Anmeldemethoden zur Laufzeit](../security/registration.md#anmeldemethoden-zur-laufzeit)). `Port` legt den Host-Port fest, wenn du eine feste URL willst.

Google, Microsoft, GitHub und die anderen Anmeldeanbieter haben eigene Methoden (`options.UseGoogleSignIn()`, ...), siehe [Anmeldeanbieter](../security/sign-in-providers.md#mit-dem-aspire-app-host).

Die Einstellung wird von den API-Hosts ausgeliefert und muss deshalb auch dort definiert sein. Darum bekommen auch sie `Coworkee:Auth:External:Mode` und den Anzeigenamen des Anbieters. Das Client-Secret und die übrigen Anbieter-Einstellungen bleiben beim Auth-Server.

Browser schicken die Cookies von `localhost` an jeden Port, also bekommt auch Keycloak die Cookies aller lokalen Apps. Über HTTPS verwendet Keycloak HTTP/2 und nimmt dabei standardmäßig nur 8 KB Request-Header an; darüber antwortet es mit **431 Request Header Fields Too Large**. Der Container bekommt deshalb `QUARKUS_HTTP_LIMITS_MAX_HEADER_LIST_SIZE=65536`, die 64 KB, die er über HTTP/1.1 annimmt. Zeigt der Browser trotzdem 431, lösch die `localhost`-Cookies anderer Apps; Auth-Server und Web-App (Kestrel) nehmen 32 KB an.

### Anmeldeseite im Design der App

Die Anmeldeseite von Keycloak sieht aus wie die App: die Farben des Standard-Themes (hell und dunkel), sein Logo (oder `LogoUrl`), der `DisplayName` der App über dem Formular sowie Layout und Medien aus `SignIn` (Karte, geteilt oder Slide). Coworkee schreibt dafür ein Login-Theme `coworkee-{name}`, das vom Keycloak-Theme `keycloak.v2` abgeleitet ist und ein Stylesheet, ein kleines Skript und den Titeltext enthält. Eigene Templates hat es nicht, deshalb funktioniert es auch mit neueren Keycloak-Versionen.

- Der AppHost bindet `src/MyApp.AppHost/.coworkee/keycloak-themes` als `/opt/keycloak/themes` in den Keycloak-Container ein (die `.gitignore` des Templates lässt `.coworkee/` aus). Beim ersten Start schreibt er das Theme dorthin, mit den Ocean-Farben und den Optionen aus `AddCoworkeeApp`; Pfade wie `/logo.svg` oder `/media/welcome.mp4` werden zu Adressen der Web-App. Lässt sich der Ordner nicht beschreiben, steht eine Warnung im Log, und der Realm wird trotzdem eingerichtet.
- Jeder Start setzt `loginTheme`, `displayName` und `displayNameHtml` des Realms, bei einem neuen Realm und bei einem aus dem Daten-Volume.
- Die API-Hosts bekommen `Coworkee:Keycloak:ThemeDirectory`, `ThemeName`, `AppName`, `LogoUrl` und `BaseUrl` (die Web-App). Sie schreiben das Theme neu: beim Start, mit *Nach Keycloak übernehmen* und eine Sekunde nachdem ein Administrator das Design der *Anmeldeseite* oder eine Theme-Änderung gespeichert hat (Theme speichern, anderes Theme zum Standard machen). Siehe [Theming](../modules/theming.md#keycloak-anmeldeseite).
- `start-dev` cacht keine Themes, eine Änderung erscheint also beim nächsten Seitenaufruf.

Mit `options.UseKeycloak(k => k.LoginTheme = false)` schaltest du das ab. Dann wird kein Ordner eingebunden und kein Theme geschrieben, und der Realm behält sein bisheriges Theme (fehlt der Ordner, verwendet Keycloak sein eigenes). Ein eigenes Keycloak (`UseKeycloak(resource, ...)`) bekommt den Anzeigenamen des Realms, aber kein Theme; binde den Ordner selbst ein, wenn du es willst.

### Weitere Clients und die Benutzer

Andere Ressourcen des AppHosts können sich über denselben Realm anmelden und seine Benutzer wiederverwenden, zum Beispiel ein Dashboard mit OpenID Connect:

```csharp
var app = builder.AddCoworkeeApp("myapp", options => options.UseKeycloak(k => k.Users.AddRange(users))).AddProjects();
var grafana = builder.AddContainer("grafana", "grafana/grafana").WithHttpEndpoint(targetPort: 3000);
var client = app.AddKeycloakClient("myapp-grafana", [ReferenceExpression.Create($"{grafana.GetEndpoint("http")}/login/generic_oauth")]);
grafana.WithEnvironment("GF_AUTH_GENERIC_OAUTH_CLIENT_ID", client.ClientId)
    .WithEnvironment("GF_AUTH_GENERIC_OAUTH_CLIENT_SECRET", client.Secret)
    .WithEnvironment("GF_AUTH_GENERIC_OAUTH_AUTH_URL", ReferenceExpression.Create($"{app.KeycloakAuthority}/protocol/openid-connect/auth"));
```

| Member von `CoworkeeApp` | |
|---|---|
| `AddKeycloakClient(clientId, redirectUris?, secret?)` | ein weiterer vertraulicher Client des Realms; ohne Secret ein generiertes (`{clientId}-secret`), ohne Redirect-Adressen jede lokale Adresse |
| `KeycloakClients` | die Clients des Realms, der des Auth-Servers zuerst |
| `KeycloakAuthority` | Issuer-Adresse des Realms, `{keycloak}/realms/{realm}` |
| `KeycloakUsers`, `KeycloakPassword(user)` | die Benutzer und das Passwort jedes Benutzers als Referenzausdruck, etwa für die lokale Anmeldung an einer anderen Ressource |

Ruf sie nach `UseKeycloak` und `AddAuthServer` (oder `AddProjects`) auf.

### AspireUI

[![AspireUI](../assets/brands/aspireui.svg){ .cw-product-logo }](https://fgilde.github.io/AspireUI/)

[AspireUI](https://fgilde.github.io/AspireUI/) nutzt mit einem einzigen Aufruf nach `AddAuthServer` (oder `AddProjects`) die Anmeldung am Auth-Server der App; die Administratoren des System-Mandanten werden AspireUI-Admins:

```csharp
using Nextended.Aspire.Hosting.AspireUI;

var app = builder.AddCoworkeeApp("myapp").AddProjects();
builder.AddAspireUI().WithCoworkeeSignOn(app);
```

Der Aufruf registriert den Client `{app}-{resource}` am Auth-Server mit der Redirect-Adresse `/api/auth/sso/callback` und verwendet den Claim `role` für die Gruppen. Ist Keycloak an, leitet dich der Auth-Server wie bei der App zu Keycloak weiter. AspireUI übernimmt Einstellungen nur, solange sie leer sind; deshalb erzwingt der Aufruf die Einstellungen des AppHosts (`ASPIREUI_SET_FORCE`). Sonst bliebe mit dem Daten-Volume eines früheren Clients die alte Anmeldung bestehen.

![AspireUI, angemeldet über die App: der AppHost als Stack](../assets/screenshots/aspireui-stacks-dark.webp){ .shot loading=lazy }

### Tools melden sich am Auth-Server an

Grafana, WebDataStudio, AspireUI, Open WebUI, Midway und die Anmelde-Proxys von Kibana, Redis Commander, RedisInsight, Prometheus und Uptime Kuma (`{tool}-signin`, [oauth2-proxy](https://oauth2-proxy.github.io/oauth2-proxy/)) nutzen die Anmeldung am Auth-Server der App, mit oder ohne Keycloak. Jedes Tool bekommt einen vertraulichen Client `{app}-{tool}`, der nicht im Launcher steht und nur die Administratoren des System-Mandanten hereinlässt (`SystemAdministratorsOnly`); sie sind Admins des Tools. Die lokale Administrator-Anmeldung jedes Tools bleibt.

Zwei Tools arbeiten anders:

- **PDF-Werkzeuge.** Ihr Anmelde-Proxy (`stirlingpdf-signin`) ist für Benutzer da. Sein Client hat `Permission = "PdfTools.Use"` (`AuthClientOptions.Permission`), und der Auth-Server lässt Benutzer jedes Mandanten herein, die diese Berechtigung haben. Er prüft sie bei jeder Anmeldung und Erneuerung neu in der Datenbank, sodass eine entzogene Berechtigung auch ohne Redis ab der nächsten Erneuerung wirkt. Ein Client mit `Permission` und `SystemAdministratorsOnly` verlangt beides ([PDF-Werkzeuge](stirling-pdf.md#anmeldung)).
- **RabbitMQ.** Die Management-Oberfläche meldet dich selbst über einen öffentlichen Client an (siehe [RabbitMQ](#rabbitmq)).

Ein Tool hinter einem Proxy hat keine eigene Adresse: Das Dashboard verlinkt den Proxy, und ein Deployment veröffentlicht nur den Proxy.

Die Anmelde-Proxys (auch der von SigNoz) fordern ein Refresh-Token an und erneuern die Sitzung alle fünf Minuten am Auth-Server. Bei einem Client mit `SystemAdministratorsOnly` verweigert der Auth-Server die Erneuerung jedem, der nicht mehr Administrator des System-Mandanten ist. Wer die Rolle oder das Konto verliert, verliert also auch die Sitzung im Tool binnen Minuten, nicht erst nach den sieben Tagen des Cookies.

Solange der AppHost läuft, verwendet der Auth-Server die Adresse des Browsers als Issuer (`Coworkee:Auth:Issuer`). Mit `Coworkee:Auth:DynamicBackchannel` gibt er Containern Token, Benutzerinfo und Schlüssel unter der Adresse, unter der sie angefragt haben. So erreichen ihn die Container über das Container-Netz und der Browser über den Host. Ein Deployment nutzt für beides die öffentliche Adresse.

![Jedes Tool beginnt auf der Anmeldeseite der App (dem Auth-Server), hier dunkel](../assets/screenshots/tools-signin-dark.webp){ .shot loading=lazy }

### Open WebUI

[Open WebUI](https://openwebui.com/) ist ein Chat im Browser über die Modelle eines Ollama-Containers:

```csharp
var ollama = builder.AddOllama("ollama");
app.AddOpenWebUI(ollama);
```

Der Administrator der App meldet sich lokal an (`WEBUI_ADMIN_EMAIL`); über das Formular kann sich niemand registrieren. Mit dem Auth-Server melden sich die Administratoren des System-Mandanten darüber an und sind Admins von Open WebUI (Client `{app}-openwebui`, PKCE). Die Einstellungen kommen vom AppHost (`ENABLE_PERSISTENT_CONFIG=false`), weil Open WebUI sonst die Adressen seines ersten Starts in seiner Datenbank behielte. Die Daten liegen im Volume `{app}-openwebui-data`.

`coworkee new --ai-provider ollama --open-web-ui` (Template-Option `openWebUI`) fügt den Aufruf ein; `coworkee deploy --without openwebui` lässt es im Deployment weg.

![Open WebUI mit llama3.2 aus dem Ollama des AppHosts](../assets/screenshots/openwebui-chat-light.webp){ .shot loading=lazy }

### AspireUI in einer generierten App

`coworkee new --aspire-ui` (Template-Option `aspireUI`, standardmäßig aus) fügt AspireUI als Tool der App hinzu: den Code in `src/MyApp.AppHost/AppHost.cs`, den Paketverweis `Nextended.Aspire.Hosting.AspireUI` im AppHost und einen Abschnitt in `LOGIN.md`. Das Studio zeigt die Option neben Grafana und WebDataStudio; die Vorlage *Everything* schaltet sie ein.

`WithCoworkee(app)` tut mehr als `WithCoworkeeSignOn`:

- Der Administrator der App (`options.Administrator`, im Deployment die Deploy-Parameter) meldet sich lokal an.
- Das Daten-Volume gehört der App (`{app}-aspireui-data`).
- Ein Deployment gibt AspireUI eine öffentliche Adresse (`{app}-aspireui-url`).
- Mit einem Auth-Server kommt die Anmeldung von oben dazu.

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

## Veröffentlichen

`coworkee deploy compose|azure|k8s` veröffentlicht den AppHost für Docker Compose, Azure Container Apps oder Kubernetes. Öffentliche Adressen, Token-Zertifikate, der erste Administrator und der Mailserver werden zu Parametern, Demo-Benutzer gibt es nicht. Die Tools des AppHosts (Keycloak, Grafana, WebDataStudio, LibreTranslate, Ollama, Open WebUI, Kibana, AspireUI) werden mit deployt, außer du schaltest sie mit `DeployTool` oder `coworkee deploy --without` ab.

`PublishToDockerCompose(configure)` konfiguriert weiterhin die Compose-Umgebung (`compose => compose.WithDashboard(false)`). Fügt der AppHost vor `AddCoworkeeApp` selbst eine Umgebung hinzu, ersetzt sie die von `Coworkee:Deploy:Target`. Alles Weitere, auch was geprüft ist, steht unter [Deployment](deployment.md).
