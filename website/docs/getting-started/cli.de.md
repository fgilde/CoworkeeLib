# Kommandozeile

Das Tool `coworkee` legt eine Coworkee-Anwendung aus dem Paket `Coworkee.Templates` an, mit den Modulen, dem Branding und den Entities deiner Wahl, und übernimmt die alltäglichen Befehle: starten, Migrationen, neue Module und Entities, Paket-Updates. Außerdem startet es einen [MCP-Server](mcp.md) für KI-Agenten und öffnet Coworkee Studio, einen Desktop-Assistenten.

## Installation

```bash
dotnet tool install -g Coworkee.Cli
coworkee doctor
```

`coworkee doctor` prüft das .NET SDK (mindestens die Version aus `global.json`), ob Docker läuft und ob `dotnet-ef` installiert ist. In einer App vergleicht es auch Versionen: `dotnet-ef` mit dem EF Core der App, die Aspire-CLI mit dem Aspire-SDK des App-Hosts (eine ältere CLI, etwa 13.6 mit einem 17.0-App-Host, kann in `aspire run` hängen), die coworkee-CLI mit der `CoworkeeVersion` der App, und es warnt, wenn ein Port der Startprofile schon belegt ist. Zu jedem Befund nennt es den Befehl, der ihn behebt; der Exit-Code ist 1, wenn etwas fehlschlägt. Die Aspire-CLI ist optional; `coworkee run` nutzt `dotnet run`. Seit Aspire 17 übergibt ein einfaches `dotnet run` (und F5 in der IDE) des App-Hosts an `aspire run`; `coworkee run`, `coworkee deploy` und das Studio schalten das ab (`ASPIRE_SUPPRESS_CLI_RUN_HOOK=1`) und starten den App-Host selbst, mit seinem eigenen Log.

## Eine neue Anwendung

```bash
coworkee new Shop
cd Shop
coworkee run
```

`coworkee new` installiert `Coworkee.Templates` in der Version des Tools, legt die Solution an, erzeugt die Module einer Spezifikation, stellt die Pakete wieder her und legt die Migration an, die die gewählten Module brauchen. Die erzeugte App verweist auf die Coworkee-Pakete genau dieser Version. Der Name muss einfach sein: ein Buchstabe, dann Buchstaben oder Ziffern (`Shop`, `Crm2`). Er wird zum Präfix aller Projekte und Namespaces.

Der Migrations-Worker legt einen Administrator `admin@<name>.local` und die Benutzer von `--user` oder der Spezifikation an. Am Ende zeigt `coworkee new` einen Kasten **Sign in** mit jedem Benutzer, seinem Passwort und seinen Rollen; dieselbe Tabelle steht in `LOGIN.md` der Solution. Mit Keycloak hat der Realm dieselben Benutzer mit denselben Passwörtern.

```bash
coworkee new Shop --keycloak --user "ada@shop.test:Product Manager" --user boss@shop.test:admin
```

