# Kommandozeile

Das Tool `coworkee` legt eine Coworkee-Anwendung aus dem Paket `Coworkee.Templates` an, mit den Modulen, dem Branding und den Entities deiner Wahl, und übernimmt die alltäglichen Befehle: starten, Migrationen, neue Module und Entities, Paket-Updates. Außerdem startet es einen [MCP-Server](mcp.md) für KI-Agenten und öffnet Coworkee Studio, einen Desktop-Assistenten.

## Installation

```bash
dotnet tool install -g Coworkee.Cli
coworkee doctor
```

`coworkee doctor` prüft das .NET SDK (mindestens die Version aus `global.json`), ob Docker läuft und ob `dotnet-ef` installiert ist. In einer App vergleicht der Befehl auch Versionen: `dotnet-ef` mit dem EF Core der App, die Aspire-CLI mit dem Aspire-SDK des AppHosts (eine ältere CLI, etwa 13.6 mit einem 17.0-AppHost, kann in `aspire run` hängen) und die coworkee-CLI mit der `CoworkeeVersion` der App. Er warnt dich, wenn ein Port der Startprofile schon belegt ist. Zu jedem Befund nennt er den Befehl, der ihn behebt; der Exit-Code ist 1, wenn etwas fehlschlägt.

Die Aspire-CLI ist optional, denn `coworkee run` nutzt `dotnet run`. Seit Aspire 17 übergibt ein einfaches `dotnet run` des AppHosts (und F5 in der IDE) an `aspire run`. `coworkee run`, `coworkee deploy` und das Studio schalten das ab (`ASPIRE_SUPPRESS_CLI_RUN_HOOK=1`) und starten den AppHost selbst, mit seinem eigenen Log.

## Eine neue Anwendung

```bash
coworkee new Shop
cd Shop
coworkee run
```

`coworkee new` installiert `Coworkee.Templates` in der Version des Tools, legt die Solution an, erzeugt die Module einer Spezifikation, führt den Restore der Pakete aus und legt die Migration an, die die gewählten Module brauchen. Die erzeugte App verweist auf die Coworkee-Pakete genau dieser Version. Der Name muss einfach sein: ein Buchstabe, dann Buchstaben oder Ziffern (`Shop`, `Crm2`). Er wird zum Präfix aller Projekte und Namespaces.

Der Migrations-Worker legt einen Administrator `admin@<name>.local` und die Benutzer von `--user` oder der Spezifikation an. Am Ende zeigt `coworkee new` einen Kasten **Sign in** mit allen Benutzern, ihren Passwörtern und Rollen; dieselbe Tabelle steht in der `LOGIN.md` der Solution. Mit Keycloak hat der Realm dieselben Benutzer mit denselben Passwörtern.

```bash
coworkee new Shop --keycloak --user "ada@shop.test:Product Manager" --user boss@shop.test:admin
```

