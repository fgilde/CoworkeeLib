# Coworkee Studio

Coworkee Studio ist der Desktop-Assistent zur [Kommandozeile](cli.md). Er führt dich Seite für Seite durch eine neue App, erklärt, was jede Entscheidung bringt und kostet, und zeigt Logo, Theme und Anmeldedesign als Vorschau. Du beschreibst deine Entities, und die CLI legt die Solution an. Bestehende Apps öffnen sich mit einer Übersicht, in der du sie startest und [nach Azure deployst](#deployen). Das Studio läuft unter Windows, macOS und Linux, in acht Sprachen.

![Coworkee Studio](../assets/screenshots/studio-architecture-light-de.webp)

## Installieren und starten

```bash
dotnet tool install -g Coworkee.Cli
coworkee ui
```

Mehr brauchst du nicht. `coworkee ui` installiert das Studio (globales Tool `Coworkee.Studio`, Befehl `coworkee-ui`) in der Version der CLI, wenn es fehlt, aktualisiert es, wenn es älter ist, und startet es. Weitere Argumente gehen an das Studio:

| Argument | |
|---|---|
| `--spec <datei>` | Öffnet eine [App-Spezifikation](cli.md#app-spezifikationen) |
| `--output <ordner>` | Ordner, in dem der Ordner der App angelegt wird |
| `--theme light` oder `dark` | Farbmodus (Standard: der des Systems) |
| `--lang en`, `de`, `fr`, `es`, `it`, `nl`, `pl` oder `pt` | Sprache (Standard: die des Systems, sonst Englisch) |

```bash
coworkee ui --spec shop.json
```

Für lokale Builds von Coworkee: `coworkee ui --add-source <ordner> --studio-version <version>`.

Das Fenster öffnet sich sofort mit einem Startbildschirm, während das Studio deine Apps liest und seine Seiten aufbaut. Das Coworkee-Logo setzt sich zusammen, darunter stehen die Version und was gerade lädt. Ist alles bereit, fliegt das Logo in die Titelleiste, und der Startbildschirm geht in das Studio über. Ein Klick oder `Esc` überspringt die Animation; **Weniger Bewegung** in den [Einstellungen](#einstellungen) ersetzt sie durch ein einfaches Überblenden. Kann das Studio nicht starten, zeigt der Startbildschirm den Grund und eine Schaltfläche **Schließen**.

## Die Seiten

Das Panel links zeigt, wo du bist; mit einem Klick kommst du zu jeder Seite zurück, die du schon gesehen hast. `Alt+→` und `Alt+←` blättern vor und zurück, `Strg+N` beginnt eine neue App, `Strg+O` und `Strg+S` öffnen und speichern eine Spezifikation, `F1` öffnet die Hilfe. Das Symbol oben zeigt, ob die Spezifikation gültig ist; Probleme erscheinen auf der Seite, zu der sie gehören.

### Willkommen

Hier beginnst du eine neue App, öffnest eine Spezifikation (eine `.json` aus der CLI, dem [MCP-Server](mcp.md) oder einer früheren Sitzung), öffnest eine bestehende App oder wählst eine der zuletzt geöffneten Spezifikationen und Apps. Eine Spezifikation öffnet sich im Assistenten. Eine App öffnet sich mit ihrer Übersicht, wo du sie startest, siehst, wohin sie deployt ist, und sie deployst (siehe [Bestehende App öffnen](#bestehende-app-offnen)). Darunter findest du **Mit einer Vorlage starten** und **Meine Apps**.

![Willkommen](../assets/screenshots/studio-welcome-light-de.webp)

#### Mit einer Vorlage starten

Hier stehen die [Startvorlagen](gallery.md) als Karten, mit Suchfeld und Tag-Filter: ERP, HR-Selfservice, Reparaturwerkstatt, Recruiting, CRM, Helpdesk, Asset-Portal, kleiner Shop, Events und Anträge mit Genehmigung, jede mit ihren Abläufen. Ein Klick füllt alle Seiten des Assistenten mit dieser Spezifikation und öffnet *Grundlagen*. Ab da ist es deine App: Benenne sie um und ändere, was du willst.

![Mit einer Vorlage starten](../assets/screenshots/studio-gallery-light-de.webp)

#### Meine Apps

Jede App, die das Studio angelegt hat, landet in dieser Liste, mit Ordner, Datum und den Optionen, die vom Template abweichen. Über **Ordner hinzufügen** sagst du dem Studio, wo deine Apps liegen; es sucht dort bis zu drei Ebenen tief nach `.coworkee/app.json` (schreibt die CLI) oder einer Solution mit `*.AppHost`-Projekt. So tauchen auch Apps auf, die mit `coworkee new` entstanden sind.

Zu jeder App siehst du, ob sie läuft. Das Studio schaut nach dem Prozess des AppHosts (`Shop.AppHost`), deshalb zählt auch eine App, die du aus Visual Studio oder mit `coworkee run` gestartet hast. Es warnt dich auch, wenn ein anderes Programm den Port des Dashboards belegt. **Starten** und **Stoppen** funktionieren wie auf der Seite *Anlegen*.

Solange die App läuft, öffnen Links das Aspire-Dashboard (mit Login-Token, wenn das Studio sie gestartet hat), Web-App und API sowie Grafana und WebDataStudio. Die beiden letzten bekommen ihre Ports von Aspire erst beim Start, deshalb führen ihre Links ins Dashboard, wo die Adresse neben der Ressource steht.

Darunter siehst du die letzte Zeile der Ausgabe und weitere Links: **Übersicht und Deployments** öffnet die Übersicht der App (siehe [Bestehende App öffnen](#bestehende-app-offnen)), **Im Studio bearbeiten** öffnet sie im Assistenten, andere öffnen Ordner, Solution und VS Code.

### Grundlagen

Der Name wird zum Präfix aller Projekte und Namespaces (`Shop.Api`, `Shop.Web`), deshalb gilt dieselbe Regel wie in der CLI: ein Buchstabe, dann Buchstaben oder Ziffern. Den Titel sehen die Benutzer im Browser, in der App-Leiste, auf den Anmeldeseiten und im Aspire-Dashboard. Der Speicherort ist der Ordner, in dem der Ordner der App angelegt wird.

Die Karte *Versionsverwaltung* führt `git init` im neuen Ordner aus (`--git`). Hier trägst du auch das GitHub-Repository als `owner/repo` ein (`--repository`), dann bekommt die README ein [QuickRun](https://quickrun.org)-Badge. Hat die Angabe nicht die Form `owner/repo`, siehst du das direkt unter dem Feld.

![Grundlagen](../assets/screenshots/studio-basics-light-de.webp)

### Branding

Auf dieser Seite wählst du das Logo, eines der einundzwanzig [eingebauten Themes](../modules/theming.md) (als Karten in hell und dunkel) und mit einem Farbwähler die Markenfarben. Die Live-Vorschau zeichnet die Oberfläche der App (App-Leiste, Navigation, Karten, Schaltflächen) in Farben, Schrift und Eckenradius des Themes, hell und dunkel nebeneinander. Gibst du Markenfarben an, bekommt die App ein eigenes Theme, das wie der Titel heißt und auf dem gewählten aufbaut.

![Branding](../assets/screenshots/studio-branding-light-de.webp)

### Anmeldung

Du wählst aus sieben Layouts, gezeichnet als kleine animierte Skizzen der echten [Anmeldeseiten](../security/sign-in-pages.md) in den Farben deines Themes:

- `Card` (Karte), `Split` und `Slide`
- `Spotlight`: Der Hintergrund füllt die Seite, das Formular schwebt in einem hohen Panel an einer Seite
- `Poster`: große Schrift auf der einen Seite, ein ruhiges Formular mit unterstrichenen Feldern auf der anderen
- `Stack` (Stapel): die Formularkarte vor zwei geneigten Karten
- `Minimal`: ein großes Logo und das Formular direkt auf dem Hintergrund

Die Karte *Hintergründe* darunter zeigt den einen oder die zwei Hintergründe des Layouts, unter den Namen, die das Layout ihnen gibt (*Seitenhintergrund*, *Formularseite*, *Medienseite*, *Panel*, *Poster*, *Karten dahinter*). Für jeden nimmst du den Standard des Themes, ein Bild oder Video (eine lokale Datei oder eine http(s)-Adresse), eine Farbe oder einen Verlauf.

Ein Verlauf zeigt seine zwei bis acht Farbstopps auf einem Balken. Klick auf den Balken, um einen Stopp in der Farbe hinzuzufügen, die der Verlauf dort hat, und zieh einen Griff, um seinen Stopp zu verschieben. In der Zeile darunter stellst du Farbe (mit dem Farbwähler oder als Text: `#rrggbb`, `#rrggbbaa`, `rgb()`, `hsl()` oder eine Theme-Farbe wie `primary`) und Position ein oder entfernst den Stopp. Daneben stehen die Art (linear, radial, konisch), der Winkel, *Animiert* und ein Muster, das den Verlauf so zeigt, wie die Seite ihn zeichnet.

Die Karte *Aussehen* enthält nur, was das Layout bietet: die Seite, die Oberfläche (`Solid` oder `Glass`, bei Card und Spotlight), *Aurora* (treibende Farbfelder), das Abdunkeln des Hintergrundbilds, die Neigung der Karten dahinter (Stack) und die Logogröße (Minimal). Dazu kommt der Hintergrund des [Ladebildschirms](../modules/theming.md#ladebildschirm) (`Animated`, `SignInMedia` oder `Plain`). Alle Skizzen und die große Vorschau zeigen deine Auswahl. Eine Spezifikation mit den alten Layouts `Glass` oder `Aurora` öffnet sich als `Card` mit Glasoberfläche oder Aurora-Animation.

![Anmeldung](../assets/screenshots/studio-signin-light-de.webp)

### Architektur

Ganz oben steht eine Reihe von Vorlagen für typische Apps. Eine Vorlage stellt Module und Infrastruktur ein; welchen Kompromiss sie eingeht, steht im Tooltip:

| Vorlage | Datenbank | KI-Anbieter | Redis | Für |
|---|---|---|---|---|
| Minimal | Postgres | (kein Assistent) | aus | Die Oberfläche, eine Instanz; Module kommen später |
| Business-App | Postgres | (kein Assistent) | an | Audit-Log, Dateien, Backups, Client-Entities, CI |
| Teamarbeit | Postgres | Anthropic | an | Chat, Kommentare und der Assistent über Instanzen hinweg |
| SaaS-Plattform | Postgres | Azure OpenAI | an | Mandanten, Editionen, Keycloak, RabbitMQ, Azure Blob |
| Lokale Demo | SQLite | Ollama | aus | Offline auf einem Rechner ohne Schlüssel; nur ein Schreiber gleichzeitig, keine Backups |
| Alles | Postgres | Ollama | an | Jedes Modul und jeder Container |

Das Filterfeld unter den Vorlagen grenzt die Seite auf die Optionen ein, deren Texte deine Eingabe enthalten: Titel, Schalter (`--chat`), Paket, Beschreibung, wann sie passt, Vor- und Nachteile und die Auswahlmöglichkeiten (`SQLite` findet die Datenbank, `OpenRouter` den KI-Assistenten). Treffer sind in den Karten markiert, Gruppen ohne Treffer werden ausgeblendet.

**Karten** und **Liste** schalten die Gruppen zwischen Karten und einer Liste mit einer Zeile pro Option um: Logo, Name, Schalter und Paket, zwei Zeilen der Beschreibung (die ganze steht im Tooltip), die Auswahlmöglichkeiten und der Umschalter. Du findest die beiden Schaltflächen in der Zeile der ersten Gruppe unter dem KI-Assistenten; dieser Abschnitt selbst ändert sich nicht. Das Studio merkt sich die gewählte Ansicht.

![Optionen filtern](../assets/screenshots/studio-architecture-filter-light-de.webp)

![Die Optionen als Liste](../assets/screenshots/studio-architecture-list-dark.webp)

**KI-Assistent** steht vorne, damit danach nur noch Karten folgen. Der Schalter des Moduls (`--ai`) sitzt im Kopf des Abschnitts; solange er aus ist, siehst du nur Schalter und Beschreibung. Ist er an, wählst du den [Modellanbieter](../modules/ai.md#anbieter) aus einem Raster mit Logos: Anthropic, OpenAI, Azure OpenAI, Gemini, OpenRouter, Mistral, Groq, DeepSeek, xAI, Together, Fireworks, Ollama, LM Studio oder einen beliebigen OpenAI-kompatiblen Server. Modell und Adresse kannst du ebenfalls angeben; bleiben sie leer, gelten die Standards des Anbieters. Ollama bringt einen Container mit, der das Modell lädt.

Ein API-Schlüssel, den du hier eingibst, kommt nie in die Spezifikation. Nach dem Anlegen schreibt das Studio ihn in die User Secrets des AppHosts (`dotnet user-secrets set Parameters:ai-apikey`), der Assistent ist also vom ersten Start an eingeschaltet. All das kannst du später auf der [KI-Seite](../modules/ai.md#die-ki-seite) der App ändern.

![KI-Assistent](../assets/screenshots/studio-ai-light-de.webp)

Danach kommt **Infrastruktur**. Zuerst stehen dort die Entscheidungen, die bestimmen, wie die App läuft, jede mit ihren Folgen direkt darunter, dann Keycloak, der Blob-Speicher und Open WebUI:

- **Datenbank**: PostgreSQL (jedes Modul, Backups über die Admin-Seiten), SQL Server (ebenfalls Backups über die Admin-Seiten, ein schwerer Container) oder SQLite (kein Container, eine Datei unter `.data`, nur ein Schreiber gleichzeitig, Hintergrundjobs im Speicher, keine Backups). Mit SQLite ist die Karte *Datenbank-Backups* deaktiviert, und das Modul fehlt in der App.
- **Redis**: SignalR-Backplane, gemeinsame Anwesenheit, Caches und Anmeldesitzungen über Instanzen hinweg; ohne Redis bleibt alles im jeweiligen Prozess, was für eine einzelne Instanz reicht.
- **Grafana** und **WebDataStudio**: Grafana hat Dashboards für die Telemetrie aller Dienste und für die App-Datenbank, WebDataStudio zeigt die Datenbank im Browser. Für beide gilt die Anmeldung des Administrators ([Grafana und WebDataStudio](../hosting/observability.md)).
- **SigNoz** (standardmäßig aus): Traces, Metriken, Logs, Dashboards und Alert-Regeln in einer Oberfläche, neben oder statt Grafana, Anmeldung über den Auth-Server ([SigNoz](../hosting/observability.md#signoz)).
- **n8n** (standardmäßig aus): Workflow-Automatisierung für Integrationen mit anderen Systemen (ERP, Mail, Chat, KI-Ketten), von Administratoren im Browser gebaut; n8n kennt die API und die Tools der App, Administratoren melden sich einmal am Auth-Server an. Die Karte nennt die Grenzen: keine Anmeldung pro Benutzer und die Sustainable Use License (frei für die eigene Nutzung, nicht zum Weiterverkauf von n8n als Dienst) ([n8n](../hosting/n8n.md)).
- **Midway** (standardmäßig aus): ein Debugging-Proxy wie Fiddler; die Admin-Einstellung *Ausgehende Aufrufe über Midway leiten* schickt die ausgehenden Aufrufe der Dienste (Webhooks, externe APIs) über den Proxy, auch HTTPS, und der Webhook-Dialog bietet seinen Capture-Listener als Testziel an. Die Karte nennt, was er aufzeichnet, solange er eingeschaltet ist: Tokens und personenbezogene Daten ([Midway](../hosting/midway.md)).
- **Uptime Kuma** (standardmäßig aus): Verfügbarkeitsüberwachung mit einem Monitor für jeden Dienst und jedes Tool und der öffentlichen Statusseite `/status/<app>`, bei jedem Start eingerichtet; Administratoren melden sich am Auth-Server an. Die Karte nennt die Grenzen: Alle Administratoren teilen sich einen Benutzer, und auf Azure beginnt der Verlauf mit jedem Neustart neu ([Uptime Kuma](../hosting/uptime-kuma.md)).
- **PDF-Werkzeuge (Stirling-PDF)** (standardmäßig aus): PDF-Werkzeuge für die Benutzer im Browser (zusammenfügen, teilen, komprimieren, umwandeln, OCR, signieren); Benutzer mit der Berechtigung `PdfTools.Use` melden sich am Auth-Server an und können ein PDF aus der Dateiansicht der App in diesen Werkzeugen öffnen. Die Karte nennt die Grenzen: keine Anmeldung pro Benutzer in Stirling, etwa 2 GB Speicher ([PDF-Werkzeuge](../hosting/stirling-pdf.md)).
- **AspireUI** (standardmäßig aus): eine Web-Oberfläche im AppHost, mit der du weitere Apps und Stacks neben der App hostest und ausprobierst; sie erscheinen auf der Admin-Seite *Dienste* ([AspireUI](../hosting/aspire.md#aspireui-in-einer-generierten-app)).

Darunter folgen die übrigen Gruppen (*Allgemein*, *Module*, *Code*, *Werkzeuge*) mit allen weiteren Optionen von `coworkee options`: Beschreibung, Vor- und Nachteile, wann sie passt, das Paket und der Schalter von `coworkee new`. *Allgemein* enthält auch den [AirWorks-Client](../web/airworks.md) (seine Karte verlinkt die AirWorks-Dokumentation), den Farbmodus und die Selbstregistrierung; unter *Werkzeuge* gibt es einen GitHub-Actions-Workflow und einen Dev-Container.

Jede Karte hat ein Symbol. Bringt die Option ein Produkt mit, ist es dessen Logo auf seiner Markenfarbe: PostgreSQL, SQL Server, SQLite, Redis, Grafana, SigNoz, Keycloak, Elasticsearch, OpenSearch, Meilisearch, Kibana, RabbitMQ, n8n, LiveKit (Anrufe), Elsa, Azure, Git, GitHub, GitHub Actions und die installierbare App (PWA). WebDataStudio, AspireUI, AirWorks und Midway zeigen ihr App-Icon in Farbe.

Viele Karten haben außerdem eine Schaltfläche, die die Webseite des Werkzeugs oder Produkts öffnet: AirWorks, AspireUI, WebDataStudio, Grafana, Keycloak, Redis, Elasticsearch, Elsa, Kibana, Open WebUI, GitHub Actions und der Dev-Container. Bei Datenbank, Event-Bus, Blob-Speicher und DTO-Mapping öffnet sie die Seite des Produkts, das du gewählt hast (PostgreSQL, SQL Server, SQLite, RabbitMQ, Azure Blob Storage, Mapperly). `coworkee options` gibt dieselben Links aus.

Manche Optionen ergeben nur zusammen mit einer anderen Sinn. Sie bleiben sichtbar, aber deaktiviert, bis die andere Option an ist (den Grund nennt der Tooltip), und fehlen so lange in der Spezifikation. Schaltest du die andere Option aus und wieder ein, ist deine Auswahl noch da. Von einer anderen Option hängen ab:

- *AirWorks-Pakete* (`bundled` oder `npm`) und *AirWorks-App-Starter* vom *AirWorks-Client*
- *Elsa-Workflows* von *Workflows und Genehmigungen* und der *Workflow-Designer* von *Elsa-Workflows*
- *Kibana* (direkt nach *Suche*) und die *Suchmaschine* (Elasticsearch, OpenSearch oder Meilisearch) von *Suche*
- *Redis Commander* und *RedisInsight* von Redis
- *Open WebUI* vom Anbieter Ollama
- *Datenbank-Backups* von PostgreSQL oder SQL Server
- das Medium der Anmeldung von den Layouts Split, Slide, Poster und Stack oder dem Ladebildschirm *SignInMedia*, und die Medienseite von Split, Slide, Spotlight und Poster

Das Panel rechts zeigt, was die Solution enthalten wird: die Projekte, die Coworkee-Pakete und die Container des Aspire-AppHosts (PostgreSQL oder SQL Server, Redis, Mailpit, Elasticsearch, OpenSearch oder Meilisearch, RabbitMQ, Azurite, Keycloak, Ollama, Open WebUI, LibreTranslate, Grafana mit Prometheus, Loki, Tempo, Collector und bei Postgres `postgres_exporter`, WebDataStudio, Kibana, Redis Commander und RedisInsight je mit oauth2-proxy, AspireUI).

![Architektur](../assets/screenshots/studio-architecture-light-de.webp)

### Sprachen

Die Sprachen der App stehen in einem Raster, das du nach Code, eigenem oder englischem Namen durchsuchen kannst. 23 Sprachen liefert Coworkee mit (Englisch und Deutsch sind von Anfang an aktiv); jede andere wird beim ersten Start der App [maschinell übersetzt](../modules/localization.md#maschinelle-ubersetzung).

Unter dem Raster wählst du die Standardsprache (eine der gewählten), die Ausgangssprache der Übersetzungen und den Übersetzungsdienst. Zu jedem Dienst gibt es eine Karte, auf der steht, was er kostet, wohin die Texte gehen und was er braucht. LibreTranslate ist kostenlos, braucht kein Konto und läuft als Container des AppHosts. DeepL, Azure und Google nehmen ihren Schlüssel aus den User Secrets (`Parameters:translation-key`), KI nutzt das Modell des Assistenten.

![Sprachen](../assets/screenshots/studio-languages-light-de.webp)

### Entities

Hier legst du Feature-Module mit ihren Entities an. Eine Entity hat einen Namen, einen Plural, den Schalter für Client-Entities, das DTO-Mapping und ein Raster mit Eigenschaften (Name, Typ, Pflicht, maximale Länge).

Das Zahnrad einer Eigenschaft öffnet die übrigen Einstellungen: Beschriftung, Standardwert, Suchfeld, eindeutig, Anzeigetext und Facette, bei Decimal und Money auch Stellen und Nachkommastellen. Bei einem Enum gibst du dessen Namen an, bei einer Referenz das Ziel (`Modul.Entity`, der Designer schlägt sie vor), den angezeigten Text, das Löschverhalten und die Sammlung am Ziel. Die Wertelisten stehen unter den Modulen bei **Enums**.

Probleme erscheinen direkt am Modul, an der Entity, der Eigenschaft oder dem Enum. Das Panel rechts zeigt, was die CLI für die gewählte Entity erzeugt: Route der Seite, Route der API, Namen der Berechtigungen und Dateien. **Beispiel** fügt ein Sales-Modul mit Kunden und Aufträgen hinzu, mit einer Referenz dazwischen und einem Enum für den Auftragsstatus.

Die Karte **Workflow** gibt einer Entity einen Ablauf ([Workflows in einer Spezifikation](cli.md#workflows)). Du legst den Zustand einer neuen Zeile fest, auf Wunsch eine Text-Eigenschaft, in die der Zustand zusätzlich geschrieben wird, und die Übergänge (Name, aus welchen Zuständen, in welchen Zustand, Berechtigung, Kommentar). Für jeden Zustand bestimmst du die Farbe und bei Bedarf eine `dateTime`-Eigenschaft, die beim Eintritt den Zeitstempel bekommt, eine Rolle, die benachrichtigt wird, und eine Genehmigung (entscheidende Rollen, die Zustände nach Genehmigung und Ablehnung, Frist und Erinnerung in Tagen, nicht durch die anfragende Person). Die erzeugte Liste bekommt eine Statusspalte mit den Aktionen.

![Entities](../assets/screenshots/studio-entities-light-de.webp)

**Diagramm** zeigt dieselben Entities als Kästen mit ihren Eigenschaften. Referenzen sind Linien von der Eigenschaft zum Ziel, mit `*` auf der referenzierenden Seite und `1` (Pflicht) oder `0..1` (optional, gestrichelt) am Ziel. Einen Kasten verschiebst du durch Ziehen. Um eine Referenz anzulegen, ziehst du den Punkt am Kopf eines Kastens auf einen anderen; ein kleiner Dialog fragt nach Name, Pflicht und Löschverhalten. Ziehst du am Hintergrund, verschiebt sich die Ansicht, mit dem Mausrad zoomst du. Ein Klick auf einen Kasten öffnet die Entity im Editor neben dem Diagramm. **Automatisch anordnen** ordnet referenzierte Entities über denen an, die auf sie verweisen, **Als PNG exportieren** speichert das ganze Diagramm als Bild. Die Positionen stehen in der Spezifikation (`layout` einer Entity) und ändern nichts am erzeugten Code.

![Entity-Diagramm](../assets/screenshots/studio-entities-diagram-light-de.webp)

**Entities importieren…** liest eine Datenbank (Connection-String oder SQLite-Datei), ein OpenAPI-Dokument (Datei oder Adresse) oder eine CSV-Datei, mit demselben Importer wie [`coworkee entity import`](cli.md#entities-importieren). Die Vorschau zeigt die Entities, Enums und alles, was ausgelassen wurde; **Zur Spezifikation hinzufügen** legt sie in ein Modul gleichen Namens oder in ein neues.

![Entities importieren](../assets/screenshots/studio-entities-import-light-de.webp)

### Benutzer & Rollen

Hier legst du die Benutzer und Rollen für die Entwicklung fest, die der Seed in der App anlegt. Ein Benutzer hat eine E-Mail, einen Anzeigenamen (ohne Angabe aus der E-Mail gebildet), ein optionales Passwort (wird erzeugt, wenn das Feld leer bleibt), einen Schalter für Administratoren und Kästchen für die Rollen. Der Administrator `admin@<name>.local` ist immer dabei. Eine Rolle hat einen Namen, eine Beschreibung und Kästchen für die Berechtigungen, die es in der App geben wird: die der gewählten Module, der Beispiele und deiner Entities. Mit Keycloak bekommt der Realm dieselben Benutzer mit denselben Passwörtern.

![Benutzer & Rollen](../assets/screenshots/studio-users-light-de.webp)

### Prüfen

Diese Seite zeigt die Zusammenfassung (mit Datenbank, KI-Anbieter, Redis, den Containern, Farbmodus, Selbstregistrierung und Werkzeugen), das Ergebnis der Prüfung durch die CLI, die Spezifikation als JSON zum Kopieren oder Speichern und die passenden Befehlszeilen.

Die Spezifikation nennt jedes Bibliotheksmodul unter `options` mit `true` oder `false`; sind alle Module an, siehst du also auch alle. (Eine von Hand geschriebene nennt nur, was von den Standardwerten abweicht.) Deine eigenen Module und Entities stehen unter `modules`, und die Zeile *Module* der Zusammenfassung nennt die eingeschalteten.

Es gibt zwei Befehlszeilen: `coworkee new --spec` mit allem und `coworkee new` mit Schaltern für dieselbe App ohne Entities. Logo und Medien aus anderen Ordnern werden beim Speichern neben die Spezifikation kopiert, denn die CLI liest die Dateien einer Spezifikation nur aus deren Ordner.

![Prüfen](../assets/screenshots/studio-review-light-de.webp)

### Anlegen

Das Studio schreibt die Spezifikation, ruft `coworkee spec validate` und `coworkee new --spec` auf und zeigt jeden Schritt der CLI, sobald er beginnt, auf Wunsch mit der ganzen Ausgabe. Ausgabeordner, Logo und Medien übergibt es auf der Befehlszeile. Danach listet die Karte **Anmelden** alle Benutzer mit Passwort und Rollen auf, hat Schaltflächen zum Kopieren und sagt dir, ob die Benutzer auch in Keycloak gelten (sie stehen auch in der `LOGIN.md` der Solution). Von dort aus öffnest du den Ordner, auch in VS Code, Rider oder Visual Studio, startest die App oder deployst sie.

Ab jetzt bearbeitet der Assistent diese App. Geh auf eine beliebige Seite zurück und ändere etwas, dann bietet die letzte Seite **Änderungen anzeigen** an, statt die App neu anzulegen (siehe [Bestehende App öffnen](#bestehende-app-offnen)). Eine neue App braucht einen freien Ordner. Gibt es schon einen Ordner mit diesem Namen, in dem Dateien liegen, sagt dir *Grundlagen* das; liegt dort eine App, öffnest du sie mit **Diese App öffnen, um sie zu ändern**.

![Anlegen](../assets/screenshots/studio-generate-light-de.webp)

**App starten** führt `dotnet run --project <AppHost>` im Studio aus. Die Karte zeigt, ob der AppHost startet, läuft oder gescheitert ist, und im letzten Fall die Zeile, die den Grund nennt (ein belegter Port, ein Build-Fehler). Sobald er läuft, verlinkt sie das Aspire-Dashboard (die Anmeldeadresse mit Token, aus der Ausgabe gelesen) sowie Web-App, API und Auth-Server (mit den Adressen aus ihren Launch Settings). Solange die App noch nicht eingerichtet ist, zeigt sie wie *Meine Apps* das [Setup-Token](../security/authentication.md#setup-assistent-oder-seed) mit einer Schaltfläche zum Kopieren. Ein Klick zeigt die Ausgabe des AppHosts. **Stoppen** beendet den AppHost und alles, was er gestartet hat, ebenso das Schließen des Studios.

![Laufende App](../assets/screenshots/studio-run-light-de.webp)

**Deployen** ist der optionale letzte Schritt: Wähle ein Ziel (`compose`, `azure` oder `k8s`), und das Studio startet `coworkee deploy` im Ordner der App. Du siehst die Ausgabe live und am Ende die Adressen der Dienste und Tools und die Anmeldedaten des Administrators. Dabei entstehen nur die Deployment-Dateien; für ein Deployment nach Azure mit Anmeldung und Ressourcengruppe nimm **Deployen …** in der Übersicht der App (siehe [Deployen](#deployen)). Siehe [Deployment](../hosting/deployment.md).

**GitHub-Deploy-Workflow …** auf der Deploy-Karte zeigt die Einstellungen des Deploy-Workflows der App (Präfix der Ressourcengruppen, Azure-Region, Branches, mit dem Branch löschen) aus `.coworkee/app.json` und schreibt `.github/workflows/deploy-azure.yml` mit `coworkee deploy azure --github`. Wurde die Datei von Hand geändert, fragt das Studio, ob es deine Änderungen überschreiben oder deine Datei behalten soll. Eine neue App bekommt den Workflow über die Option *Deploy-Workflow* in der Gruppe *Werkzeuge*. Siehe [Jeden Branch mit GitHub Actions deployen](../hosting/deployment.md#jeden-branch-mit-github-actions-deployen).

![GitHub-Deploy-Workflow](../assets/screenshots/studio-deploy-workflow-light-de.webp)

### Bestehende App öffnen

*Bestehende App öffnen* auf der Willkommensseite nimmt den Ordner einer mit Coworkee angelegten App (oder einen Ordner darin). Eine App unter *Zuletzt geöffnet* und **Übersicht und Deployments** in *Meine Apps* öffnen sich genauso, und eine hier geöffnete App kommt zu *Meine Apps* dazu. Durch das Öffnen ändert sich an der App nichts, und der Assistent bleibt, wie er war. Die Übersicht zeigt:

- Name, Ordner und die Optionen, die vom Template abweichen; **Aktualisieren** liest alles neu
- **Auf diesem Rechner**: ob die App läuft, **Starten** und **Stoppen** (wie in *Meine Apps*), die Links zum Dashboard und zur App und das Setup-Token, solange die App nicht eingerichtet ist
- **Deployments**: jeder Eintrag in `.coworkee/deployments/*.json` im Ordner der App mit Ziel, Ressourcengruppe, Region, Azure-Konto, Zeitpunkt des letzten Deployments und den öffentlichen Adressen als Links, zuerst das **Aspire-Dashboard**, falls das Deployment eines hat. **Aktualisieren** deployt erneut, **Deployen …** beginnt ein neues (siehe [Deployen](#deployen))
- Links, die Ordner, Solution oder VS Code öffnen
- **Im Assistenten bearbeiten** für Änderungen an der App

![Übersicht einer App mit einem Deployment](../assets/screenshots/studio-overview-light-de.webp)

**Im Assistenten bearbeiten** (in *Meine Apps* auch **Im Studio bearbeiten**) öffnet den Assistenten auf *Prüfen* mit dem aktuellen Stand der App. Er kommt aus `.coworkee/app.json` oder, bei älteren Apps, aus den Optionen, die sich an ihren Dateien ablesen lassen. Schalte Module und Optionen ein, ergänze Sprachen, Module und Entities und wähle dann **Änderungen anzeigen**. Das Studio ruft `coworkee add --spec ... --dry-run` im Ordner der App auf und zeigt den Plan (Optionen, Dateien zum Hinzufügen, Aktualisieren, Zusammenführen oder Löschen, Konflikte, zu erzeugende Module und Entities). **Änderungen übernehmen** führt ihn wirklich aus, mit derselben Live-Ausgabe wie *Anlegen*; Dateien, deren Änderungen sich nicht zusammenführen ließen, stehen danach als `.rej`-Dateien in der Liste, siehe [Eine bestehende App ändern](cli.md#eine-bestehende-app-andern).

Während der Assistent eine App bearbeitet, steht auf der Seite *Prüfen* unter **Änderungen an der App**, was sich gegenüber der geöffneten App unterscheidet (jede Option mit altem und neuem Wert, neue Entities), und der Befehl, der im Ordner der App dasselbe tut.

Einiges bleibt, wie es ist: Name und Ordner (der Name ist das Präfix aller Projekte und Namespaces) und die Entities, die die App schon hat. *Benutzer & Rollen* steht nur zur Ansicht da, denn die App hat sie schon angelegt; ändere sie in der App oder in ihrer `DemoSeed.cs`. Neue Module und Entities werden erzeugt, und ein neues Logo oder Anmeldemedium wird in den Web-Client der App kopiert.

Ist die `.coworkee/app.json` der App veraltet, weil Optionen von Hand eingebaut wurden, haben die Pakete der App Vorrang: Zeigen sie bei einer Option etwas anderes, gilt der Wert der Pakete, und *Prüfen* nennt diese Optionen.

Ist die CLI nicht installiert, bietet das Studio an, `dotnet tool install -g Coworkee.Cli` auszuführen oder eine lokale CLI zu verwenden (`coworkee.exe` oder `Coworkee.Cli.dll`).

### Deployen

**Deployen …** in der Übersicht einer App deployt sie in vier Schritten nach Azure Container Apps; vor dem letzten wird nichts angelegt.

1. **Bei Azure anmelden.** Das Studio prüft, ob die [Azure CLI](https://learn.microsoft.com/cli/azure/install-azure-cli) installiert ist (sonst verlinkt es die Installation) und angemeldet ist. Wie `coworkee deploy` fragt es nach einem Token (`az account get-access-token`), denn `az account show` antwortet auch aus einem abgelaufenen Cache. **Anmelden** ruft `az login` auf, das den Browser öffnet, und prüft danach erneut. Klappt `az account show`, kommt aber kein Token (*Can't find token from MSAL cache*), hat sich die Azure CLI über den Windows-Broker angemeldet. Das Studio zeigt dann die Lösung, `az config set core.enable_broker_on_windows=false` und `az login`; **Beides ausführen und anmelden** erledigt das für dich.
   Der Schalter **Eigene Azure-Anmeldung für diese App** (standardmäßig aus) gibt der App eine eigene Anmeldung, etwa das Konto eines Kunden neben deinem eigenen, siehe [Eigene Anmeldung pro App](#eigene-anmeldung-pro-app).
2. **Abonnement.** In der Azure CLI können mehrere Konten gleichzeitig angemeldet sein. Das Studio listet die Abonnements aller Konten auf (`az account list --all`, ohne die deaktivierten), gruppiert nach Konto und Mandant; das Standardabonnement ist vorausgewählt. Mit dem Abonnement wechselt auch das angezeigte Konto. **Mit einem anderen Konto anmelden** ruft `az login` auf und lädt die Liste neu; die schon angemeldeten Konten bleiben angemeldet. Für einen Mandanten, in dem dein Konto Gast ist, trägst du vorher seine Id oder Domain (`contoso.onmicrosoft.com`) unter *Mandant* ein: die Anmeldung ruft dann `az login --tenant <mandant>` auf.
3. **Wohin.** Für die Ressourcengruppe gibst du einen neuen Namen ein (sie wird angelegt) oder wählst eine deiner Gruppen (`az group list`), die auch ihre Region mitbringt. Dann folgen die Region (germanywestcentral, westeurope, northeurope, swedencentral, … eastus), der Deployment-Name (der Name der Ressourcengruppe, solange du ihn nicht änderst) und die E-Mail des Administrators (vorbelegt mit dem angemeldeten Konto). Zum Schluss kommen die Tools des AppHosts. Ein eingeschaltetes Tool wird mit deployt, wenn die App es nutzt; schaltest du es aus, wird `--without` übergeben. Mailpit (ein Test-Mailserver) wird nur deployt, wenn du es einschaltest (`--with mailpit`).
4. **Zusammenfassung.** Hier steht alles, was du gewählt hast, und der Satz *Alles wird nur in der Ressourcengruppe X angelegt*. **Deployen** führt

```bash
coworkee deploy azure --apply --yes --resource-group <rg> --location <region> --subscription <id> --name <name> [--own-azure-sign-in] [--admin-email <email>] [--without <tool>] [--with mailpit]
```

im Ordner der App aus und zeigt die Ausgabe live, wie bei *Anlegen*. Die CLI stellt keine Fragen (sie bekommt keine Eingabe). Sie baut, pusht und deployt, was einige Minuten dauert, und startet den Migrations-Job. Dann schreibt sie den Eintrag `.coworkee/deployments/<name>.json` mit Ziel, Abonnement, Mandant, Ressourcengruppe, Region, Konto, Zeitpunkt, den öffentlichen Adressen der Container-Apps und den Tool-Schaltern.

Hat alles geklappt, zeigt das Studio die Adressen als Links und sagt dir, wo das Passwort des Administrators steht: in `.coworkee/deployments/<name>.secrets.json`, das die CLI aus git heraushält. Das Passwort selbst zeigt das Studio nie. In der Übersicht steht das Deployment jetzt in der Liste.

![Deploy-Assistent, Zusammenfassung](../assets/screenshots/studio-deploy-light-de.webp)

**Aktualisieren** bei einem Deployment öffnet denselben Assistenten mit den Werten seines Eintrags (Abonnement, Ressourcengruppe, Region, Name, Tools, eigene Anmeldung). Nach der Anmeldeprüfung geht er direkt zur Zusammenfassung, und das Abonnement des Eintrags ist schon gewählt; sehen es mehrere Konten, gilt das, mit dem deployt wurde. Mit **Zurück** kommst du zu den Schritten davor, falls du vorher etwas ändern willst. **Deployen** führt denselben Befehl erneut aus, und die aufbewahrten Parameter (Administrator, Passwörter, Zertifikate) bleiben, wie sie waren.

Sieht keines der angemeldeten Konten das Abonnement mehr, sagt dir das Studio das beim Abonnement-Schritt und trägt den Mandanten des Eintrags unter *Mandant* ein, damit **Mit einem anderen Konto anmelden** dort anmeldet. Was die CLI deployt, steht unter [Deployment](../hosting/deployment.md).

#### Eigene Anmeldung pro App

Die Azure CLI legt ihre Anmeldung und ihre Einstellungen in einem Ordner ab, `~/.azure`, solange die Umgebungsvariable `AZURE_CONFIG_DIR` nicht woandershin zeigt. Ist **Eigene Azure-Anmeldung für diese App** eingeschaltet, nutzt das Studio für die App einen eigenen Ordner in deinem Benutzerprofil, `~/.coworkee/azure/<Ordnername der App>-<Hash des App-Pfads>`, und zeigt, wo er liegt. Auf diesen Ordner setzt es `AZURE_CONFIG_DIR` für jeden `az`-Aufruf des Assistenten und für den Prozess `coworkee deploy`; über die CLI bekommen ihn auch der AppHost und sein Azure-CLI-Credential. **Anmelden** meldet dann nur in diesem Ordner an, die globale Anmeldung der Azure CLI bleibt, wie sie ist.

Der Ordner enthält Tokens. Er liegt nie im Repository, und weder das Studio noch die CLI schreiben ihn in ein Log. Der Deployment-Eintrag merkt sich nur, dass die App ihre eigene Anmeldung nutzt (`"ownAzureSignIn": true`), damit ein Update, aus dem Studio oder mit `coworkee deploy azure --apply --name <name>`, wieder denselben Ordner nutzt. Schaltest du sie für ein Update aus, übergibt das Studio `--own-azure-sign-in false`.

## Erweiterungen

**Erweiterungen** in der Titelleiste listet auf diesem Rechner jede Visual-Studio-Installation (2022 ab 17.14) und jede installierte Rider-Version auf, mit der installierten Version der [IDE-Erweiterung](ide-extensions.md) und der neuesten aus den `ide-v*`-Releases auf GitHub. **Installieren**, **Aktualisieren** und **Entfernen** gelten jeweils für eine IDE: für Visual Studio über `VSIXInstaller`, für Rider, indem das Release-Zip in den Plugin-Ordner genau dieser Rider-Version entpackt wird (Downloads werden gegen die Prüfsummen des Releases geprüft). Die IDE muss dafür geschlossen sein; die Karte weist dich darauf hin und macht weiter, sobald das der Fall ist.

![Erweiterungen](../assets/screenshots/studio-extensions-light-de.webp)

## KI-Assistent

Der Roboter in der Titelleiste öffnet den KI-Assistenten neben der Seite. Das ist ein Chat mit einem KI-Programmierwerkzeug, das auf diesem Rechner installiert ist (Claude Code, OpenAI Codex CLI oder Gemini CLI) und mit `coworkee mcp` verbunden wird. Ist nur eines installiert, wird es direkt genutzt; bei mehreren wählst du eines aus einer Liste. Es läuft über dein eigenes Konto und Kontingent, darauf weist auch das Panel hin. Die Antwort erscheint nach und nach, darüber die Tool-Aufrufe. **Abbrechen** beendet den Lauf, **+** beginnt eine neue Unterhaltung, Strg+Enter sendet.

- Ist eine App geöffnet (ihre Übersicht oder der Assistent, der sie bearbeitet), arbeitet das Werkzeug im Ordner der App. Hat der Lauf Dateien der App geändert, liest das Studio sie neu ein, um die aktuellen Module und Optionen zu zeigen. Hast du im Assistenten Änderungen, die noch nicht übernommen sind, fragt es vorher.
- Beim Entwurf einer neuen App bekommt das Werkzeug die aktuelle Spezifikation und antwortet mit einer geänderten, die der Assistent übernimmt.

**Darf die App ändern** ist standardmäßig aus: Das Werkzeug liest dann nur Dateien und ruft die Coworkee-Tools auf, die nichts ändern (`coworkee mcp --read-only`); beim Entwurf einer neuen App bleibt der Schalter aus. Siehe [KI-Assistent](assistant.md).

![KI-Assistent](../assets/screenshots/studio-assistant-light-de.webp)

Ist kein Werkzeug installiert, verlinkt das Panel die Installer, und **Erneut suchen** sucht noch einmal:

![Das Assistenten-Panel ohne installiertes Werkzeug](../assets/screenshots/studio-assistant-none-light-de.webp)

## Hilfe und der MCP-Server

Die Hilfe (`F1` oder das Fragezeichen) erklärt den Assistenten, die Befehle der CLI und den [MCP-Server](mcp.md): was `coworkee mcp` ist, seine Tools und wie du ihn in Claude Code, Claude Desktop und VS Code registrierst, mit Schaltflächen zum Kopieren.

![Hilfe mit dem MCP-Server](../assets/screenshots/studio-help-light-de.webp)

## Sprache und Updates

Das Sprachkürzel in der Titelleiste (`EN`, `DE`, `FR`, ...) öffnet ein Menü mit der Sprache des Systems und den acht Sprachen des Studios: Englisch, Deutsch, Französisch, Spanisch, Italienisch, Niederländisch, Polnisch und Portugiesisch. Die aktuelle ist abgehakt. Deine Auswahl gilt sofort und wird in den Einstellungen gespeichert.

Gibt es auf nuget.org ein neueres Coworkee Studio, zeigt die Titelleiste **Update verfügbar: x.y.z** (Vorabversionen nur, wenn das laufende Studio selbst eine ist). Ein Klick speichert eine geöffnete Spezifikation, schließt das Studio, führt `dotnet tool update -g Coworkee.Cli` und `dotnet tool update -g Coworkee.Studio` auf diese Version aus und startet das Studio mit der Spezifikation neu. Unter Windows läuft das Update in einem eigenen Fenster, weil ein laufendes Tool seine Dateien nicht ersetzen kann. Auf der Kommandozeile erledigst du dasselbe mit [`coworkee self-update`](cli.md#weitere-befehle).

## Einstellungen

Die Einstellungen findest du in der Hilfe:

- Sprache (die des Systems oder eine der acht) und Farbmodus
- weniger Bewegung (einfaches Überblenden statt des animierten Startbildschirms)
- die CLI, die das Studio verwendet (leer für das globale Tool, sonst eine Programmdatei oder `Coworkee.Cli.dll`)
- eine Quelle für das Template (`.nupkg` oder Ordner, als `--template-source` übergeben)
- ein lokaler Paket-Feed, den der Restore der neuen App neben nuget.org nutzt

Sie liegen pro Benutzer im Anwendungsdatenordner in `Coworkee/Studio/settings.json`, zusammen mit den zuletzt geöffneten Spezifikationen und der Liste *Meine Apps* mit ihren Ordnern.