`--user` nimmt `email[:rolle,rolle][:admin]` und lässt sich wiederholen; das Passwort wird erzeugt. Die Benutzer stehen in `src/<Name>.Migrations/DemoUsers.cs`, das der Seed und der AppHost (für Keycloak) beide lesen. Der Seed läuft nur in der Umgebung Development; ein Deployment bekommt einen Administrator aus seinen Parametern oder wird im Browser eingerichtet (siehe [Deployment](../hosting/deployment.md#der-erste-administrator)).

## Optionen

Jede Option ist ein Schalter von `coworkee new` und, unter ihrer Id, ein Schlüssel in den `options` einer [Spezifikation](#app-spezifikationen). `coworkee options` zeigt sie mit den Gründen, sie zu wählen, `coworkee options --json` als Daten.

```bash
coworkee new Shop --no-samples --chat false --files --event-bus rabbitMq \
  --theme Forest --primary-color "#0a7d5a" --logo ./brand/logo.svg \
  --sign-in-layout Split --sign-in-media ./brand/welcome.mp4 --git
```

| Schalter | Id | Werte | Standard | |
|---|---|---|---|---|
| `-o`, `--output` | | Ordner | `./<name>` | Zielordner |
| `--spec` | | Datei | | Legt die App aus einer Spezifikation an, siehe unten; Schalter gewinnen gegen die Spezifikation |
| `--everything` | | | | Alle Optionen an, wie die Vorlage *Everything* von Studio: jeder Schalter von `coworkee options` (nicht `--git` und `--deploy-teardown`), jede API-Referenz-Oberfläche und jeder Anmeldeanbieter, RabbitMQ, Azure Blob Storage und Ollama. Mit `--spec` überschreibt es die Optionen der Spezifikation, auch ihre Werte für `eventBus`, `storage`, `aiProvider`, `apiDocs` und `signInProviders`; daneben angegebene Schalter gewinnen weiterhin |
| `--template-source` | | Datei oder Ordner | nuget.org | Template aus einer `.nupkg` oder einem Ordner installieren, offline oder für einen lokalen Build (`dotnet pack templates/Coworkee.Templates`); der Quellordner selbst ist kein Template: siehe [Testing the template from source](https://github.com/fgilde/CoworkeeLib/blob/main/templates/Coworkee.Templates/README.md#testing-the-template-from-source) |
| `--title` | `title` | Text | der Name | Anzeigetitel im Browser, in der App-Leiste, auf den Anmeldeseiten und im Aspire-Dashboard |
| `--samples`, `--no-samples` | `samples` | bool | `true` | Module Catalog (Produkte, Marken, Dashboard) und Documents mit Seiten, Tests und Demodaten |
| `--tests`, `--no-tests` | `tests` | bool | `true` | API-, Migrations-, App-Host- und Seitentests |
| `--git` | `git` | bool | `false` | `git init` im neuen Ordner |
| `--airworks` | `airworks` | bool | `false` | [AirWorks-Client](../web/airworks.md): ein Web-Desktop neben der Blazor-App mit derselben Anmeldung und API, Apps für fast alles, was die Blazor-App bietet (Einstellungen, Dateien, Daten, Chat, Berichte mit Designer, Assistent, Verwaltung); braucht Node.js |
| `--airworks-packages` | `airworksPackages` | `bundled`, `npm` | `bundled` | Woher der AirWorks-Client `@coworkee/client` und `@coworkee/airworks` nimmt: aus den Tarballs im Template oder von npm in der Version des Templates |
| `--airworks-launcher` | `airworksLauncher` | `menu`, `overlay` | `menu` | Wie der Startknopf des AirWorks-Desktops die Apps zeigt: das Startmenü von der Seite oder ein Vollbild-Raster der Apps über dem unscharfen Desktop (`Coworkee:AirWorks:Launcher` des AirWorks-Hosts) |
| `--pwa` | `pwa` | bool | `true` | [Installierbare App](../ui/phones-and-pwa.md) mit Service Worker und Offline-Seite; mit `--notifications` auch Web-Push pro Gerät (`options.UsePush()` im App-Host) |
| `--api-docs` | `apiDocs` | `swagger`, `scalar`, `redoc`, durch Kommas getrennt (in einer Spec ein Array) | `swagger` | [Referenz-Oberflächen](../web/http-api.md#api-dokumentation) der API-Doku (`Coworkee:OpenApi:Uis` der API) |
| `--api-docs-default` | `apiDocsDefault` | eine der Referenz-Oberflächen | die erste aus `apiDocs` | Die Referenz, die der Navigationseintrag *API* und `/api-docs` öffnen (`Coworkee:OpenApi:DefaultUi`); muss in `apiDocs` stehen |
| `--repository` | `repository` | Text | | GitHub-Repository als `owner/repo`: Die README bekommt ein [QuickRun](https://quickrun.org)-Badge. Jede App hat eine `quickrun.yml`, die den App-Host startet |
| `--auditing` | `auditing` | bool | `true` | Seiten für Audit-Log, Verlauf und Wiederherstellen; das Protokoll selbst wird immer geschrieben |
| `--notifications` | `notifications` | bool | `true` | Benachrichtigungen in der App mit Sammel-Mails |
| `--chat` | `chat` | bool | `true` | Direkt- und Gruppenchat |
| `--reports` | `reports` | bool | `true` | [Berichte und Dashboards](../modules/reporting.md) über den OData-Sets |
| `--ai` | `ai` | bool | `true` | KI-Assistent mit einem Anbieter der App und Protokoll der Tool-Aufrufe |
| `--mcp` | `mcp` | bool | `true` | [MCP-Server](../modules/mcp.md) (`/mcp`) für ChatGPT, Claude und andere MCP-Clients, ohne KI-Anbieter der App |
| `--dynamic-registration` | `dynamicRegistration` | bool | `true` | MCP-Clients registrieren sich selbst am Auth-Server (OAuth Dynamic Client Registration, [MCP-Server](../modules/mcp.md#clients-die-sich-selbst-registrieren)); braucht `--mcp` |
| `--backup` | `backup` | bool | `true` | Datenbank-Backups aus den Admin-Seiten |
| `--retention` | `retention` | bool | `true` | [Aufbewahrung](../modules/retention.md): Tage pro Art von Daten, ein nächtlicher Job und die Admin-Seite *Aufbewahrung* |
| `--files` | `files` | bool | `false` | Ordner und Dateien mit Vorschau und Rechten pro Ordner |
| `--features` | `features` | bool | `false` | Features, Editionen und die Mandantenverwaltung |
| `--social` | `social` | bool | `false` | Kommentare, Tags, Bewertungen und Reaktionen |
| `--workflows` | `workflows` | bool | `false` | Zustände, Übergänge und Genehmigungen für Entities; mit den Beispielen durchlaufen Produkte eine Freigabe |
| `--elsa` | `elsa` | bool | `false` | Elsa Workflows 3 in der API (braucht `--workflows`) |
| `--elsa-studio` | `elsaStudio` | bool | `false` | [Workflow-Designer](../modules/workflows-elsa.md#elsa-studio): Elsa Studio als Projekt `MyApp.ElsaStudio` im App-Host, angemeldet am Auth-Server (braucht `--elsa`) |
| `--webhooks` | `webhooks` | bool | `false` | Ausgehende Webhooks mit signierter Zustellung, Wiederholungen und Zustellprotokoll; jede Entity sendet Ereignisse, mit Filtern pro Endpunkt und einer Einstellungsseite |
| `--alerts` | `alerts` | bool | `false` | Regelalarme auf jeder Entity: überfällige, veraltete oder zu stark geänderte Zeilen benachrichtigen die Menschen, die es wissen müssen, mit offenen Alarmen, Bestätigung und Verlauf; braucht die Benachrichtigungen |
| `--extraction` | `extraction` | bool | `false` | [Dokumentextraktion](../modules/extraction.md): Felder aus PDFs, Scans und Bildern mit dem KI-Modell, mit Beleg je Wert, Korrekturen und PDF-Import; braucht `--ai` |
| `--cms` | `cms` | bool | `false` | [CMS-Seiten](../modules/cms.md) in Markdown oder HTML mit Versionen und Zugriffsregeln, in Navigation, Kopfzeile und Fußzeile |
| `--dynamic-entities` | `dynamicEntities` | bool | `false` | [Dynamische Entitäten](../modules/dynamic-entities.md): Schemas, die Administratoren zur Laufzeit anlegen, ihre Datensätze als Entity Sets mit Listen, Dialogen und Datensatzseiten; braucht `--files`; mit Beispielen die Demo-Schemas DemoCustomer und DemoMove |
| `--external-apis` | `externalApis` | bool | `false` | [Externe APIs](../modules/external-apis.md): Verbindungen, Operationen aus OpenAPI und Bindungen, die Datensätze an andere Systeme senden, als Server-Jobs mit Wiederholungen, Statusabfrage und Protokoll |
| `--pdf` | `pdf` | bool | `false` | [Dokumentvorlagen](../modules/pdf.md) in HTML und Scriban, gerendert von Gotenberg; Tabellenexport, geplante Exporte und Export-Mail bekommen PDF |
| `--developer-portal` | `developerPortal` | bool | `false` | [Entwicklerportal](../web/developer-portal.md) unter `/developer` mit SDK-Downloads, die Kiota erzeugt (`Coworkee.Developer`, `Coworkee:OpenApi:Portal`) |
| `--widgets` | `widgets` | bool | `false` | [Web-Komponenten](../web/web-components.md) für andere Websites: die Widgets-App `MyApp.Widgets` und die Widgets der App `MyApp.Widgets.Components`, ausgeliefert von der API unter `/widgets` mit dem Loader `cw.js` (`Coworkee.Widgets.Server`) |
| `--extended-attributes` | `extendedAttributes` | bool | `false` | Schlüssel/Wert-Attribute für beliebige Entities (das Documents-Beispiel bringt sie ohnehin mit) |
| `--elasticsearch` | `elasticsearch` | bool | `false` | Suchindex; der App-Host ergänzt den Container der Suchmaschine |
| `--search-engine` | `searchEngine` | `elasticsearch`, `openSearch`, `meilisearch` | `elasticsearch` | Die Suchmaschine des Suchindex (mit `--elasticsearch`): ihr Paket, Modul und Container, siehe [Suche](../modules/search.md#die-suchmaschinen-im-vergleich) |
| `--event-bus` | `eventBus` | `none`, `inProcess`, `rabbitMq` | `none` | Integrationsereignisse über die Outbox; `rabbitMq` ergänzt den Transport und einen RabbitMQ-Container |
| `--client-entities` | `clientEntities` | bool | `false` | Browser-Kopien von OData-Sets mit `[ClientEntity]`; Entities der Spezifikation mit `clientEntity` schalten es ein |
| `--keycloak` | `keycloak` | bool | `false` | Keycloak-Container als externe Anmeldung |
| `--sign-in-providers` | `signInProviders` | `google`, `microsoft`, `entraid`, `apple`, `linkedin`, `auth0`, `github`, `spotify`, `discord`, durch Kommas getrennt (in einer Spec ein Array) | keine | Schaltflächen für Anmeldeanbieter: je ein `options.Use<Anbieter>SignIn()` im App-Host, dessen Parameter `<scheme>-client-id` und `<scheme>-client-secret` (Apple: `-team-id`, `-key-id`, `-private-key`) aus den User Secrets oder dem Deployment kommen, und die Schaltflächen mit Symbol und Text; `apple`, `github`, `spotify` und `discord` fügen `Coworkee.Auth.OAuth` zur API und zum Auth-Server hinzu |
| `--storage` | `storage` | `fileSystem`, `azureBlob` | `fileSystem` | Blob-Speicher; `azureBlob` startet Azurite im App-Host |
| `--ai-provider` | `aiProvider` | `anthropic`, `openAI`, `azureOpenAI`, `gemini`, `openRouter`, `mistral`, `groq`, `deepSeek`, `xai`, `together`, `fireworks`, `ollama`, `lmStudio`, `openAICompatible` | `anthropic` | Modellanbieter des [Assistenten](../modules/ai.md#anbieter); `ollama` startet Ollama im App-Host, `lmStudio` nutzt LM Studio auf demselben Rechner |
| `--ai-model` | `aiModel` | Text | | Modell des Anbieters (Azure OpenAI: der Deployment-Name); leer nimmt den Standard des Anbieters |
| `--ai-endpoint` | `aiEndpoint` | http(s)-Adresse | | Basisadresse für Azure OpenAI, `openAICompatible` oder einen Anbieter hinter einem Proxy; der Schlüssel kommt in die User Secrets des App-Hosts (`Parameters:ai-apikey`), nie in die Spezifikation |
| `--redis` | `redis` | bool | `true` | Redis-Container für Backplane, Anwesenheit, Cache-Invalidierung und Sitzungen über Instanzen hinweg ([Redis](../hosting/redis.md)) |
| `--redis-commander` | `redisCommander` | bool | `false` | Redis Commander neben Redis (mit `--redis`), hinter oauth2-proxy mit der Anmeldung des Auth-Servers für Administratoren des System-Mandanten ([Redis-Tools](../hosting/redis.md#redis-commander-und-redisinsight)) |
| `--redis-insight` | `redisInsight` | bool | `false` | RedisInsight neben Redis (mit `--redis`), angemeldet wie Redis Commander ([Redis-Tools](../hosting/redis.md#redis-commander-und-redisinsight)) |
| `--antivirus` | `antivirus` | bool | `false` | ClamAV-Container, auch im Deployment: jeder Upload wird vor dem Speichern geprüft, eine infizierte Datei mit dem Fund abgelehnt ([Virenscan](../modules/storage.md#virenscan)) |
| `--ocr` | `ocr` | bool | `false` | Apache-Tika-Container mit Tesseract-OCR, auch im Deployment: der Text von PDFs, Office-Dateien, Mails, Scans und Bildern für die Dokumentextraktion ([OCR und Textextraktion](../modules/extraction.md#ocr-und-textextraktion-apache-tika)); braucht `--extraction` |
| `--grafana` | `grafana` | bool | `true` | Grafana mit Prometheus, Loki, Tempo und Collector: Telemetrie jedes Dienstes, die App-Datenbank und Dashboards ([Grafana und WebDataStudio](../hosting/observability.md)) |
| `--signoz` | `signoz` | bool | `false` | SigNoz mit ClickHouse und Collector: Traces, Metriken, Logs, Dashboards und Alert-Regeln in einer Oberfläche, neben oder statt Grafana ([SigNoz](../hosting/observability.md#signoz)) |
| `--web-data-studio` | `webDataStudio` | bool | `true` | WebDataStudio, verbunden mit der App-Datenbank ([Grafana und WebDataStudio](../hosting/observability.md)) |
| `--open-web-ui` | `openWebUI` | bool | `false` | Open WebUI neben Ollama (mit `--ai-provider ollama`), ein Chat über die lokalen Modelle; Administratoren des System-Mandanten melden sich am Auth-Server an ([Open WebUI](../hosting/aspire.md#open-webui)) |
| `--kibana` | `kibana` | bool | `false` | Kibana neben Elasticsearch, OpenSearch Dashboards neben OpenSearch, nichts bei Meilisearch (mit `--elasticsearch`), Anmeldung über den Auth-Server für Administratoren des System-Mandanten ([Kibana](../hosting/aspire.md#kibana)) |
| `--n8n` | `n8n` | bool | `false` | n8n-Workflow-Automatisierung für Integrationen mit anderen Systemen; Administratoren des System-Mandanten melden sich einmal am Auth-Server der App an, mit Beispielen und Webhooks ein Beispiel-Workflow ([n8n](../hosting/n8n.md)) |
| `--midway` | `midway` | bool | `false` | Midway, ein Debugging-Proxy: eine Admin-Einstellung (standardmäßig aus) leitet die ausgehenden Aufrufe der Dienste darüber, sein Capture-Listener nimmt Webhook-Tests an; Administratoren des System-Mandanten melden sich am Auth-Server der App an ([Midway](../hosting/midway.md)) |
| `--uptime-kuma` | `uptimeKuma` | bool | `false` | Uptime Kuma: ein Monitor für jeden Dienst und jedes Tool und eine öffentliche Statusseite, bei jedem Start eingerichtet; Administratoren des System-Mandanten melden sich am Auth-Server der App an ([Uptime Kuma](../hosting/uptime-kuma.md)) |
| `--stirling-pdf` | `stirlingPdf` | bool | `false` | PDF-Werkzeuge (Stirling-PDF) für die Benutzer: zusammenfügen, teilen, komprimieren, umwandeln, OCR, signieren; Benutzer mit `PdfTools.Use` melden sich am Auth-Server der App an und öffnen ein PDF der App aus deren Dateiansicht darin ([PDF-Werkzeuge](../hosting/stirling-pdf.md)) |
| `--aspire-ui` | `aspireUI` | bool | `false` | AspireUI im AppHost, um weitere Apps und Stacks neben der App zu hosten und auszuprobieren; seine Administratoren melden sich am Auth-Server der App an ([AspireUI](../hosting/aspire.md#aspireui-in-einer-generierten-app)) |
| `--database` | `database` | `postgres`, `sqlServer`, `sqlite` | `postgres` | Datenbank-Engine, siehe [Datenbank-Provider](../fundamentals/persistence.md#datenbank-provider); `sqlServer` startet einen SQL-Server-Container, `sqlite` eine Datei ohne Container. Sicherungen brauchen `postgres` oder `sqlServer` |
| `--theme` | `theme` | `Ocean`, `Coworkee`, `Classic`, `Forest`, `Midnight`, `Sunset`, `HighContrast`, `Octo`, `Code`, `Arctic`, `Vampire`, `Solar`, `Atom`, `Paper`, `Aubergine`, `GitHub`, `LinkHub`, `Terminal`, `Slate`, `Ember`, `Mint` | `Ocean` | Standard-Theme |
| `--primary-color` | `primaryColor` | `#rrggbb` | | Markenfarbe: Die App bekommt ein eigenes Theme auf Basis von `--theme`, benannt wie der Titel, als Standard |
| `--secondary-color` | `secondaryColor` | `#rrggbb` | | Zweite Markenfarbe |
| `--logo` | `logo` | Datei | Coworkee-Symbol | Wird in den Web-Client kopiert; App-Leiste, Browser-Tab und Anmeldeseiten |
| `--sign-in-layout` | `signInLayout` | `Card`, `Split`, `Slide`, `Spotlight`, `Poster`, `Stack`, `Minimal` | `Slide` | Layout der [Anmeldeseiten](../security/sign-in-pages.md); `Glass` und `Aurora` aus älteren Spezifikationen werden zu `Card` mit `signInSurface Glass` oder `signInAnimation Aurora` |
| `--sign-in-media` | `signInMedia` | Datei oder http(s)-Adresse | | Bild oder Video des zweiten Hintergrunds (Split, Slide, Poster, Stack) oder hinter dem Ladebildschirm (`--loading-screen SignInMedia`, jedes Layout); eine Datei wird nach `wwwroot/media` des Web-Clients kopiert |
| `--sign-in-media-side` | `signInMediaSide` | `Left`, `Right` | `Left` | Seite des Mediums, des Posters oder des schwebenden Panels (Split, Slide, Spotlight, Poster) |
| `--sign-in-panel-fill` | `signInPanelFill` | Farbe oder Füllungs-JSON | | Der zweite Hintergrund als Farbe oder Verlauf ohne Medium (Split, Slide, Poster, Stack), siehe [Füllungen der Anmeldeseiten](#fullungen-der-anmeldeseiten) |
| `--sign-in-background` | `signInBackground` | Datei oder http(s)-Adresse | | Bild oder Video hinter der ganzen Seite (bei Split und Poster die Formularseite); eine Datei wird nach `wwwroot/media` kopiert |
| `--sign-in-page-fill` | `signInPageFill` | Farbe oder Füllungs-JSON | | Der Seitenhintergrund als Farbe oder Verlauf ohne `signInBackground` |
| `--sign-in-background-dim` | `signInBackgroundDim` | 0 bis 90 | | Abdunkeln des Hintergrundbilds in Prozent (Card, Slide, Spotlight, Stack, Minimal) |
| `--sign-in-surface` | `signInSurface` | `Solid`, `Glass` | `Solid` | Karte oder Panel des Formulars (Card, Spotlight) |
| `--sign-in-animation` | `signInAnimation` | `None`, `Aurora` | `None` | Treibende Farbfelder hinter dem Formular (Card, Spotlight, Stack, Minimal) |
| `--sign-in-tilt` | `signInTilt` | 0 bis 12 | | Drehung der Karten hinter dem Formular in Grad (Stack) |
| `--sign-in-logo-size` | `signInLogoSize` | `Small`, `Medium`, `Large` | `Medium` | Das Logo über dem Formular (Minimal) |
| `--sign-in-background-video` | `signInBackgroundVideo` | Videodatei oder http(s)-Adresse | | Video über dem Seitenhintergrund, stumm und in Schleife; eine Datei wird nach `wwwroot/media` kopiert |
| `--sign-in-field-style` | `signInFieldStyle` | `Stacked`, `Floating`, `Inline` | `Stacked` | Wo die Beschriftungen der Felder stehen, siehe [Bausteine des Aussehens](../security/sign-in-pages.md#bausteine-des-aussehens) |
| `--sign-in-font` | `signInFont` | `System`, `Inter`, `Montserrat`, `Roboto`, `Open Sans`, `Lato`, `Poppins`, `Source Sans 3`, `Nunito` | `System` | Schrift der Anmeldeseiten; `System` ist die des Themes |
| `--sign-in-corners` | `signInCorners` | `Round`, `Soft`, `Square` | `Round` | Ecken der Karte, der Felder und der Schaltflächen |
| `--sign-in-language-switch` | `signInLanguageSwitch` | `Hidden`, `Globe`, `List` | `Hidden` | Eine Auswahl der Sprachen der App auf den Anmeldeseiten |
| `--sign-in-provider-buttons` | `signInProviderButtons` | `IconAndText`, `IconOnly`, `Text` | `IconAndText` | Wie die Schaltflächen der Anmeldeanbieter aussehen (mit `--sign-in-providers`) |
| `--loading-screen` | `loadingScreen` | `Animated`, `SignInMedia`, `Plain` | `Animated` | Hintergrund des [Ladebildschirms](../modules/theming.md#ladebildschirm) |
| `--mapping` | `mapping` | `manual`, `mapperly` | `manual` | DTO-Mapping erzeugter Entities, siehe [DTOs und Mapping](../fundamentals/dtos.md) |
| `--languages` | `languages` | `en`, `de`, `fr`, `es`, `it`, `pt`, `pt-BR`, `nl`, `pl`, `ja`, `zh` und 28 weitere (`coworkee options`), durch Kommas getrennt (in einer Spezifikation ein Array) | `en`, `de` | Sprachen von Anfang an; die ohne mitgelieferte Texte werden beim ersten Start [maschinell übersetzt](../modules/localization.md#maschinelle-ubersetzung) |
| `--default-language` | `defaultLanguage` | eine der Sprachen | `en` | Sprache der Benutzer, die keine gewählt haben; muss unter `languages` sein |
| `--translation-provider` | `translationProvider` | `libreTranslate`, `myMemory`, `deepL`, `azure`, `google`, `ai`, `none` | `libreTranslate` | [Übersetzungsdienst](../modules/localization.md#maschinelle-ubersetzung); `libreTranslate` startet einen Container mit den Modellen der Sprachen, die mit Schlüssel lesen `Parameters:translation-key` (und `translation-region`) aus den User Secrets des AppHosts. `none` geht nur mit den mitgelieferten Sprachen, `ai` braucht den KI-Assistenten |
| `--translation-source` | `translationSource` | `en`, `de` | `en` | Sprache, von der aus übersetzt wird |
| `--color-mode` | `colorMode` | `system`, `light`, `dark` | `system` | Standard-Farbmodus, angelegt als systemweite Einstellung `Theme.Mode` |
| `--registration` | `registration` | bool | `true` | Selbstregistrierung auf der Anmeldeseite, angelegt als Einstellung `Account.AllowRegistration` |
| `--github-actions` | `githubActions` | bool | `false` | `.github/workflows/ci.yml`: Build und Tests bei jedem Push und Pull Request |
| `--deploy-workflow` | `deployWorkflow` | `none`, `azure` | `none` | `.github/workflows/deploy-azure.yml`: Jeder Push auf `deployBranches` deployt den Branch nach Azure Container Apps, eine Ressourcengruppe je Branch, siehe [Deployment](../hosting/deployment.md#jeden-branch-mit-github-actions-deployen) |
| `--deploy-resource-group-prefix` | `deployResourceGroupPrefix` | Text | der Name der App | Die Ressourcengruppen heißen `<präfix>-<branch>` |
| `--deploy-location` | `deployLocation` | Text | `germanywestcentral` | Azure-Region der Umgebungen |
| `--deploy-branches` | `deployBranches` | Text, durch Kommas getrennt | `main` | Branches, die der Workflow deployt; `*` passt wie in GitHub |
| `--deploy-teardown` | `deployTeardown` | bool | `false` | Das Löschen eines Branches löscht seine Ressourcengruppe mit allem darin (nie den Standard-Branch) |
| `--devcontainer` | `devcontainer` | bool | `false` | `.devcontainer/devcontainer.json` mit dem .NET SDK und Docker in Docker (Codespaces, VS Code) |

Ein bool-Schalter ohne Wert bedeutet `true` (`--files`), `--chat false` schaltet aus.

**Optionen, die eine andere brauchen.** Manche Optionen gelten nur mit einer anderen: `--airworks-packages` und `--airworks-launcher` mit `--airworks`, `--ai-provider`, `--ai-model` und `--ai-endpoint` mit dem KI-Assistenten (`--ai`), `--dynamic-registration` mit `--mcp`, `--backup` mit `--database postgres` oder `sqlServer`, `--elsa` mit `--workflows`, `--dynamic-entities` mit `--files`, `--elsa-studio` mit `--elsa`, `--kibana` und `--search-engine` mit `--elasticsearch`, `--redis-commander` und `--redis-insight` mit `--redis`, `--open-web-ui` mit `--ai-provider ollama`, `--sign-in-media` und `--sign-in-panel-fill` mit einem Layout mit zweitem Hintergrund (`Split`, `Slide`, `Poster`, `Stack`; das Medium auch mit `--loading-screen SignInMedia`), `--sign-in-media-side` mit `Split`, `Slide`, `Spotlight` oder `Poster` und das Aussehen mit den Layouts, die es bieten (`--sign-in-surface`, `--sign-in-animation`, `--sign-in-background-dim`, `--sign-in-tilt`, `--sign-in-logo-size`, siehe Tabelle). Ohne sie fragt die CLI nicht danach (es gibt keine Rückfragen, jeder Wert ist ein Schalter oder ein Schlüssel der Spezifikation), gibt sie nicht weiter, die App ist also die ohne den Schalter, und warnt: `warn  airworksPackages: ignored, it only matters with airworks (coworkee options).` `coworkee spec validate` gibt dieselben Warnungen nach `ok` aus. `coworkee options` nennt die Voraussetzung (`Needs: airworks`), `--json` als `dependsOn`, und das Studio deaktiviert die Karte, mit dem Grund als Tooltip, bis die andere Option an ist. `--backup true` mit `sqlite` bleibt ein Fehler.

**Links.** `coworkee options` gibt die Webseite dessen aus, was eine Option mitbringt (`More:`): Git, AirWorks, installierbare Web-Apps, GitHub, Elsa, Elasticsearch, Kibana, Keycloak, Redis, Redis Commander, RedisInsight, Grafana, WebDataStudio, Open WebUI, AspireUI, GitHub Actions und den Dev-Container; bei Auswahlen eine Zeile je Produkt (`More (postgres):`): npm, PostgreSQL, SQL Server, SQLite, RabbitMQ, Azure Blob Storage, Mapperly, Ollama, LM Studio, LibreTranslate, MyMemory, DeepL, Azure AI Translator und Google Cloud Translation. `--json` enthält sie als `infoUrl` der Option und der Auswahl. Das Studio zeigt sie als Öffnen-Knopf auf der Karte.

Die mitgelieferte erste Migration deckt die Standardmodule ab (mit oder ohne Beispiele). Schaltest du ein Modul mit Tabellen ein oder aus (Chat, KI, Berichte, Backup, Aufbewahrung, Benachrichtigungen, Dateien, Features, Social, Workflows, Webhooks, Regelalarme, CMS-Seiten, dynamische Entitäten, Event-Bus, erweiterte Attribute ohne Beispiele) oder wählst eine andere Datenbank als `postgres`, lässt das Template die Migration weg und `coworkee new` legt nach dem Restore `Initial` mit `dotnet ef` an. Mit reinem `dotnet new` führst du `coworkee migrations add Initial` einmal selbst aus.

## App-Spezifikationen

Eine Spezifikation beschreibt die ganze App als JSON: Name, Optionen, Branding und Feature-Module mit ihren Entities. Coworkee Studio und der [MCP-Server](mcp.md) arbeiten mit diesem Format.

```bash
coworkee spec example > shop.json    # ein vollständiges Beispiel
coworkee spec schema > spec.schema.json
coworkee spec validate shop.json
coworkee spec show shop.json         # was die Spezifikation erzeugt: Bibliotheksmodule an und aus, Optionen, eigene Module
coworkee new --spec shop.json
```

Mit der CLI kommen zehn Startvorlagen (ERP, HR-Selfservice, Reparaturwerkstatt, Recruiting, CRM, Helpdesk, Asset-Portal, kleiner Shop, Events, Anträge mit Freigabe), jede mit ihren Abläufen als [Workflows](#workflows): `coworkee specs list` zählt sie auf, `coworkee new Sales --template-spec crm` legt eine an, `coworkee specs show crm > crm.json` gibt sie aus, damit du sie vorher anpassen kannst. Auf der Seite [Startvorlagen](gallery.md) gibt es sie zum Herunterladen, dazu einen kleinen Assistenten, der eine Spezifikation im Browser schreibt.

```json title="shop.json"
{
  "name": "Shop",
  "output": "shop",
  "options": { "samples": false, "chat": false, "files": true, "mapping": "manual", "languages": [ "en", "de" ], "defaultLanguage": "de" },
  "branding": {
    "title": "Acme Shop",
    "theme": "Forest",
    "primaryColor": "#0a7d5a",
    "logo": "brand/logo.svg",
    "signInLayout": "Split",
    "signInMedia": "brand/welcome.mp4"
  },
  "modules": [
    {
      "name": "Sales",
      "entities": [
        {
          "name": "Customer",
          "properties": [
            { "name": "Name", "required": true, "maxLength": 200, "display": true },
            { "name": "Email", "type": "email", "unique": true },
            { "name": "IsActive", "type": "bool", "default": "true", "facet": true }
          ]
        },
        {
          "name": "Order",
          "clientEntity": true,
          "mapping": "mapperly",
          "properties": [
            { "name": "Number", "required": true, "maxLength": 50, "unique": true },
            { "name": "Customer", "type": "reference", "reference": "Customer", "required": true, "inverse": "Orders", "facet": true },
            { "name": "Status", "type": "enum", "enum": "OrderStatus", "required": true, "default": "Open", "facet": true },
            { "name": "Total", "type": "money", "required": true },
            { "name": "OrderedOn", "type": "dateOnly", "label": "Order date" },
            { "name": "Note", "type": "text" }
          ]
        }
      ]
    }
  ],
  "enums": [ { "name": "OrderStatus", "values": [ "Open", "Paid", "Shipped" ] } ]
}
```

- `modules` sind deine eigenen Module mit ihren Entitäten. Die Module der Bibliothek (Audit-Log, Chat, Dateien, ...) sind Optionen unter `options`, und eine selbst geschriebene Spezifikation nennt nur, was von den Standardwerten abweicht: ohne `"chat": false` hat die App den Chat, eine Spezifikation der Standardwerte enthält also kein Modul. Das Studio schreibt deshalb jedes Bibliotheksmodul mit `true` oder `false`; `coworkee spec show` gibt dasselbe für jede Spezifikation aus (`Library modules on:` / `off:`, dann jede andere Option mit ihrem Wert, `(unused)` wo sie ignoriert wird, und deine eigenen Module).
- `options` nimmt die Ids aus der Tabelle oben; `branding` nimmt `title`, `theme`, `primaryColor`, `secondaryColor`, `logo`, `signInLayout`, `signInMedia`, `signInMediaSide`, `loadingScreen`, `signInPanelFill`, `signInBackground`, `signInPageFill`, `signInBackgroundDim`, `signInSurface`, `signInAnimation`, `signInTilt`, `signInLogoSize`, `signInBackgroundVideo`, `signInFieldStyle`, `signInFont`, `signInCorners` und `signInLanguageSwitch` und gewinnt gegen dieselben Ids in `options`.
- Dateien und `output` sind relativ zur Spezifikation und müssen in ihrem Ordner bleiben (keine absoluten Pfade, kein `..`). Ein Logo ist ein Bild (svg, png, jpg, jpeg, webp, gif, ico), das Anmeldemedium ein Bild, ein Video (mp4, webm, ogg) oder eine http(s)-Adresse: Beide liegen danach öffentlich im Web-Client. Eine als Schalter angegebene Datei (`--logo C:\brand\logo.svg`) darf überall liegen. Kommentare und abschließende Kommas sind erlaubt.
- Der Titel landet unverändert in Code und HTML und darf daher kein `"`, `\`, `<`, `>`, `@` und keine Steuerzeichen enthalten.
- Typen der Eigenschaften: `string`, `int`, `long`, `decimal`, `double`, `bool`, `dateTime` (`DateTimeOffset`), `guid`, `dateOnly`, `timeOnly`, `text` (langer Text, mehrzeilig im Formular, keine Listenspalte), `email` und `url` (Strings mit Prüfung, 256 und 2000 Zeichen, sofern `maxLength` nichts anderes sagt), `money` (Decimal mit `precision` 18 und `scale` 2, sofern nicht angegeben), `enum` und `reference`. Eine Eigenschaft ohne `required` ist nullable; `maxLength` gilt für Strings, E-Mails und URLs, `precision` und `scale` für Decimal und Money.
- `enum` nennt einen Eintrag aus `enums` (Werte in ihrer Reihenfolge, der erste ist der Standard). Das Enum landet in den Contracts, reist in JSON und OData mit seinem Namen und erscheint mit seinen Namen in Liste, Formular und Facetten.
- `reference` verweist auf eine andere Entity über ihren Namen (`Customer`) oder mit Modul (`Crm.Customer`): die Eigenschaft ist die Navigation, `<Name>Id` der Fremdschlüssel. `referenceDisplay` ist die Texteigenschaft des Ziels, die Liste und Auswahl zeigen (Standard: seine Anzeige-Eigenschaft), `onDelete` ist `restrict` (Standard), `cascade` oder `setNull` (nur für optionale Referenzen), `inverse` gibt dem Ziel eine Sammlung (nur im selben Modul). Ein Modul darf andere Module referenzieren, solange keines zurückverweist.
- `default` setzt den Anfangswert von Zahlen, Bools, Enums und Texten; `unique` legt einen eindeutigen Index je Mandant und eine Prüfung im Command an; `label` ist die Beschriftung von Spalte und Feld; `display` markiert den Text, der eine Zeile benennt; `searchable` (Standard: true für Texte) nimmt sie ins Suchfeld; `facet` bietet sie als Facette neben der Liste an (Bools, Enums, Referenzen, ganze Zahlen, Strings).
- `plural` benennt Tabelle, OData-Set, Route und Seite (Standard: ein englischer Plural des Namens). `mapping` übersteuert die Option `mapping`.
- Namen von Entities dürfen keine Namespaces der App sein (`Application`, `Contracts`, `Infrastructure`, `Domain`, `Features`, `Persistence`, `Permissions`, `Endpoints`): In der App würde der Namespace den Typ verdecken.

### Füllungen der Anmeldeseiten

`signInPageFill` und `signInPanelFill` (und dieselben Schlüssel in `branding`) nehmen eine Farbe oder einen Verlauf. Eine Farbe ist `#rgb`, `#rrggbb`, `#rrggbbaa`, `rgb()`, `rgba()`, `hsl()` oder `hsla()` nur mit Zahlen oder eine Theme-Farbe: `primary`, `secondary`, `tertiary`, `background` oder `surface`. Alles andere ist ein Fehler, denn der Wert landet im Stylesheet der Anmeldeseiten. Ein Verlauf hat eine Art `kind` (`linear`, `radial`, `conic`), einen Winkel `angle` (0 bis 359, 0 zeigt nach oben), zwei bis acht Stopps `stops` mit `color` und `position` (0 bis 100) und `animated`. Auf der Kommandozeile ist die Füllung eine Farbe oder ihr JSON (`--sign-in-page-fill "#0a7d5a"`).

```json
"branding": {
  "signInLayout": "Spotlight",
  "signInSurface": "Glass",
  "signInPageFill": {
    "gradient": { "kind": "linear", "angle": 135, "animated": true,
      "stops": [ { "color": "primary", "position": 0 }, { "color": "#1d3c78", "position": 55 }, { "color": "secondary", "position": 100 } ] }
  }
}
```

Layout, Medium und seine Seite, die Hintergrunddatei und der Ladebildschirm gehen in den AppHost (`options.SignIn`). Füllungen, Oberfläche, Animation, Abdunkeln, Neigung und Logogröße schreibt `coworkee new` nach `Coworkee:Auth:Design` der `appsettings.json` von Auth-Server und API, in der Schreibweise von `SignInDesign`, nur wo sie vom Standard abweichen und das Layout sie bietet:

```json
{ "Coworkee": { "Auth": { "Design": {
  "PageFill": { "Gradient": { "Kind": "Linear", "Angle": 135, "Stops": [ { "Color": "primary", "Position": 0 }, { "Color": "#1d3c78", "Position": 55 }, { "Color": "secondary", "Position": 100 } ], "Animated": true } },
  "Surface": "Glass"
} } } }
```

### Workflows

```json
{
  "name": "Request",
  "properties": [
    { "name": "Title", "required": true, "maxLength": 200, "display": true },
    { "name": "DecidedOn", "type": "dateTime" }
  ],
  "workflow": {
    "initial": "Draft",
    "transitions": [
      { "name": "Submit", "from": ["Draft"], "to": "In review" },
      { "name": "Reopen", "from": ["Rejected"], "to": "Draft", "permission": "Reopen", "comment": true }
    ],
    "states": [
      {
        "name": "In review",
        "color": "warning",
        "approval": { "approved": "Approved", "rejected": "Rejected", "roles": ["Approver"], "dueInDays": 3, "remindAfterDays": 1, "notByRequester": true }
      },
      { "name": "Approved", "color": "success", "stamp": "DecidedOn", "notify": "Purchasing" },
      { "name": "Rejected", "color": "error", "stamp": "DecidedOn" }
    ]
  }
}
```

- `workflow` gibt einer Entity die Zustände, Übergänge und Genehmigungen von [Workflows und Genehmigungen](../modules/workflows.md) und schaltet die Option `workflows` ein. Die CLI schreibt `Features/<Plural>/<Name>Workflow.cs` mit der Deklaration (`AddCoworkeeWorkflows`), registriert sie im Modul und setzt eine Spalte *Status* mit dem Zustand und seinen Aktionen in die Liste; offene Genehmigungen warten auf der Seite *Genehmigungen* (`/workflows/approvals`). Bedingungen (`When`), Aktionen (`Then`, `OnEnter`) und alles, was die Spezifikation nicht abdeckt, kommen danach in diese Datei.
- `initial` ist der Zustand einer neuen Zeile. Ein Übergang hat einen `name` (die Aktion, die man anklickt), die Zustände, aus denen er startet (`from`), und den Zustand, zu dem er führt (`to`). `permission` ist eine Berechtigung der Entity, ohne Angabe `Edit`, oder eine eigene wie `Ship`, die als `<Modul>.<Plural>.Ship` für Rollen entsteht. `comment` fragt nach einer Begründung.
- `states` führen nur Zustände auf, die etwas tun: `color` des Chips (`primary`, `secondary`, `info`, `success`, `warning`, `error`), `stamp` eine optionale `dateTime`-Eigenschaft, die beim Eintritt gesetzt wird, `notify` eine Rolle, deren Mitglieder dann benachrichtigt werden, und `approval`: Die Mitglieder von `roles` (Rollen der Spezifikation oder `admin`) entscheiden, einer reicht, mit optionaler Frist (`dueInDays`), einer Erinnerung (`remindAfterDays`) und `notByRequester`; danach geht der Workflow zu `approved` oder `rejected` weiter.
- `mirrorTo` nennt eine optionale Text-Eigenschaft, die den Namen des Zustands zusätzlich bekommt, für Berichte und für Client-Entities, deren Statusspalte darauf filtert, sortiert und gruppiert. Die gespiegelte Eigenschaft und die Zeitstempel setzt der Workflow, deshalb stehen sie nicht im Formular.
- Namen von Zuständen und Übergängen laufen durch den Localizer; nimm sie für andere Sprachen in die Texte der App auf.

### Benutzer und Rollen

```json
"roles": [ { "name": "Sales", "description": "Takes orders", "permissions": [ "Sales.Customers.View", "Sales.Orders.View", "Sales.Orders.Create", "Sales.Orders.Edit" ] } ],
"users": [
  { "email": "ada@shop.test", "displayName": "Ada Lovelace", "roles": [ "Sales" ] },
  { "email": "grace@shop.test", "roles": [ "User" ], "admin": true, "password": "Grace-2026!" }
]
```

- `roles` werden neben den eigenen Rollen der Vorlage angelegt (mit Beispielen *Product Manager* und *Brand Manager*, ohne *User*). Die Berechtigungen müssen zur App gehören: die der gewählten Module (`Identity.Users.View`, `Chat.Use`, `Reports.View`, ...), der Beispiele, `<Modul>.<Plural>.View|Create|Edit|Delete` der Entities der Spezifikation und die eigenen Berechtigungen ihrer Workflow-Übergänge (`<Modul>.<Plural>.Ship`); die Prüfung zählt sie auf.
- `users` brauchen eine E-Mail; `displayName` ist ohne Angabe der Teil vor `@`, `roles` nennt Rollen der Spezifikation oder der Vorlage, `admin` gibt alle Berechtigungen. Ohne `password` wird eines erzeugt; ein angegebenes braucht 8 Zeichen mit Groß- und Kleinbuchstaben, einer Ziffer und einem Sonderzeichen.

`coworkee spec validate` und `coworkee new` melden jedes Problem mit seinem Pfad, zum Beispiel `modules[0].entities[1].properties[0].name: 'Id' is taken by the entity itself.`

## Module und Entities

Jedes Modul einer Spezifikation, und `coworkee module add`, legt das Projekt `src/<App>.<Modul>` so an, wie [Das erste Feature](first-feature.md) die Marken baut. Pro Entity:

| Wo | Was |
|---|---|
| Contracts | `<Entity>Dto`, `AddEdit<Entity>Request`, `<Modul>Permissions.<Plural>` (ansehen, anlegen, bearbeiten, löschen) |
| Modul | Entity (`AuditedEntity`, `IMultiTenant`, `[Realtime]`, auf Wunsch `[ClientEntity]`, `[ProvideFacet]` an Facetten), Tabelle mit Maximallängen, Genauigkeiten, Fremdschlüsseln mit Löschverhalten und eindeutigen Indizes, Rechtedefinitionen, OData-Set, Anlegen/Bearbeiten-Command mit Rechteprüfung, Prüfung referenzierter Zeilen, Eindeutigkeitsprüfung und Validator (Pflicht, Längen, E-Mails, URLs, Enums), Lösch-Command, Mapping (`ToDto`-Methode oder Mapperly-Mapper; eine Referenz bringt Id und Anzeigetext ihres Ziels mit), Endpunkte `POST`, `PUT /{id}` und `POST /delete` unter `/api/v1/<plural>` |
| Contracts, einmal je Enum | `Enums/<Enum>.cs`, mit Namen serialisiert |
| Web-Client | Seite `/<modul>/<plural>` mit Datentabelle (Referenzen erweitert und mit ihrem Text angezeigt, Geldbeträge formatiert), Anlegen, Bearbeiten (Auswahlfelder für Referenzen, mehrzeilig für langen Text) und Löschen, Live-Aktualisierung, API-Client und einem Navigationseintrag in der Gruppe des Moduls |

Das Modul kommt in die `.slnx`, das Infrastrukturprojekt verweist darauf und `<App>DatabaseModule` hängt davon ab; `Program.cs` des Web-Clients registriert die API-Clients und Navigationseinträge.

```bash
coworkee module add Sales --entity Order --property Number:string:required:50:unique --property Total:money --client-entity
coworkee entity add Sales Invoice -p Number:required:30 -p Order:ref=Order:required:onDelete=cascade -p Status:enum=InvoiceStatus:default=Open:facet \
  --enum InvoiceStatus=Open,Paid --mapping Mapperly
coworkee entity add Sales Delivery -p Name:required:100 -p Carrier:ref=Logistics.Carrier
coworkee migrations add AddSales
```

`--property` liest `Name[:typ][:required][:maxLänge][:flag][:schlüssel=wert]` (Standard: `Name:string:required:200`). Flags: `required`, `unique`, `display`, `facet`, `searchable`. Schlüssel wie in einer Spezifikation: `enum`, `ref` (oder `reference`), `referenceDisplay`, `onDelete`, `inverse`, `default`, `label`, `precision`, `scale`, `searchable`. `--enum Name=Wert1,Wert2` legt ein Enum in den Contracts an, `--plural` setzt den Plural (Standard: Name + s). Eine Referenz darf auf jede Entity der App mit OData-Set zeigen, erzeugt oder aus den Beispielen (`ref=Catalog.Brand`); das Modul verweist dann auf das Projekt des Ziels. Die erzeugte Liste expandiert ihre Referenzen, und ein `$expand` in eine Menge, die der Benutzer nicht lesen darf, antwortet mit 403: Darum schließt das Leserecht der Entity das Leserecht jeder referenzierten Entity desselben Moduls ein, und für ein Ziel in einem anderen Modul gibt die CLI eine `note` mit dem Recht aus, das die Rollen zusätzlich brauchen. `entity add` braucht ein von der CLI angelegtes Modul.

### Generierte DTOs

Mit `--codegen` schreibt die CLI `<Entity>Dto` und das Mapping nicht einmalig; beide entstehen bei jedem Build aus der Entity (siehe [DTOs und Mapping](../fundamentals/dtos.md#mit-der-cli)):

```bash
coworkee module add Crm --entity Customer -p Name:required:200 --codegen
coworkee entity add Crm Contact -p Email:email:required -p Customer:ref=Customer:required:inverse=Contacts --codegen --mapping Manual
```

- Die Entity bekommt `[AutoGenerateDto(Namespace = "<App>.Contracts.<Modul>")]`; Handler, Endpunkte, Seite und API-Client nutzen das generierte `<Entity>Dto` und `ToDto()` wie die geschriebenen.
- Das Modul verweist auf `Coworkee.CodeGen` (und `Riok.Mapperly`) und bekommt eine `codegen.json`: DTOs nach `src/<App>.Contracts/<Modul>/Generated/`, Mappings nach `src/<App>.<Modul>/Generated/`, Id-, Mandanten-, Audit- und Soft-Delete-Spalten bleiben draußen. Eine vorhandene `codegen.json` bleibt, wie sie ist.
- Das Mapping ist ein Mapperly-Mapper; `--mapping Manual` nimmt die generierten Extension-Methoden.
- Der Generator schreibt seine Dateien, während das Modul kompiliert. Deshalb baut die CLI das Modul am Ende einmal (dieser Build bricht am noch fehlenden DTO ab, so gewollt). Die Dateien beider `Generated`-Ordner gehören mit der Entity ins Repository.
- Ein generiertes DTO enthält das generierte DTO einer referenzierten Entity. Referenzen müssen deshalb auf Entities desselben Moduls zeigen, deren DTO ebenfalls generiert wird; andere lehnt die CLI ab. Inverse Collections bleiben aus dem DTO draußen (`[IgnoreOnGeneration]`).

### Erzeugte Entities ändern

Eigenschaften, Entities und Module, die die CLI erzeugt hat, lassen sich später ändern und entfernen; die Befehle finden jede Stelle an ihrer erzeugten Form (Roslyn) und ändern sie dort:

```bash
coworkee entity property add Sales Order Note:text --dry-run
coworkee entity property change Sales Order Total:money:required
coworkee entity property remove Sales Order Note
coworkee entity remove Sales Invoice
coworkee module remove Legacy --dry-run
```

- `property add` und `change` nehmen dieselbe Syntax wie `--property`; `change` behält Name und Platz der Eigenschaft. Sie ändern Entity, Tabellen-Mapping, DTO, Request, Handler, Validator, Mapping, Seite, Suchfelder und die globale Suche.
- `entity remove` löscht die Dateien der Entity und ihre Zeilen in der Modulklasse, in `Program.cs` des Web-Clients, in den Demo-Rollen (`DemoUsers.cs`) und in `.coworkee/app.json`; solange eine andere Entity auf sie verweist, lehnt es ab. `module remove` tut dasselbe für ein mit `module add` angelegtes Modul: Projekt, Contracts, Seiten, die Zeile der `.slnx`, die Projektreferenz und `[DependsOn]` des Datenbankmoduls; solange ein anderes Projekt darauf verweist, lehnt es ab.
- Geändert wird nur Code in der Form, die die CLI erzeugt. Eine Stelle, die von Hand geändert wurde, fehlt oder mehrfach vorkommt, steht als `not changed <datei>: <stelle>: <grund>` in der Ausgabe und bleibt, wie sie ist; die Eigenschaft der Entity-Klasse selbst muss gefunden werden, sonst ändert sich gar nichts. Code außerhalb der erzeugten Dateien, der eine entfernte Entity oder ein entferntes Modul noch nutzt, wird aufgelistet (`reference: still uses ...`), nie geändert. Usings und Projektreferenzen bleiben.
- `--dry-run` listet, was sich ändern würde. Alle Dateien werden zusammen geschrieben oder gar nicht. Danach eine Migration anlegen (die CLI nennt ihren Namen).

## Seed-Contributors

`coworkee seed add <Name>` schreibt einen [Seed-Contributor](../fundamentals/persistence.md#seed-contributors): Daten, die jede Datenbank braucht, bei jedem Lauf vom Migrationsprojekt geprüft und geschrieben. Es erzeugt nur die Klasse; ausgeführt wird sie von den Migrationen (`coworkee run`, `coworkee db seed`, ein Deployment).

```bash
coworkee seed add DemoProfiles --development        # src/<App>.Migrations/Seeds/DemoProfilesSeed.cs
coworkee seed add StandardTags --module Sales       # src/<App>.Sales/Seeds/StandardTagsSeed.cs
```

| Option | |
|---|---|
| `--module <Modul>` | ins Modul statt ins Migrationsprojekt; dann führt ihn auch die API für einen im Browser eingerichteten oder später angelegten Mandanten aus |
| `--host` | einmal je Lauf statt einmal je Mandant |
| `--development`, `--deployment` | nur in lokalen Läufen (mit den Demo-Benutzern) oder nur in Deployments; keins oder beide: immer |

## Entities importieren

Du hast schon eine Datenbank, eine API oder eine Tabelle? `coworkee entity import` macht daraus ein Modul:

```bash
coworkee entity import --from db "Host=localhost;Database=shop;Username=app;Password=..." --module Legacy --tables orders,customers
coworkee entity import --from db legacy.db --dry-run
coworkee entity import --from openapi https://localhost:7301/openapi/v1.json --module Store
coworkee entity import --from csv suppliers.csv --spec-out shop.json
coworkee migrations add ImportLegacy
```

| Quelle | Was wozu wird |
|---|---|
| `db` (Postgres, SQL Server, SQLite) | Tabellen werden Entities, Spalten Eigenschaften mit Typ, Pflicht (not null), maximaler Länge, Stellen und Nachkommastellen, eindeutige Indizes über eine Spalte `unique`, Fremdschlüssel über eine Spalte Referenzen (mit `cascade` oder `setNull`), Enum-Typen von Postgres Enums. Den Provider errät der Befehl aus der Verbindungszeichenfolge (eine vorhandene Datei ist SQLite); `--provider` legt ihn fest. |
| `openapi` (OpenAPI 3 oder Swagger 2, JSON) | Objekt-Schemas aus `components.schemas` werden Entities (ein Suffix `Dto` fällt weg, `allOf` wird zusammengeführt), String-Enums Enums, `$ref` Referenzen, `format` wählt Datum, Uhrzeit, UUID, E-Mail und URL; `customerId` neben einem importierten `Customer` wird ebenfalls eine Referenz. YAML-Dokumente wandelst du vorher in JSON um. |
| `csv` | die Kopfzeile benennt die Eigenschaften, die ersten 500 Zeilen verraten ihre Typen (bool, int, long, decimal, guid, Datum, Uhrzeit, Zeitpunkt, E-Mail, URL, String mit maximaler Länge) und ob sie Pflicht sind. |

Namen werden zu C#-Bezeichnern (aus `order_items` wird `OrderItems`), Tabellennamen zur Einzahl (aus `Orders` wird `Order`), Namen, die der erzeugte Code selbst nutzt, bekommen ein Suffix (aus `Task` wird `TaskItem`). Id-, Mandanten- und Audit-Spalten hat jede Entity von selbst, sie fallen weg; ein fachlicher Primärschlüssel bleibt als eindeutige Eigenschaft. Der Befehl zeigt jede Entity und was er ausgelassen hat: Verknüpfungstabellen einer Many-to-many-Beziehung (nicht unterstützt; eine eigene Entity mit zwei Referenzen erledigt das), JSON-, XML-, Binär- und Geo-Spalten, Fremdschlüssel über mehrere Spalten oder auf nicht importierte Tabellen, Listen in einer API.

Ohne `--spec-out` landet das Modul direkt in der App: ein neues Modul in einem Schritt, ein vorhandenes bekommt die Entities nacheinander, referenzierte zuerst. `--spec-out` schreibt das Modul stattdessen in eine Spezifikation (eine vorhandene behält alles andere), `--dry-run` gibt nur die Spezifikation und ihre Probleme aus. Geprüft wird alles wie eine Spezifikation, bevor etwas geschrieben wird. `--codegen` generiert die DTOs der importierten Entities wie [oben](#generierte-dtos).

## Eine bestehende App ändern

Optionen gibt es nicht nur bei `coworkee new`. `coworkee add` schaltet sie in einer App ein, an der du schon arbeitest, `coworkee remove` schaltet sie aus:

```bash
coworkee add reports --dry-run       # den Plan zeigen, nichts ändern
coworkee add reports
coworkee add eventBus rabbitMq       # oder eventBus=rabbitMq
coworkee add ai openAI               # schaltet ai ein und setzt aiProvider
coworkee add languages fr,it         # ergänzt die Sprachen der App
coworkee remove chat
coworkee add --spec shop.json        # Optionen, Module und Entities einer Spezifikation
```

Die CLI muss wissen, womit die App angelegt wurde. `coworkee new` hält das in `.coworkee/app.json` fest (jede Option, die vom Standard abweicht, deine Module und Entities, keine Passwörter); `coworkee add` schreibt die Datei fort. Bei Apps, die älter als diese Datei sind, liest die CLI die Optionen aus dem, was das Template geschrieben hat: Paketreferenzen, App-Host, Infrastrukturmodul und Seed. `coworkee spec current` zeigt, was sie sieht.

Dann legt sie das Template in der Coworkee-Version der App zweimal in einem temporären Ordner an, einmal mit den bisherigen und einmal mit den neuen Optionen, und führt den Unterschied in deine Dateien zusammen:

| Fall | Was passiert |
|---|---|
| Eine neue Datei des Templates | Sie kommt dazu |
| Eine Datei, die du nie angefasst hast | Sie wird zur neuen Fassung des Templates |
| Eine Datei, die du geändert hast, und die Änderung des Templates passt dazu | Beides wird zusammengeführt (`git merge-file`) |
| Eine Datei, bei der sich beide Änderungen in die Quere kommen | Deine Datei bleibt; `<datei>.rej` enthält die Zusammenführung mit Konfliktmarkern, die CLI listet sie auf |
| Eine Datei, die das Template nicht mehr hat | Gelöscht, wenn du sie nie angefasst hast, sonst aufgelistet |

Übernimm jede `.rej` von Hand in ihre Datei und lösche sie dann. Zwei Dateien geraten dabei nie in Konflikt: `Directory.Packages.props` bekommt die `PackageVersion` der Vorlage für jedes Paket, das ein Projekt referenziert, die Props aber nicht auflisten (die eigenen Props einer App lassen sich selten sauber zusammenführen; die Wiederherstellung schlüge mit NU1010 fehl), jeweils als `package` gemeldet; und das Administrator-Passwort, das die Vorlage jedes Mal neu erzeugt, gilt als das der App (aus `DemoUsers.cs` oder, wo die App dort ein eigenes Passwort gesetzt hat, aus `LOGIN.md`), sodass sich `LOGIN.md` und `DemoUsers.cs` nur dort ändern, wo eine Option sie ändert. Migrationen bleiben unberührt: Nach dem Zusammenführen stellt die CLI die Pakete wieder her und legt die Migration `Add<Option>` an (zum Beispiel `AddReports`), wenn sich das Datenbankmodell geändert hat, mit dem Provider der App. `--no-migration` lässt das aus, `--template-source` nimmt ein lokales `Coworkee.Templates`-Paket (eine App mit dem Feed `coworkee-local` in ihrer `nuget.config` findet es dort von selbst).

`coworkee remove` macht nur weiter, wenn sich jede betroffene Datei sauber zusammenführen lässt; sonst ändert es nichts und listet die Dateien auf. Wer ein Modul mit eigenen Tabellen entfernt, bekommt eine Migration, die sie samt Daten löscht.

Mit `--spec` werden Module und Entities der Spezifikation, die die App noch nicht hat, wie mit `coworkee module add` und `coworkee entity add` erzeugt; das nutzt Coworkee Studio für *Bestehende App öffnen*.

## Die lokale Datenbank

| Befehl | Was er tut |
|---|---|
| `coworkee db reset [--yes]` | Löscht die Datenbank: das Daten-Volume des App-Hosts (`<app>.apphost-<hash>-postgres-data` bzw. `-sqlserver-data`) oder die SQLite-Datei `.data/<name>.db`. Stoppe vorher den App-Host; der nächste Start migriert und befüllt sie neu |
| `coworkee db seed` | Führt das Migrationsprojekt gegen die laufende Datenbank aus: Migrationen, Demo-Benutzer und Rollen sowie die Seed-Contributors |
| `coworkee db backup [datei]` | `pg_dump` im laufenden Postgres-Container, `BACKUP DATABASE` mit `sqlcmd` im SQL-Server-Container oder eine Kopie der SQLite-Datei; standardmäßig nach `.data/backups/` |
| `coworkee db restore <datei> [--yes]` | Der umgekehrte Weg: `pg_restore --clean`, `RESTORE DATABASE ... WITH REPLACE` oder die Kopie zurück |

`reset` und `restore` fragen nach, bevor sie etwas löschen; `--yes` überspringt die Frage (Skripte). Apps, die aus mehreren Ordnern gestartet wurden, haben mehrere Volumes; wähle eines mit `--volume <name>`. Bei Postgres und SQL Server muss die App für `seed`, `backup` und `restore` laufen (`coworkee run`); bei SQLite und SQL Server stoppst du sie vor einem Restore.

## Coworkee Studio

```bash
coworkee ui
coworkee ui --spec shop.json
```

`coworkee ui` startet Coworkee Studio, einen Desktop-Assistenten für Name, Titel, Logo, Farben, Module, Anmeldedesign, Theme und Entities; er legt die App mit dieser CLI an. Das Studio ist das globale Tool `Coworkee.Studio` (Befehl `coworkee-ui`): `coworkee ui` installiert es in der Version der CLI, wenn es fehlt, und aktualisiert es, wenn es älter ist. Weitere Argumente gehen an das Studio, siehe [Coworkee Studio](studio.md). Für lokale Builds: `--prerelease`, `--add-source <ordner>` und `--studio-version <version>`; eine ausdrücklich genannte Version, die älter als die installierte ist, wird ebenfalls installiert. `--prerelease` nimmt die neueste Vorabversion statt der Version der CLI und entfällt neben `--studio-version`.

## KI-Assistent

```bash
coworkee assistant
coworkee assistant --tool claude|codex|gemini
```

`coworkee assistant` startet ein auf diesem Rechner installiertes KI-Programmierwerkzeug (Claude Code, OpenAI Codex CLI oder Gemini CLI) mit seiner eigenen Terminal-Oberfläche im Ordner der App, mit `coworkee mcp` nur für diese Sitzung und einem kurzen Hinweis zu Coworkee. Es läuft über dein eigenes Konto und Kontingent bei diesem Werkzeug. Sind mehrere installiert, fragt der Befehl, welches, oder nimmt `--tool`; ist keines installiert, nennt er die Bezugsquellen und endet mit 1. Siehe [KI-Assistent](assistant.md).

`coworkee` ohne Argumente zeigt im Terminal das Coworkee-Logo und ein Menü (KI-Assistent, neue App, App starten, Coworkee Studio, Hilfe). Umgeleitet, in CI oder ohne Terminal gibt es die Hilfe wie immer aus; `coworkee --version` und `coworkee --help` zeigen das Logo nur im Terminal, nie bei umgeleiteter Ausgabe. `NO_COLOR` schaltet die Farben ab.

![coworkee ohne Argumente im Terminal: das Logo, das Menü und die Eingabeaufforderung](../assets/screenshots/cli-menu-wide.webp){ width=620 }

In einem Terminal unter 60 Spalten ist das Logo das kleine:

![Dasselbe in einem Terminal mit 50 Spalten](../assets/screenshots/cli-menu-narrow.webp){ width=360 }

Ohne installiertes Werkzeug:

![coworkee assistant ohne installiertes Werkzeug: wo man eines bekommt](../assets/screenshots/cli-assistant-none.webp){ width=620 }

## IDE-Erweiterungen

`coworkee ide --solution <ordner>` liefert die Seiten der [Erweiterungen für Visual Studio und Rider](ide-extensions.md) für eine Solution auf `127.0.0.1` und spricht über stdin und stdout mit der IDE. Die Erweiterungen starten es selbst; Optionen und Protokoll stehen auf [ihrer Seite](ide-extensions.md#coworkee-ide). `coworkee --version` gibt nur die Version aus (`0.1.57`), die die Erweiterungen mit der nötigen Version vergleichen.

## Weitere Befehle

| Befehl | Was er tut |
|---|---|
| `coworkee run` | Startet das `*.AppHost`-Projekt der Solution |
| `coworkee migrations add <name>` | `dotnet ef migrations add <name>` mit dem `*.Infrastructure`-Projekt als Projekt und Startprojekt; stellt die Solution vorher wieder her, wenn dieses Projekt noch nie wiederhergestellt wurde (frischer Clone oder Worktree) |
| `coworkee module add <name>` | Ein Feature-Modul mit seiner ersten Entity, siehe oben |
| `coworkee entity add <modul> <name>` | Eine weitere Entity in einem Modul, siehe oben |
| `coworkee entity property add\|change\|remove <modul> <entity> <eigenschaft> [--dry-run]` | Eine Eigenschaft einer erzeugten Entity in allen Dateien, siehe [Erzeugte Entities ändern](#erzeugte-entities-andern) |
| `coworkee entity remove <modul> <name> [--dry-run]`, `coworkee module remove <name> [--dry-run]` | Eine erzeugte Entity oder ein erzeugtes Modul samt Verdrahtung, siehe oben |
| `coworkee entity import --from db\|openapi\|csv <quelle>` | Entities aus einer Datenbank, einem OpenAPI-Dokument oder einer CSV-Datei, siehe oben |
| `coworkee texts export --lang <code> [--keys <glob>] [--out <datei>]` | Kopiert die Bibliothekstexte einer Sprache zum Ändern nach `src/<App>.Contracts/Localization/<code>.json` und führt sie mit dem Vorhandenen zusammen, siehe [Lokalisierung](../modules/localization.md#bibliothekstexte-andern) |
| `coworkee options [--json]` | Die Optionen von `coworkee new` |
| `coworkee spec schema`, `example`, `validate <datei>`, `show <datei>` | App-Spezifikationen |
| `coworkee specs list`, `show <id>` | Die [Startvorlagen](gallery.md) |
| `coworkee add <option> [wert]`, `coworkee remove <option>` | Optionen einer bestehenden App, siehe oben |
| `coworkee db reset`, `seed`, `backup`, `restore` | Die lokale Datenbank, siehe oben |
| `coworkee spec current` | Die Optionen der App in diesem Ordner |
| `coworkee update [--version <version>] [--prerelease] [--dry-run]` | Setzt `<CoworkeeVersion>` in `Directory.Packages.props`, standardmäßig auf die neueste Version auf nuget.org, und wendet die Upgrade-Regeln an, siehe unten |
| `coworkee self-update [--version <version>] [--prerelease]` | Aktualisiert diese CLI und, falls installiert, Coworkee Studio auf dieselbe Version, siehe unten |
| `coworkee deploy [compose\|azure\|k8s] [-o <ordner>] [--no-build] [--without <tool>] [--with mailpit] [--admin-email <email>]` | Veröffentlicht den App-Host mit seinen Tools für Docker Compose (mit ausgefüllter `.env`, den Images und einer Liste der Adressen und der Anmeldung), Azure Container Apps oder Kubernetes, siehe [Deployment](../hosting/deployment.md) |
| `coworkee deploy azure --resource-group <gruppe> --location <region> --apply [--subscription <id>] [--name <name>] [--own-azure-sign-in] [--yes]` | Deployt nach Azure Container Apps in genau diese Ressourcengruppe (Azure CLI angemeldet; `--own-azure-sign-in`: die eigene Anmeldung der App in `~/.coworkee/azure`, im Eintrag gemerkt), startet die Migrationen und hält die erzeugten Parameter in `.coworkee/deployments`, siehe [Deployment](../hosting/deployment.md#von-deinem-rechner-deployen) |
| `coworkee deploy azure --github [--resource-group-prefix <präfix>] [--location <region>] [--branches <branch>...] [--teardown-on-delete true\|false] [--force]` | Schreibt `.github/workflows/deploy-azure.yml` aus den `deploy*`-Optionen der App und den angegebenen Schaltern und hält sie in `.coworkee/app.json`; ein von Hand geänderter Workflow wird nur mit `--force` überschrieben, siehe [Deployment](../hosting/deployment.md#jeden-branch-mit-github-actions-deployen) |
| `coworkee doctor` | Prüft die Werkzeuge, siehe oben |
| `coworkee ui` | Coworkee Studio |
| `coworkee assistant [--tool <werkzeug>]` | Ein installiertes KI-Programmierwerkzeug mit dem Coworkee-MCP-Server, siehe [KI-Assistent](assistant.md) |
| `coworkee mcp [--read-only]` | [MCP-Server](mcp.md) über stdio; `--read-only` bietet nur die Tools an, die nichts ändern |
| `coworkee ide --solution <ordner>` | Die Seiten der [IDE-Erweiterungen](ide-extensions.md), gestartet von Visual Studio und Rider |

`coworkee update` setzt nicht nur die Version. Die CLI bringt die Upgrade-Regeln jeder Coworkee-Version mit (`upgrade-rules.json`, aus dem [Changelog](../reference/changelog.md)): Für jede Version zwischen der der App und der neuen zeigt sie die Breaking Changes, erledigt, was sich automatisch erledigen lässt (Umbenennungen wie `PostgresFixture` zu `DatabaseFixture`, Paket- und SDK-Versionen, die älter sind, als die Version braucht, die Zeile für den Ladebildschirm in `App.razor`, einzelne Zeilen, die nach der Zeile eingefügt werden, zu der sie gehören, mit deren Einrückung, etwa `builder.ConfigureContainer(new DefaultServiceProviderFactory());` im Migrations-Host), und listet die Handarbeit mit jeder betroffenen Stelle als `datei:zeile` auf. Außerdem hebt sie die eigenen Nextended-Pins der App in `Directory.Packages.props` (`Nextended.CodeGen`, `Nextended.Aspire.Hosting.*`, ...) an, die älter sind als die Nextended-Version, von der die neuen Coworkee-Pakete abhängen; ein niedrigerer Pin ließe den Restore mit NU1605 scheitern. Neuere Pins bleiben. `--dry-run` zeigt all das und ändert nichts. Danach führst du `dotnet restore` aus; die CLI sagt dir, wenn sich das Modell der Bibliothek geändert hat und eine Migration fällig ist (`coworkee migrations add CoworkeeUpdate`).

`coworkee self-update` aktualisiert die Werkzeuge selbst: `dotnet tool update -g Coworkee.Cli` und, wenn das Studio installiert ist, `dotnet tool update -g Coworkee.Studio`, beide auf die neueste Version auf nuget.org oder auf `--version`. Eine Vorabversion der CLI berücksichtigt auch Vorabversionen; bei einem Release tut das `--prerelease`. Unter Windows kann sich die laufende `coworkee.exe` nicht selbst ersetzen, deshalb läuft das Update in einem eigenen Fenster, sobald der Befehl beendet ist.

## Ausgabe für Werkzeuge

`coworkee new` schreibt vor jedem Schritt eine Zeile `==> <schritt>` (Template installieren, Solution anlegen, Modul erzeugen, Restore, Migration anlegen, Git), vor jedem Befehl, den es ausführt, `> <befehl>`, und endet mit einem Code ungleich 0, wenn ein Schritt scheitert. Probleme mit der Eingabe stehen einzeln pro Zeile auf stderr.

## Ohne das Tool

Das Template funktioniert auch mit reinem `dotnet new`; die Schalter heißen wie die Ids der Tabelle (`--eventBus`, `--primaryColor`, ...):

```bash
dotnet new install Coworkee.Templates
dotnet new coworkee -n Shop --samples false --keycloak true --title "My Shop" --theme Sunset
dotnet run --project Shop/src/Shop.AppHost
```

`dotnet new coworkee --help` listet sie auf. Kopiere ein Logo selbst nach `src/<Name>.Web.Client/wwwroot`, bevor du `--logo <dateiname>` angeben.