`--user` nimmt `email[:rolle,rolle][:admin]` und kann mehrfach angegeben werden; das Passwort wird erzeugt. Die Benutzer stehen in `src/<Name>.Migrations/DemoUsers.cs`. Der Seed liest diese Datei und für Keycloak auch der AppHost. Der Seed läuft nur in der Umgebung Development; ein Deployment bekommt einen Administrator aus seinen Parametern oder wird im Browser eingerichtet (siehe [Deployment](../hosting/deployment.md#der-erste-administrator)).

## Optionen

Jede Option ist ein Schalter von `coworkee new`. In einer [Spezifikation](#app-spezifikationen) ist sie unter ihrer Id ein Schlüssel in `options`. `coworkee options` zeigt alle und nennt zu jeder die Gründe, die für sie sprechen, `coworkee options --json` gibt sie als Daten aus.

```bash
coworkee new Shop --no-samples --chat false --files --event-bus rabbitMq \
  --theme Forest --primary-color "#0a7d5a" --logo ./brand/logo.svg \
  --sign-in-layout Split --sign-in-media ./brand/welcome.mp4 --git
```

| Schalter | Id | Werte | Standard | |
|---|---|---|---|---|
| `-o`, `--output` | | Ordner | `./<name>` | Zielordner |
| `--spec` | | Datei | | Legt die App aus einer Spezifikation an, siehe unten; Schalter haben Vorrang vor der Spezifikation |
| `--everything` | | | | Alle Optionen an, wie die Vorlage *Everything* von Studio: jeder Schalter von `coworkee options` (nicht `--git` und `--deploy-teardown`), jede API-Referenz-Oberfläche und jeder Anmeldeanbieter, RabbitMQ, Azure Blob Storage und Ollama. Mit `--spec` überschreibt es die Optionen der Spezifikation, auch ihre Werte für `eventBus`, `storage`, `aiProvider`, `apiDocs` und `signInProviders`; zusätzlich angegebene Schalter haben weiterhin Vorrang |
| `--template-source` | | Datei oder Ordner | nuget.org | Template aus einer `.nupkg` oder einem Ordner installieren, offline oder für einen lokalen Build (`dotnet pack templates/Coworkee.Templates`); der Quellordner selbst ist kein Template, siehe [Testing the template from source](https://github.com/fgilde/CoworkeeLib/blob/main/templates/Coworkee.Templates/README.md#testing-the-template-from-source) |
| `--title` | `title` | Text | der Name | Anzeigetitel im Browser, in der App-Leiste, auf den Anmeldeseiten und im Aspire-Dashboard |
| `--samples`, `--no-samples` | `samples` | bool | `true` | Module Catalog (Produkte, Marken, Dashboard) und Documents mit Seiten, Tests und Demodaten |
| `--tests`, `--no-tests` | `tests` | bool | `true` | API-, Migrations-, AppHost- und Seitentests |
| `--git` | `git` | bool | `false` | `git init` im neuen Ordner |
| `--airworks` | `airworks` | bool | `false` | [AirWorks-Client](../web/airworks.md): ein Web-Desktop neben der Blazor-App mit derselben Anmeldung und API, Apps für fast alles, was die Blazor-App bietet (Einstellungen, Dateien, Daten, Chat, Berichte mit Designer, Assistent, Verwaltung); braucht Node.js |
| `--airworks-packages` | `airworksPackages` | `bundled`, `npm` | `bundled` | Woher der AirWorks-Client `@coworkee/client` und `@coworkee/airworks` nimmt: aus den Tarballs im Template oder von npm in der Version des Templates |
| `--airworks-launcher` | `airworksLauncher` | `menu`, `overlay` | `menu` | Wie die Start-Schaltfläche des AirWorks-Desktops die Apps zeigt: ein Startmenü von der Seite oder ein bildschirmfüllendes Raster der Apps über dem unscharfen Desktop (`Coworkee:AirWorks:Launcher` des AirWorks-Hosts) |
| `--pwa` | `pwa` | bool | `true` | [Installierbare App](../ui/phones-and-pwa.md) mit Service Worker und Offline-Seite; mit `--notifications` auch Web-Push pro Gerät (`options.UsePush()` im AppHost) |
| `--api-docs` | `apiDocs` | `swagger`, `scalar`, `redoc`, durch Kommas getrennt (in einer Spezifikation ein Array) | `swagger` | [Referenz-Oberflächen](../web/http-api.md#api-dokumentation) der API-Doku (`Coworkee:OpenApi:Uis` der API) |
| `--api-docs-default` | `apiDocsDefault` | eine der Referenz-Oberflächen | die erste aus `apiDocs` | Die Referenz, die der Navigationseintrag *API* und `/api-docs` öffnen (`Coworkee:OpenApi:DefaultUi`); muss in `apiDocs` stehen |
| `--repository` | `repository` | Text | | GitHub-Repository als `owner/repo`: Die README bekommt ein [QuickRun](https://quickrun.org)-Badge. Jede App hat eine `quickrun.yml`, die den AppHost startet |
| `--auditing` | `auditing` | bool | `true` | Seiten für Audit-Log, Verlauf und Wiederherstellen; das Protokoll selbst wird immer geschrieben |
| `--notifications` | `notifications` | bool | `true` | Benachrichtigungen in der App mit Sammel-Mails |
| `--chat` | `chat` | bool | `true` | Direkt- und Gruppenchat |
| `--reports` | `reports` | bool | `true` | [Berichte und Dashboards](../modules/reporting.md) auf Basis der OData-Sets |
| `--ai` | `ai` | bool | `true` | KI-Assistent, der den Modellanbieter der App nutzt, mit Protokoll der Tool-Aufrufe |
| `--mcp` | `mcp` | bool | `true` | [MCP-Server](../modules/mcp.md) (`/mcp`) für ChatGPT, Claude und andere MCP-Clients, die App selbst braucht keinen KI-Anbieter |
| `--dynamic-registration` | `dynamicRegistration` | bool | `true` | MCP-Clients registrieren sich selbst am Auth-Server (OAuth Dynamic Client Registration, [MCP-Server](../modules/mcp.md#clients-die-sich-selbst-registrieren)); braucht `--mcp` |
| `--backup` | `backup` | bool | `true` | Datenbank-Backups aus den Admin-Seiten |
| `--retention` | `retention` | bool | `true` | [Aufbewahrung](../modules/retention.md): Aufbewahrungstage pro Datenart, ein nächtlicher Job und die Admin-Seite *Aufbewahrung* |
| `--files` | `files` | bool | `false` | Ordner und Dateien mit Vorschau und Berechtigungen pro Ordner |
| `--features` | `features` | bool | `false` | Features, Editionen und die Mandantenverwaltung |
| `--social` | `social` | bool | `false` | Kommentare, Tags, Bewertungen und Reaktionen |
| `--workflows` | `workflows` | bool | `false` | Zustände, Übergänge und Genehmigungen für Entities; mit den Beispielen durchlaufen Produkte eine Genehmigung |
| `--elsa` | `elsa` | bool | `false` | Elsa Workflows 3 in der API (braucht `--workflows`) |
| `--elsa-studio` | `elsaStudio` | bool | `false` | [Workflow-Designer](../modules/workflows-elsa.md#elsa-studio): Elsa Studio als Projekt `MyApp.ElsaStudio` im AppHost, angemeldet am Auth-Server (braucht `--elsa`) |
| `--webhooks` | `webhooks` | bool | `false` | Ausgehende Webhooks mit signierter Zustellung, Wiederholungen und Zustellprotokoll; jede Entity sendet Ereignisse, mit Filtern pro Endpunkt und einer Einstellungsseite |
| `--alerts` | `alerts` | bool | `false` | Regelalarme auf jeder Entity: Wer Bescheid wissen muss, wird über überfällige, veraltete oder geänderte Zeilen benachrichtigt, mit offenen Alarmen, Bestätigung und Verlauf; braucht die Benachrichtigungen |
| `--extraction` | `extraction` | bool | `false` | [Dokumentextraktion](../modules/extraction.md): Felder aus PDFs, Scans und Bildern mit dem KI-Modell, mit Beleg je Wert, Korrekturen und PDF-Import; braucht `--ai` |
| `--cms` | `cms` | bool | `false` | [CMS-Seiten](../modules/cms.md) in Markdown oder HTML mit Versionen und Zugriffsregeln, in Navigation, Kopfzeile und Fußzeile |
| `--dynamic-entities` | `dynamicEntities` | bool | `false` | [Dynamische Entitäten](../modules/dynamic-entities.md): Schemas, die Administratoren zur Laufzeit anlegen, ihre Datensätze als Entity-Sets mit Listen, Dialogen und Datensatzseiten; braucht `--files`; mit Beispielen die Demo-Schemas DemoCustomer und DemoMove |
| `--external-apis` | `externalApis` | bool | `false` | [Externe APIs](../modules/external-apis.md): Verbindungen, Operationen aus OpenAPI und Bindungen, die Datensätze an andere Systeme senden, als Server-Jobs mit Wiederholungen, Statusabfrage und Protokoll |
| `--pdf` | `pdf` | bool | `false` | [Dokumentvorlagen](../modules/pdf.md) in HTML und Scriban, gerendert von Gotenberg; Tabellenexport, geplante Exporte und Export-Mail können dann auch PDF |
| `--developer-portal` | `developerPortal` | bool | `false` | [Entwicklerportal](../web/developer-portal.md) unter `/developer` mit SDK-Downloads, die Kiota erzeugt (`Coworkee.Developer`, `Coworkee:OpenApi:Portal`) |
| `--widgets` | `widgets` | bool | `false` | [Web-Komponenten](../web/web-components.md) für andere Websites: die Widgets-App `MyApp.Widgets` und die Widgets der App `MyApp.Widgets.Components`, ausgeliefert von der API unter `/widgets` mit dem Loader `cw.js` (`Coworkee.Widgets.Server`) |
| `--extended-attributes` | `extendedAttributes` | bool | `false` | Schlüssel/Wert-Attribute für beliebige Entities (im Documents-Beispiel sind sie immer dabei) |
| `--elasticsearch` | `elasticsearch` | bool | `false` | Suchindex; der AppHost ergänzt den Container der Suchmaschine |
| `--search-engine` | `searchEngine` | `elasticsearch`, `openSearch`, `meilisearch` | `elasticsearch` | Die Suchmaschine des Suchindex (mit `--elasticsearch`): ihr Paket, Modul und Container, siehe [Suche](../modules/search.md#die-suchmaschinen-im-vergleich) |
| `--event-bus` | `eventBus` | `none`, `inProcess`, `rabbitMq` | `none` | Integrationsereignisse über die Outbox; `rabbitMq` ergänzt den Transport und einen RabbitMQ-Container |
| `--client-entities` | `clientEntities` | bool | `false` | Browser-Kopien von OData-Sets mit `[ClientEntity]`; Entities der Spezifikation mit `clientEntity` schalten es ein |
| `--keycloak` | `keycloak` | bool | `false` | Keycloak-Container als externe Anmeldung |
| `--sign-in-providers` | `signInProviders` | `google`, `microsoft`, `entraid`, `apple`, `linkedin`, `auth0`, `github`, `spotify`, `discord`, durch Kommas getrennt (in einer Spezifikation ein Array) | keine | Schaltflächen für Anmeldeanbieter: je ein `options.Use<Anbieter>SignIn()` im AppHost, dessen Parameter `<scheme>-client-id` und `<scheme>-client-secret` (Apple: `-team-id`, `-key-id`, `-private-key`) aus den User Secrets oder dem Deployment kommen, und die Schaltflächen mit Symbol und Text; `apple`, `github`, `spotify` und `discord` fügen `Coworkee.Auth.OAuth` zur API und zum Auth-Server hinzu |
| `--storage` | `storage` | `fileSystem`, `azureBlob` | `fileSystem` | Blob-Speicher; `azureBlob` startet Azurite im AppHost |
| `--ai-provider` | `aiProvider` | `anthropic`, `openAI`, `azureOpenAI`, `gemini`, `openRouter`, `mistral`, `groq`, `deepSeek`, `xai`, `together`, `fireworks`, `ollama`, `lmStudio`, `openAICompatible` | `anthropic` | Modellanbieter des [Assistenten](../modules/ai.md#anbieter); `ollama` startet Ollama im AppHost, `lmStudio` nutzt LM Studio auf demselben Rechner |
| `--ai-model` | `aiModel` | Text | | Modell des Anbieters (Azure OpenAI: der Deployment-Name); bleibt es leer, gilt der Standard des Anbieters |
| `--ai-endpoint` | `aiEndpoint` | http(s)-Adresse | | Basisadresse für Azure OpenAI, `openAICompatible` oder einen Anbieter hinter einem Proxy; der Schlüssel kommt in die User Secrets des AppHosts (`Parameters:ai-apikey`), nie in die Spezifikation |
| `--redis` | `redis` | bool | `true` | Redis-Container für Backplane, Anwesenheit, Cache-Invalidierung und Sitzungen über Instanzen hinweg ([Redis](../hosting/redis.md)) |
| `--redis-commander` | `redisCommander` | bool | `false` | Redis Commander neben Redis (mit `--redis`), hinter oauth2-proxy mit der Anmeldung des Auth-Servers für Administratoren des System-Mandanten ([Redis-Tools](../hosting/redis.md#redis-commander-und-redisinsight)) |
| `--redis-insight` | `redisInsight` | bool | `false` | RedisInsight neben Redis (mit `--redis`), angemeldet wie Redis Commander ([Redis-Tools](../hosting/redis.md#redis-commander-und-redisinsight)) |
| `--antivirus` | `antivirus` | bool | `false` | ClamAV-Container, auch im Deployment: jeder Upload wird vor dem Speichern geprüft, eine infizierte Datei wird abgelehnt und der Fund genannt ([Virenscan](../modules/storage.md#virenscan)) |
| `--ocr` | `ocr` | bool | `false` | Apache-Tika-Container mit Tesseract-OCR, auch im Deployment: der Text von PDFs, Office-Dateien, Mails, Scans und Bildern für die Dokumentextraktion ([OCR und Textextraktion](../modules/extraction.md#ocr-und-textextraktion-apache-tika)); braucht `--extraction` |
| `--grafana` | `grafana` | bool | `true` | Grafana mit Prometheus, Loki, Tempo und Collector: Telemetrie jedes Dienstes, die App-Datenbank und Dashboards ([Grafana und WebDataStudio](../hosting/observability.md)) |
| `--signoz` | `signoz` | bool | `false` | SigNoz mit ClickHouse und Collector: Traces, Metriken, Logs, Dashboards und Alert-Regeln in einer Oberfläche, neben oder statt Grafana ([SigNoz](../hosting/observability.md#signoz)) |
| `--web-data-studio` | `webDataStudio` | bool | `true` | WebDataStudio, verbunden mit der App-Datenbank ([Grafana und WebDataStudio](../hosting/observability.md)) |
| `--open-web-ui` | `openWebUI` | bool | `false` | Open WebUI neben Ollama (mit `--ai-provider ollama`), ein Chat über die lokalen Modelle; Administratoren des System-Mandanten melden sich am Auth-Server an ([Open WebUI](../hosting/aspire.md#open-webui)) |
| `--kibana` | `kibana` | bool | `false` | Kibana neben Elasticsearch, OpenSearch Dashboards neben OpenSearch, nichts bei Meilisearch (mit `--elasticsearch`), Anmeldung über den Auth-Server für Administratoren des System-Mandanten ([Kibana](../hosting/aspire.md#kibana)) |
| `--n8n` | `n8n` | bool | `false` | n8n-Workflow-Automatisierung für Integrationen mit anderen Systemen; Administratoren des System-Mandanten melden sich einmal am Auth-Server der App an; mit Beispielen und Webhooks ist ein Beispiel-Workflow dabei ([n8n](../hosting/n8n.md)) |
| `--midway` | `midway` | bool | `false` | Midway, ein Debugging-Proxy: eine Admin-Einstellung (standardmäßig aus) schickt die ausgehenden Aufrufe der Dienste über ihn, sein Capture-Listener nimmt Webhook-Tests an; Administratoren des System-Mandanten melden sich am Auth-Server der App an ([Midway](../hosting/midway.md)) |
| `--uptime-kuma` | `uptimeKuma` | bool | `false` | Uptime Kuma: ein Monitor für jeden Dienst und jedes Tool und eine öffentliche Statusseite, bei jedem Start eingerichtet; Administratoren des System-Mandanten melden sich am Auth-Server der App an ([Uptime Kuma](../hosting/uptime-kuma.md)) |
| `--stirling-pdf` | `stirlingPdf` | bool | `false` | PDF-Werkzeuge (Stirling-PDF) für die Benutzer: zusammenfügen, teilen, komprimieren, umwandeln, OCR, signieren; Benutzer mit `PdfTools.Use` melden sich am Auth-Server der App an und können ein PDF aus der Dateiansicht der App in diesen Werkzeugen öffnen ([PDF-Werkzeuge](../hosting/stirling-pdf.md)) |
| `--aspire-ui` | `aspireUI` | bool | `false` | AspireUI im AppHost, zum Hosten und Ausprobieren weiterer Apps und Stacks neben der App; seine Administratoren melden sich am Auth-Server der App an ([AspireUI](../hosting/aspire.md#aspireui-in-einer-generierten-app)) |
| `--database` | `database` | `postgres`, `sqlServer`, `sqlite` | `postgres` | Datenbank-Engine, siehe [Datenbank-Provider](../fundamentals/persistence.md#datenbank-provider); `sqlServer` startet einen SQL-Server-Container, `sqlite` eine Datei ohne Container. Backups brauchen `postgres` oder `sqlServer` |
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
| `--languages` | `languages` | `en`, `de`, `fr`, `es`, `it`, `pt`, `pt-BR`, `nl`, `pl`, `ja`, `zh` und 28 weitere (`coworkee options`), durch Kommas getrennt (in einer Spezifikation ein Array) | `en`, `de` | Sprachen, die von Anfang an angeboten werden; die ohne mitgelieferte Texte werden beim ersten Start [maschinell übersetzt](../modules/localization.md#maschinelle-ubersetzung) |
| `--default-language` | `defaultLanguage` | eine der Sprachen | `en` | Sprache der Benutzer, die keine gewählt haben; muss unter `languages` sein |
| `--translation-provider` | `translationProvider` | `libreTranslate`, `myMemory`, `deepL`, `azure`, `google`, `ai`, `none` | `libreTranslate` | [Übersetzungsdienst](../modules/localization.md#maschinelle-ubersetzung); `libreTranslate` startet einen Container mit den Modellen der Sprachen, Dienste mit Schlüssel lesen `Parameters:translation-key` (und `translation-region`) aus den User Secrets des AppHosts. `none` geht nur mit den mitgelieferten Sprachen, `ai` braucht den KI-Assistenten |
| `--translation-source` | `translationSource` | `en`, `de` | `en` | Sprache, von der aus übersetzt wird |
| `--color-mode` | `colorMode` | `system`, `light`, `dark` | `system` | Standard-Farbmodus, angelegt als systemweite Einstellung `Theme.Mode` |
| `--registration` | `registration` | bool | `true` | Selbstregistrierung auf der Anmeldeseite, angelegt als Einstellung `Account.AllowRegistration` |
| `--github-actions` | `githubActions` | bool | `false` | `.github/workflows/ci.yml`: Build und Tests bei jedem Push und Pull Request |
| `--deploy-workflow` | `deployWorkflow` | `none`, `azure` | `none` | `.github/workflows/deploy-azure.yml`: Jeder Push auf `deployBranches` deployt den Branch nach Azure Container Apps, eine Ressourcengruppe je Branch, siehe [Deployment](../hosting/deployment.md#jeden-branch-mit-github-actions-deployen) |
| `--deploy-resource-group-prefix` | `deployResourceGroupPrefix` | Text | der Name der App | Die Ressourcengruppen heißen `<präfix>-<branch>` |
| `--deploy-location` | `deployLocation` | Text | `germanywestcentral` | Azure-Region der Umgebungen |
| `--deploy-branches` | `deployBranches` | Text, durch Kommas getrennt | `main` | Branches, die der Workflow deployt; `*` ist ein Platzhalter wie in GitHub |
| `--deploy-teardown` | `deployTeardown` | bool | `false` | Das Löschen eines Branches löscht seine Ressourcengruppe mit allem darin (nie den Standard-Branch) |
| `--devcontainer` | `devcontainer` | bool | `false` | `.devcontainer/devcontainer.json` mit dem .NET SDK und Docker in Docker (Codespaces, VS Code) |

Ein bool-Schalter ohne Wert bedeutet `true` (`--files`); `--chat false` schaltet ihn aus.

**Optionen, die eine andere brauchen.** Manche Optionen wirken nur zusammen mit einer anderen:

- `--airworks-packages` und `--airworks-launcher` mit `--airworks`
- `--ai-provider`, `--ai-model` und `--ai-endpoint` mit dem KI-Assistenten (`--ai`)
- `--dynamic-registration` mit `--mcp`
- `--backup` mit `--database postgres` oder `sqlServer`
- `--elsa` mit `--workflows` und `--elsa-studio` mit `--elsa`
- `--dynamic-entities` mit `--files`
- `--kibana` und `--search-engine` mit `--elasticsearch`
- `--redis-commander` und `--redis-insight` mit `--redis`
- `--open-web-ui` mit `--ai-provider ollama`
- `--sign-in-media` und `--sign-in-panel-fill` mit einem Layout, das einen zweiten Hintergrund hat (`Split`, `Slide`, `Poster`, `Stack`); das Medium auch mit `--loading-screen SignInMedia`
- `--sign-in-media-side` mit `Split`, `Slide`, `Spotlight` oder `Poster`
- das Aussehen mit den Layouts, die es bieten (`--sign-in-surface`, `--sign-in-animation`, `--sign-in-background-dim`, `--sign-in-tilt`, `--sign-in-logo-size`, siehe Tabelle)

Fehlt die andere Option, ignoriert die CLI den Schalter und legt die App ohne ihn an. Sie fragt nicht nach, denn Rückfragen gibt es nicht: Jeder Wert ist ein Schalter oder ein Schlüssel der Spezifikation. Sie warnt dich aber: `warn  airworksPackages: ignored, it only matters with airworks (coworkee options).` `coworkee spec validate` gibt dieselben Warnungen nach `ok` aus. Nur `--backup true` mit `sqlite` ist ein Fehler.

`coworkee options` nennt dir, was eine Option voraussetzt (`Needs: airworks`), bei `--json` steht es als `dependsOn`. Das Studio deaktiviert die Karte, bis die andere Option an ist, und zeigt den Grund als Tooltip.

**Links.** `coworkee options` gibt auch die Webseite dessen aus, was eine Option mitbringt (`More:`): Git, AirWorks, installierbare Web-Apps, GitHub, Elsa, Elasticsearch, Kibana, Keycloak, Redis, Redis Commander, RedisInsight, Grafana, WebDataStudio, Open WebUI, AspireUI, GitHub Actions und den Dev-Container. Bei Optionen mit mehreren Auswahlmöglichkeiten gibt es eine Zeile je Produkt (`More (postgres):`): npm, PostgreSQL, SQL Server, SQLite, RabbitMQ, Azure Blob Storage, Mapperly, Ollama, LM Studio, LibreTranslate, MyMemory, DeepL, Azure AI Translator und Google Cloud Translation. `--json` enthält sie als `infoUrl` der Option und der Auswahl. Im Studio gibt es dafür eine Schaltfläche auf der Karte.

Das Template bringt eine erste Migration für die Standardmodule mit (mit oder ohne Beispiele). Schaltest du ein Modul mit Tabellen ein oder aus (Chat, KI, Berichte, Backup, Aufbewahrung, Benachrichtigungen, Dateien, Features, Social, Workflows, Webhooks, Regelalarme, CMS-Seiten, dynamische Entitäten, Event-Bus, erweiterte Attribute ohne Beispiele) oder wählst eine andere Datenbank als `postgres`, lässt das Template diese Migration weg, und `coworkee new` legt nach dem Restore `Initial` mit `dotnet ef` an. Verwendest du reines `dotnet new`, führst du `coworkee migrations add Initial` einmal selbst aus.

## App-Spezifikationen

Eine Spezifikation beschreibt die ganze App als JSON: Name, Optionen, Branding und Feature-Module mit ihren Entities. Coworkee Studio und der [MCP-Server](mcp.md) arbeiten mit diesem Format.

```bash
coworkee spec example > shop.json    # ein vollständiges Beispiel
coworkee spec schema > spec.schema.json
coworkee spec validate shop.json
coworkee spec show shop.json         # was die Spezifikation erzeugt: Bibliotheksmodule an und aus, Optionen, eigene Module
coworkee new --spec shop.json
```

Die CLI bringt zehn Startvorlagen mit (ERP, HR-Selfservice, Reparaturwerkstatt, Recruiting, CRM, Helpdesk, Asset-Portal, kleiner Shop, Events, Anträge mit Genehmigung), jede mit ihren Abläufen als [Workflows](#workflows). `coworkee specs list` zählt sie auf, `coworkee new Sales --template-spec crm` legt eine App daraus an, und `coworkee specs show crm > crm.json` gibt eine aus, damit du sie vorher anpassen kannst. Auf der Seite [Startvorlagen](gallery.md) kannst du sie herunterladen, und ein kleiner Assistent schreibt dort eine Spezifikation im Browser.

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

- `modules` sind deine eigenen Module mit ihren Entities. Die Module der Bibliothek (Audit-Log, Chat, Dateien, ...) sind Optionen unter `options`. Eine selbst geschriebene Spezifikation nennt nur, was von den Standardwerten abweicht: Ohne `"chat": false` hat die App den Chat. Das Studio schreibt dagegen jedes Bibliotheksmodul mit `true` oder `false`. `coworkee spec show` gibt für jede Spezifikation die ganze Liste aus: `Library modules on:` / `off:`, dann jede andere Option mit ihrem Wert (`(unused)`, wenn sie ignoriert wird) und deine eigenen Module.
- `options` nimmt die Ids aus der Tabelle oben; `branding` nimmt `title`, `theme`, `primaryColor`, `secondaryColor`, `logo`, `signInLayout`, `signInMedia`, `signInMediaSide`, `loadingScreen`, `signInPanelFill`, `signInBackground`, `signInPageFill`, `signInBackgroundDim`, `signInSurface`, `signInAnimation`, `signInTilt`, `signInLogoSize`, `signInBackgroundVideo`, `signInFieldStyle`, `signInFont`, `signInCorners` und `signInLanguageSwitch`. Werte in `branding` haben Vorrang vor denselben Ids in `options`.
- Dateien und `output` sind relativ zur Spezifikation und müssen in ihrem Ordner bleiben (keine absoluten Pfade, kein `..`). Ein Logo ist ein Bild (svg, png, jpg, jpeg, webp, gif, ico), das Anmeldemedium ein Bild, ein Video (mp4, webm, ogg) oder eine http(s)-Adresse. Beide Dateien sind im Web-Client öffentlich. Eine als Schalter angegebene Datei (`--logo C:\brand\logo.svg`) darf überall liegen. Kommentare und abschließende Kommas sind erlaubt.
- Der Titel wird unverändert in Code und HTML geschrieben und darf daher kein `"`, `\`, `<`, `>`, `@` und keine Steuerzeichen enthalten.
- Typen der Eigenschaften: `string`, `int`, `long`, `decimal`, `double`, `bool`, `dateTime` (`DateTimeOffset`), `guid`, `dateOnly`, `timeOnly`, `text` (langer Text, mehrzeilig im Formular, keine Listenspalte), `email` und `url` (Strings mit Prüfung, 256 und 2000 Zeichen, sofern `maxLength` nichts anderes sagt), `money` (Decimal mit `precision` 18 und `scale` 2, sofern nicht angegeben), `enum` und `reference`. Eine Eigenschaft ohne `required` ist nullable; `maxLength` gilt für Strings, E-Mails und URLs, `precision` und `scale` für Decimal und Money.
- `enum` nennt einen Eintrag aus `enums` (Werte in ihrer Reihenfolge, der erste ist der Standard). Das Enum wird im Contracts-Projekt erzeugt. JSON und OData verwenden seine Namen, ebenso Liste, Formular und Facetten.
- `reference` verweist auf eine andere Entity, mit ihrem Namen (`Customer`) oder mit Modul (`Crm.Customer`). Die Eigenschaft ist die Navigation, `<Name>Id` der Fremdschlüssel. `referenceDisplay` ist die Texteigenschaft des Ziels, die Liste und Auswahl zeigen (Standard: seine Anzeige-Eigenschaft). `onDelete` ist `restrict` (Standard), `cascade` oder `setNull` (nur für optionale Referenzen). `inverse` gibt dem Ziel eine Sammlung (nur im selben Modul). Ein Modul darf auf andere Module verweisen, solange keines davon zurückverweist.
- `default` setzt den Anfangswert von Zahlen, Bools, Enums und Texten; `unique` legt einen eindeutigen Index je Mandant und eine Prüfung im Command an; `label` ist die Beschriftung von Spalte und Feld; `display` markiert den Text, der eine Zeile benennt; `searchable` (Standard: true für Texte) nimmt sie ins Suchfeld; `facet` bietet sie als Facette neben der Liste an (Bools, Enums, Referenzen, ganze Zahlen, Strings).
- `plural` gilt für Tabelle, OData-Set, Route und Seite (Standard: ein englischer Plural des Namens). `mapping` hat Vorrang vor der Option `mapping`.
- Namen von Entities dürfen nicht wie Namespaces der App heißen (`Application`, `Contracts`, `Infrastructure`, `Domain`, `Features`, `Persistence`, `Permissions`, `Endpoints`): In der App würde der Namespace den Typ verdecken.

### Füllungen der Anmeldeseiten

`signInPageFill` und `signInPanelFill` (und dieselben Schlüssel in `branding`) nehmen eine Farbe oder einen Verlauf. Eine Farbe ist `#rgb`, `#rrggbb`, `#rrggbbaa`, `rgb()`, `rgba()`, `hsl()` oder `hsla()` (nur mit Zahlen) oder eine Theme-Farbe: `primary`, `secondary`, `tertiary`, `background` oder `surface`. Alles andere ist ein Fehler, denn der Wert landet im Stylesheet der Anmeldeseiten. Ein Verlauf hat eine Art `kind` (`linear`, `radial`, `conic`), einen Winkel `angle` (0 bis 359, 0 zeigt nach oben), zwei bis acht Stopps `stops` mit `color` und `position` (0 bis 100) und `animated`. Auf der Kommandozeile ist die Füllung eine Farbe oder ihr JSON (`--sign-in-page-fill "#0a7d5a"`).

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

Layout, Medium und seine Seite, die Hintergrunddatei und der Ladebildschirm kommen in den AppHost (`options.SignIn`). Füllungen, Oberfläche, Animation, Abdunkeln, Neigung und Logogröße schreibt `coworkee new` nach `Coworkee:Auth:Design` in die `appsettings.json` von Auth-Server und API, in der Schreibweise von `SignInDesign`. Geschrieben werden nur Werte, die vom Standard abweichen und die das Layout bietet:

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

- `workflow` gibt einer Entity die Zustände, Übergänge und Genehmigungen von [Workflows und Genehmigungen](../modules/workflows.md) und schaltet die Option `workflows` ein. Die CLI schreibt die Deklaration (`AddCoworkeeWorkflows`) nach `Features/<Plural>/<Name>Workflow.cs`, registriert sie im Modul und fügt der Liste eine Spalte *Status* mit dem Zustand und seinen Aktionen hinzu. Offene Genehmigungen warten auf der Seite *Genehmigungen* (`/workflows/approvals`). Bedingungen (`When`), Aktionen (`Then`, `OnEnter`) und alles andere, was die Spezifikation nicht abdeckt, ergänzt du danach in dieser Datei.
- `initial` ist der Zustand einer neuen Zeile. Ein Übergang hat einen `name` (die Aktion, die man anklickt), die Zustände, aus denen er startet (`from`), und den Zustand, zu dem er führt (`to`). `permission` ist eine Berechtigung der Entity (ohne Angabe `Edit`) oder eine eigene wie `Ship`, die dann `<Modul>.<Plural>.Ship` heißt und an Rollen vergeben werden kann. `comment` fragt nach einer Begründung.
- `states` führt nur Zustände auf, die etwas tun. `color` ist die Farbe des Chips (`primary`, `secondary`, `info`, `success`, `warning`, `error`). `stamp` nennt eine optionale `dateTime`-Eigenschaft, die beim Eintritt in den Zustand gesetzt wird. `notify` nennt eine Rolle, deren Mitglieder in diesem Moment benachrichtigt werden. Bei `approval` entscheiden die Mitglieder von `roles` (Rollen der Spezifikation oder `admin`); einer von ihnen reicht. Dazu kann es eine Frist (`dueInDays`), eine Erinnerung (`remindAfterDays`) und `notByRequester` geben. Danach geht der Workflow zu `approved` oder `rejected` weiter.
- `mirrorTo` nennt eine optionale Text-Eigenschaft, in der zusätzlich der Name des Zustands steht. Berichte brauchen sie und auch Client-Entities, deren Statusspalte darüber filtert, sortiert und gruppiert. Die gespiegelte Eigenschaft und die Zeitstempel setzt der Workflow selbst, deshalb stehen sie nicht im Formular.
- Namen von Zuständen und Übergängen gehen durch den Localizer; für andere Sprachen nimmst du sie in die Texte der App auf.

### Benutzer und Rollen

```json
"roles": [ { "name": "Sales", "description": "Takes orders", "permissions": [ "Sales.Customers.View", "Sales.Orders.View", "Sales.Orders.Create", "Sales.Orders.Edit" ] } ],
"users": [
  { "email": "ada@shop.test", "displayName": "Ada Lovelace", "roles": [ "Sales" ] },
  { "email": "grace@shop.test", "roles": [ "User" ], "admin": true, "password": "Grace-2026!" }
]
```

- `roles` werden zusätzlich zu den Rollen des Templates angelegt (mit Beispielen *Product Manager* und *Brand Manager*, ohne sie *User*). Ihre Berechtigungen muss es in der App geben: die der gewählten Module (`Identity.Users.View`, `Chat.Use`, `Reports.View`, ...), die der Beispiele, `<Modul>.<Plural>.View|Create|Edit|Delete` für die Entities der Spezifikation und die Berechtigungen ihrer Workflow-Übergänge (`<Modul>.<Plural>.Ship`). Die Prüfung zählt die möglichen auf.
- `users` brauchen eine E-Mail. `displayName` ist ohne Angabe der Teil vor `@`, `roles` nennt Rollen der Spezifikation oder des Templates, `admin` gibt alle Berechtigungen. Ohne `password` wird eines erzeugt; ein eigenes braucht mindestens 8 Zeichen mit Groß- und Kleinbuchstaben, einer Ziffer und einem Sonderzeichen.

`coworkee spec validate` und `coworkee new` melden jedes Problem mit seinem Pfad, zum Beispiel `modules[0].entities[1].properties[0].name: 'Id' is taken by the entity itself.`

## Module und Entities

Jedes Modul einer Spezifikation und jedes `coworkee module add` legt ein Projekt `src/<App>.<Modul>` an, aufgebaut wie die Marken in [Das erste Feature](first-feature.md). Für jede Entity bekommst du:

| Wo | Was |
|---|---|
| Contracts | `<Entity>Dto`, `AddEdit<Entity>Request`, `<Modul>Permissions.<Plural>` (ansehen, anlegen, bearbeiten, löschen) |
| Modul | Entity (`AuditedEntity`, `IMultiTenant`, `[Realtime]`, auf Wunsch `[ClientEntity]`, `[ProvideFacet]` an Facetten), Tabelle mit Maximallängen, Genauigkeiten, Fremdschlüsseln mit Löschverhalten und eindeutigen Indizes, Definitionen der Berechtigungen, OData-Set, Anlegen/Bearbeiten-Command mit Berechtigungsprüfung, Prüfung referenzierter Zeilen, Eindeutigkeitsprüfung und Validator (Pflicht, Längen, E-Mails, URLs, Enums), Lösch-Command, Mapping (`ToDto`-Methode oder Mapperly-Mapper; eine Referenz bringt Id und Anzeigetext ihres Ziels mit), Endpunkte `POST`, `PUT /{id}` und `POST /delete` unter `/api/v1/<plural>` |
| Contracts, einmal je Enum | `Enums/<Enum>.cs`, mit Namen serialisiert |
| Web-Client | Seite `/<modul>/<plural>` mit Datentabelle (Referenzen erweitert und mit ihrem Text angezeigt, Geldbeträge formatiert), Anlegen, Bearbeiten (Auswahlfelder für Referenzen, mehrzeilig für langen Text) und Löschen, Live-Aktualisierung, API-Client und einem Navigationseintrag in der Gruppe des Moduls |

Das Modul kommt in die `.slnx`, das Infrastrukturprojekt verweist darauf, und `<App>DatabaseModule` hängt davon ab. Die `Program.cs` des Web-Clients registriert die API-Clients und Navigationseinträge.

```bash
coworkee module add Sales --entity Order --property Number:string:required:50:unique --property Total:money --client-entity
coworkee entity add Sales Invoice -p Number:required:30 -p Order:ref=Order:required:onDelete=cascade -p Status:enum=InvoiceStatus:default=Open:facet \
  --enum InvoiceStatus=Open,Paid --mapping Mapperly
coworkee entity add Sales Delivery -p Name:required:100 -p Carrier:ref=Logistics.Carrier
coworkee migrations add AddSales
```

`--property` liest `Name[:typ][:required][:maxLänge][:flag][:schlüssel=wert]` (Standard: `Name:string:required:200`). Die Flags sind `required`, `unique`, `display`, `facet` und `searchable`. Die Schlüssel sind dieselben wie in einer Spezifikation: `enum`, `ref` (oder `reference`), `referenceDisplay`, `onDelete`, `inverse`, `default`, `label`, `precision`, `scale`, `searchable`. `--enum Name=Wert1,Wert2` legt ein Enum in den Contracts an, `--plural` setzt den Plural (Standard: Name + s). `entity add` braucht ein von der CLI angelegtes Modul.

Eine Referenz darf auf jede Entity der App zeigen, die ein OData-Set hat, ob erzeugt oder aus den Beispielen (`ref=Catalog.Brand`); das Modul verweist dann auf das Projekt des Ziels. Die erzeugte Liste lädt ihre Referenzen mit `$expand`, und ein `$expand` in ein Set, das der Benutzer nicht lesen darf, wird mit 403 beantwortet. Deshalb schließt die View-Berechtigung der Entity die View-Berechtigung jeder referenzierten Entity im selben Modul ein. Liegt das Ziel in einem anderen Modul, gibt die CLI eine `note` mit der Berechtigung aus, die die Rollen zusätzlich brauchen.

### Generierte DTOs

Mit `--codegen` schreibt die CLI `<Entity>Dto` und das Mapping nicht nur einmal. Stattdessen werden beide bei jedem Build aus der Entity generiert (siehe [DTOs und Mapping](../fundamentals/dtos.md#mit-der-cli)):

```bash
coworkee module add Crm --entity Customer -p Name:required:200 --codegen
coworkee entity add Crm Contact -p Email:email:required -p Customer:ref=Customer:required:inverse=Contacts --codegen --mapping Manual
```

- Die Entity bekommt `[AutoGenerateDto(Namespace = "<App>.Contracts.<Modul>")]`; Handler, Endpunkte, Seite und API-Client nutzen das generierte `<Entity>Dto` und `ToDto()` genau wie von Hand geschriebene.
- Das Modul verweist auf `Coworkee.CodeGen` (und `Riok.Mapperly`) und bekommt eine `codegen.json`. Danach kommen die DTOs nach `src/<App>.Contracts/<Modul>/Generated/` und die Mappings nach `src/<App>.<Modul>/Generated/`, ohne die Id-, Mandanten-, Audit- und Soft-Delete-Spalten. Eine vorhandene `codegen.json` bleibt, wie sie ist.
- Das Mapping ist ein Mapperly-Mapper; `--mapping Manual` nutzt die generierten Extension-Methoden.
- Der Generator schreibt seine Dateien, während das Modul kompiliert. Deshalb baut die CLI das Modul am Ende einmal. Dieser Build schlägt fehl, weil das DTO noch fehlt; das ist so vorgesehen. Committe die Dateien beider `Generated`-Ordner zusammen mit der Entity.
- Ein generiertes DTO enthält das generierte DTO einer referenzierten Entity. Referenzen müssen deshalb auf Entities desselben Moduls zeigen, deren DTO ebenfalls generiert wird; andere lehnt die CLI ab. Inverse Collections stehen nicht im DTO (`[IgnoreOnGeneration]`).

### Erzeugte Entities ändern

Eigenschaften, Entities und Module, die die CLI erzeugt hat, kannst du später ändern und entfernen. Die Befehle erkennen jede Stelle an ihrer erzeugten Form (mit Roslyn) und ändern sie dort:

```bash
coworkee entity property add Sales Order Note:text --dry-run
coworkee entity property change Sales Order Total:money:required
coworkee entity property remove Sales Order Note
coworkee entity remove Sales Invoice
coworkee module remove Legacy --dry-run
```

- `property add` und `change` verwenden dieselbe Syntax wie `--property`; `change` behält Name und Platz der Eigenschaft. Sie ändern Entity, Tabellen-Mapping, DTO, Request, Handler, Validator, Mapping, Seite, Suchfelder und die globale Suche.
- `entity remove` löscht die Dateien der Entity und ihre Zeilen in der Modulklasse, in `Program.cs` des Web-Clients, in den Demo-Rollen (`DemoUsers.cs`) und in `.coworkee/app.json`. Solange eine andere Entity auf sie verweist, verweigert der Befehl das. `module remove` tut dasselbe für ein mit `module add` angelegtes Modul: Projekt, Contracts, Seiten, die Zeile der `.slnx`, die Projektreferenz und `[DependsOn]` des Datenbankmoduls. Solange ein anderes Projekt darauf verweist, geht auch das nicht.
- Geändert wird nur Code, der noch so aussieht, wie ihn die CLI erzeugt hat. Wurde eine Stelle von Hand geändert, fehlt sie oder kommt sie mehrfach vor, steht sie als `not changed <datei>: <stelle>: <grund>` in der Ausgabe und bleibt, wie sie ist. Die Eigenschaft der Entity-Klasse selbst muss gefunden werden, sonst ändert sich gar nichts. Code außerhalb der erzeugten Dateien, der eine entfernte Entity oder ein entferntes Modul noch nutzt, wird aufgelistet (`reference: still uses ...`), nie geändert. Usings und Projektreferenzen bleiben.
- `--dry-run` zeigt, was sich ändern würde. Entweder werden alle Dateien geschrieben oder keine. Leg danach eine Migration an (die CLI schlägt den Namen vor).

## Seed-Contributors

`coworkee seed add <Name>` schreibt einen [Seed-Contributor](../fundamentals/persistence.md#seed-contributors): Daten, die jede Datenbank braucht und die das Migrationsprojekt bei jedem Lauf prüft und schreibt. Der Befehl erzeugt nur die Klasse; ausgeführt wird sie mit den Migrationen (`coworkee run`, `coworkee db seed`, ein Deployment).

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

Hast du schon eine Datenbank, eine API oder eine Tabelle? `coworkee entity import` macht daraus ein Modul:

```bash
coworkee entity import --from db "Host=localhost;Database=shop;Username=app;Password=..." --module Legacy --tables orders,customers
coworkee entity import --from db legacy.db --dry-run
coworkee entity import --from openapi https://localhost:7301/openapi/v1.json --module Store
coworkee entity import --from csv suppliers.csv --spec-out shop.json
coworkee migrations add ImportLegacy
```

| Quelle | Was wozu wird |
|---|---|
| `db` (Postgres, SQL Server, SQLite) | Tabellen werden Entities, Spalten Eigenschaften mit Typ, Pflicht (not null), maximaler Länge, Stellen und Nachkommastellen, eindeutige Indizes über eine Spalte `unique`, Fremdschlüssel über eine Spalte Referenzen (mit `cascade` oder `setNull`), Enum-Typen von Postgres Enums. Den Provider errät der Befehl aus dem Connection-String (eine vorhandene Datei bedeutet SQLite); mit `--provider` gibst du ihn an. |
| `openapi` (OpenAPI 3 oder Swagger 2, JSON) | Objekt-Schemas aus `components.schemas` werden Entities (ein Suffix `Dto` fällt weg, `allOf` wird zusammengeführt), String-Enums Enums, `$ref` Referenzen, `format` wählt Datum, Uhrzeit, UUID, E-Mail und URL; `customerId` neben einem importierten `Customer` wird ebenfalls eine Referenz. YAML-Dokumente wandelst du vorher in JSON um. |
| `csv` | die Kopfzeile benennt die Eigenschaften, die ersten 500 Zeilen ergeben ihre Typen (bool, int, long, decimal, guid, Datum, Uhrzeit, Zeitpunkt, E-Mail, URL, String mit maximaler Länge) und ob sie Pflicht sind. |

Namen werden zu C#-Bezeichnern (aus `order_items` wird `OrderItems`), Tabellennamen kommen in die Einzahl (aus `Orders` wird `Order`). Namen, die der erzeugte Code selbst nutzt, bekommen ein Suffix (aus `Task` wird `TaskItem`). Jede Entity hat ihre eigenen Id-, Mandanten- und Audit-Spalten, deshalb werden diese weggelassen; ein fachlicher Primärschlüssel bleibt als eindeutige Eigenschaft.

Der Befehl zeigt jede Entity und alles, was er ausgelassen hat: Verknüpfungstabellen einer Many-to-many-Beziehung (nicht unterstützt, leg stattdessen eine Entity mit zwei Referenzen an), JSON-, XML-, Binär- und Geo-Spalten, Fremdschlüssel über mehrere Spalten oder auf nicht importierte Tabellen und Listen in einer API.

Ohne `--spec-out` kommt das Modul direkt in die App. Ein neues Modul wird in einem Schritt angelegt, ein vorhandenes bekommt die Entities nacheinander, referenzierte zuerst. `--spec-out` schreibt das Modul stattdessen in eine Spezifikation (in einer vorhandenen bleibt alles andere erhalten), und `--dry-run` gibt nur die Spezifikation und ihre Probleme aus. Bevor etwas geschrieben wird, wird alles wie eine Spezifikation geprüft. `--codegen` generiert die DTOs der importierten Entities wie [oben](#generierte-dtos).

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

Die CLI muss wissen, womit die App angelegt wurde. `coworkee new` hält das in `.coworkee/app.json` fest (jede Option, die vom Standard abweicht, deine Module und Entities, keine Passwörter); `coworkee add` aktualisiert die Datei. Bei Apps, die älter als diese Datei sind, liest die CLI die Optionen aus dem, was das Template geschrieben hat: Paketreferenzen, AppHost, Infrastrukturmodul und Seed. `coworkee spec current` zeigt, was sie dabei findet.

Dann legt sie in einem temporären Ordner zweimal eine App aus dem Template der Coworkee-Version deiner App an, einmal mit den bisherigen und einmal mit den neuen Optionen, und übernimmt den Unterschied in deine Dateien:

| Fall | Was passiert |
|---|---|
| Eine neue Datei des Templates | Sie kommt dazu |
| Eine Datei, die du nie angefasst hast | Sie wird zur neuen Fassung des Templates |
| Eine Datei, die du geändert hast, und die Änderung des Templates passt dazu | Beides wird zusammengeführt (`git merge-file`) |
| Eine Datei, die du geändert hast, und beide Änderungen widersprechen sich | Deine Datei bleibt; `<datei>.rej` enthält die Zusammenführung mit Konfliktmarkern, die CLI listet sie auf |
| Eine Datei, die das Template nicht mehr hat | Gelöscht, wenn du sie nie angefasst hast, sonst aufgelistet |

Übernimm jede `.rej` von Hand in ihre Datei und lösche sie dann. Zwei Dateien geraten nie in Konflikt:

- `Directory.Packages.props` bekommt die `PackageVersion` des Templates für jedes Paket, auf das ein Projekt verweist, das aber in den Props fehlt. Jedes davon wird als `package` gemeldet. (Die eigenen Props einer App lassen sich selten sauber zusammenführen, und ohne die Version würde der Restore mit NU1010 fehlschlagen.)
- `LOGIN.md` und `DemoUsers.cs` ändern sich nur dort, wo eine Option sie ändert. Das Template erzeugt jedes Mal ein neues Administrator-Passwort, deshalb nimmt die CLI das der App (aus `DemoUsers.cs` oder, wenn die App dort ein eigenes Passwort gesetzt hat, aus `LOGIN.md`).

Vorhandene Migrationen bleiben unberührt. Hat sich das Datenbankmodell geändert, führt die CLI nach dem Zusammenführen den Restore aus und legt die Migration `Add<Option>` an (zum Beispiel `AddReports`), mit dem Provider der App. `--no-migration` lässt das aus. `--template-source` nimmt ein lokales `Coworkee.Templates`-Paket (hat die App den Feed `coworkee-local` in ihrer `nuget.config`, wird es dort von selbst gefunden).

`coworkee remove` macht nur weiter, wenn sich jede betroffene Datei sauber zusammenführen lässt; sonst ändert der Befehl nichts und listet die Dateien auf. Entfernst du ein Modul mit eigenen Tabellen, bekommst du eine Migration, die sie samt Daten löscht.

Mit `--spec` erzeugt die CLI die Module und Entities der Spezifikation, die die App noch nicht hat, genau wie `coworkee module add` und `coworkee entity add`. Coworkee Studio nutzt das für *Bestehende App öffnen*.

## Die lokale Datenbank

| Befehl | Was er tut |
|---|---|
| `coworkee db reset [--yes]` | Löscht die Datenbank: das Daten-Volume des AppHosts (`<app>.apphost-<hash>-postgres-data` bzw. `-sqlserver-data`) oder die SQLite-Datei `.data/<name>.db`. Stoppe vorher den AppHost; der nächste Start migriert und befüllt sie neu |
| `coworkee db seed` | Führt das Migrationsprojekt gegen die laufende Datenbank aus: Migrationen, Demo-Benutzer und Rollen sowie die Seed-Contributors |
| `coworkee db backup [datei]` | `pg_dump` im laufenden Postgres-Container, `BACKUP DATABASE` mit `sqlcmd` im SQL-Server-Container oder eine Kopie der SQLite-Datei; standardmäßig nach `.data/backups/` |
| `coworkee db restore <datei> [--yes]` | Der umgekehrte Weg: `pg_restore --clean`, `RESTORE DATABASE ... WITH REPLACE` oder die Kopie zurück |

`reset` und `restore` fragen nach, bevor sie etwas löschen; `--yes` überspringt die Frage (Skripte). Hast du eine App aus mehreren Ordnern gestartet, hat sie mehrere Volumes; wähle eines mit `--volume <name>`. Bei Postgres und SQL Server muss die App für `seed`, `backup` und `restore` laufen (`coworkee run`); bei SQLite und SQL Server stoppst du sie vor einem Restore.

## Coworkee Studio

```bash
coworkee ui
coworkee ui --spec shop.json
```

`coworkee ui` startet Coworkee Studio, einen Desktop-Assistenten für Name, Titel, Logo, Farben, Module, Anmeldedesign, Theme und Entities. Er legt die App mit dieser CLI an. Das Studio ist das globale Tool `Coworkee.Studio` (Befehl `coworkee-ui`): `coworkee ui` installiert es in der Version der CLI, wenn es fehlt, und aktualisiert es, wenn es älter ist. Weitere Argumente werden an das Studio weitergegeben, siehe [Coworkee Studio](studio.md).

Für lokale Builds gibt es `--prerelease`, `--add-source <ordner>` und `--studio-version <version>`. Eine Version, die du ausdrücklich nennst, wird auch dann installiert, wenn sie älter als die installierte ist. `--prerelease` nimmt die neueste Vorabversion statt der Version der CLI und wird ignoriert, wenn du auch `--studio-version` angibst.

## KI-Assistent

```bash
coworkee assistant
coworkee assistant --tool claude|codex|gemini
```

`coworkee assistant` startet ein auf diesem Rechner installiertes KI-Programmierwerkzeug (Claude Code, OpenAI Codex CLI oder Gemini CLI) mit seiner eigenen Terminal-Oberfläche im Ordner der App. Es bekommt `coworkee mcp` nur für diese Sitzung und einen kurzen Hinweis zu Coworkee. Das Werkzeug läuft über dein eigenes Konto und Kontingent. Sind mehrere installiert, fragt der Befehl, welches du willst, oder du nennst es mit `--tool`. Ist keines installiert, sagt er dir, wo du eines bekommst, und endet mit 1. Siehe [KI-Assistent](assistant.md).

`coworkee` ohne Argumente zeigt im Terminal das Coworkee-Logo und ein Menü (KI-Assistent, neue App, App starten, Coworkee Studio, Hilfe). Bei umgeleiteter Ausgabe, in CI oder ohne Terminal gibt der Befehl die Hilfe aus. Auch `coworkee --version` und `coworkee --help` zeigen das Logo nur im Terminal. `NO_COLOR` schaltet die Farben ab.

![coworkee ohne Argumente im Terminal: das Logo, das Menü und die Eingabeaufforderung](../assets/screenshots/cli-menu-wide.webp){ width=620 }

Terminals mit weniger als 60 Spalten bekommen ein kleines Logo:

![Dasselbe in einem Terminal mit 50 Spalten](../assets/screenshots/cli-menu-narrow.webp){ width=360 }

Wenn kein Werkzeug installiert ist:

![coworkee assistant ohne installiertes Werkzeug: wo man eines bekommt](../assets/screenshots/cli-assistant-none.webp){ width=620 }

## IDE-Erweiterungen

`coworkee ide --solution <ordner>` liefert die Seiten der [Erweiterungen für Visual Studio und Rider](ide-extensions.md) für eine Solution auf `127.0.0.1` und spricht über stdin und stdout mit der IDE. Die Erweiterungen starten den Befehl selbst; Optionen und Protokoll stehen auf [ihrer Seite](ide-extensions.md#coworkee-ide). `coworkee --version` gibt nur die Version aus (`0.1.57`); die Erweiterungen vergleichen sie mit der Version, die sie brauchen.

## Weitere Befehle

| Befehl | Was er tut |
|---|---|
| `coworkee run` | Startet das `*.AppHost`-Projekt der Solution |
| `coworkee migrations add <name>` | `dotnet ef migrations add <name>` mit dem `*.Infrastructure`-Projekt als Projekt und Startprojekt; führt vorher den Restore der Solution aus, wenn es für dieses Projekt noch keinen gab (frischer Clone oder Worktree) |
| `coworkee module add <name>` | Ein Feature-Modul mit seiner ersten Entity, siehe oben |
| `coworkee entity add <modul> <name>` | Eine weitere Entity in einem Modul, siehe oben |
| `coworkee entity property add\|change\|remove <modul> <entity> <eigenschaft> [--dry-run]` | Fügt eine Eigenschaft einer erzeugten Entity in allen Dateien hinzu, ändert oder entfernt sie, siehe [Erzeugte Entities ändern](#erzeugte-entities-andern) |
| `coworkee entity remove <modul> <name> [--dry-run]`, `coworkee module remove <name> [--dry-run]` | Entfernt eine erzeugte Entity oder ein erzeugtes Modul samt Verdrahtung, siehe oben |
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
| `coworkee deploy [compose\|azure\|k8s] [-o <ordner>] [--no-build] [--without <tool>] [--with mailpit] [--admin-email <email>]` | Veröffentlicht den AppHost mit seinen Tools für Docker Compose (mit ausgefüllter `.env`, den Images und einer Liste der Adressen und der Anmeldung), Azure Container Apps oder Kubernetes, siehe [Deployment](../hosting/deployment.md) |
| `coworkee deploy azure --resource-group <gruppe> --location <region> --apply [--subscription <id>] [--name <name>] [--own-azure-sign-in] [--yes]` | Deployt nach Azure Container Apps in genau diese Ressourcengruppe (die Azure CLI muss angemeldet sein; `--own-azure-sign-in` nutzt die eigene Anmeldung der App in `~/.coworkee/azure`, was im Eintrag vermerkt wird), startet die Migrationen und bewahrt die erzeugten Parameter in `.coworkee/deployments` auf, siehe [Deployment](../hosting/deployment.md#von-deinem-rechner-deployen) |
| `coworkee deploy azure --github [--resource-group-prefix <präfix>] [--location <region>] [--branches <branch>...] [--teardown-on-delete true\|false] [--force]` | Schreibt `.github/workflows/deploy-azure.yml` aus den `deploy*`-Optionen der App und den angegebenen Schaltern und speichert sie in `.coworkee/app.json`; ein von Hand geänderter Workflow wird nur mit `--force` überschrieben, siehe [Deployment](../hosting/deployment.md#jeden-branch-mit-github-actions-deployen) |
| `coworkee doctor` | Prüft die Werkzeuge, siehe oben |
| `coworkee ui` | Coworkee Studio |
| `coworkee assistant [--tool <werkzeug>]` | Ein installiertes KI-Programmierwerkzeug mit dem Coworkee-MCP-Server, siehe [KI-Assistent](assistant.md) |
| `coworkee mcp [--read-only]` | [MCP-Server](mcp.md) über stdio; `--read-only` bietet nur die Tools an, die nichts ändern |
| `coworkee ide --solution <ordner>` | Die Seiten der [IDE-Erweiterungen](ide-extensions.md), gestartet von Visual Studio und Rider |

`coworkee update` setzt nicht nur die Version. Die CLI bringt die Upgrade-Regeln jeder Coworkee-Version mit (`upgrade-rules.json`, aus dem [Changelog](../reference/changelog.md)). Für jede Version zwischen der deiner App und der neuen macht der Befehl Folgendes:

- Er zeigt die Breaking Changes.
- Er erledigt, was automatisch geht: Umbenennungen wie `PostgresFixture` zu `DatabaseFixture`, Paket- und SDK-Versionen, die für die neue Version zu alt sind, die Zeile für den Ladebildschirm in `App.razor` und einzelne neue Zeilen, die er mit derselben Einrückung nach der Zeile einfügt, zu der sie gehören (etwa `builder.ConfigureContainer(new DefaultServiceProviderFactory());` im Migrations-Host).
- Er listet auf, was du von Hand tun musst, mit jeder betroffenen Stelle als `datei:zeile`.

Außerdem hebt er die eigenen Nextended-Pins der App in `Directory.Packages.props` an (`Nextended.CodeGen`, `Nextended.Aspire.Hosting.*`, ...), wenn sie älter sind als die Nextended-Version, von der die neuen Coworkee-Pakete abhängen, denn mit einem niedrigeren Pin würde der Restore mit NU1605 fehlschlagen. Neuere Pins bleiben. `--dry-run` zeigt all das und ändert nichts.

Danach führst du `dotnet restore` aus. Die CLI sagt dir, wenn sich das Modell der Bibliothek geändert hat und du eine Migration brauchst (`coworkee migrations add CoworkeeUpdate`).

`coworkee self-update` aktualisiert die Tools selbst: `dotnet tool update -g Coworkee.Cli` und, wenn das Studio installiert ist, `dotnet tool update -g Coworkee.Studio`, beide auf die neueste Version auf nuget.org oder auf `--version`. Eine Vorabversion der CLI berücksichtigt auch Vorabversionen; ein Release tut das mit `--prerelease`. Unter Windows kann sich die laufende `coworkee.exe` nicht selbst ersetzen, deshalb läuft das Update in einem eigenen Fenster, sobald der Befehl beendet ist.

## Ausgabe für Werkzeuge

`coworkee new` schreibt vor jedem Schritt eine Zeile `==> <schritt>` (Template installieren, Solution anlegen, Modul erzeugen, Restore, Migration anlegen, Git), vor jedem Befehl, den es ausführt, `> <befehl>`, und endet mit einem Code ungleich 0, wenn ein Schritt fehlschlägt. Probleme mit der Eingabe stehen auf stderr, jedes in einer eigenen Zeile.

## Ohne das Tool

Das Template funktioniert auch mit reinem `dotnet new`; die Schalter heißen wie die Ids der Tabelle (`--eventBus`, `--primaryColor`, ...):

```bash
dotnet new install Coworkee.Templates
dotnet new coworkee -n Shop --samples false --keycloak true --title "My Shop" --theme Sunset
dotnet run --project Shop/src/Shop.AppHost
```

`dotnet new coworkee --help` listet sie auf. Kopiere ein Logo selbst nach `src/<Name>.Web.Client/wwwroot`, bevor du `--logo <dateiname>` angibst.
