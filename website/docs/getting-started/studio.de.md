# Coworkee Studio

Coworkee Studio ist der Desktop-Assistent der [Kommandozeile](cli.md). Er führt Seite für Seite durch eine neue App, erklärt, was jede Entscheidung bringt und kostet, zeigt Logo, Theme und Anmeldedesign als Vorschau, nimmt deine Entities auf und lässt die CLI die Solution anlegen. Bestehende Apps öffnen sich mit einer Übersicht, in der du sie startest und [nach Azure deployst](#deployen). Er läuft unter Windows, macOS und Linux und spricht acht Sprachen.

![Coworkee Studio](../assets/screenshots/studio-architecture-light-de.webp)

## Installieren und starten

```bash
dotnet tool install -g Coworkee.Cli
coworkee ui
```

Mehr braucht es nicht: `coworkee ui` installiert das Studio (globales Tool `Coworkee.Studio`, Befehl `coworkee-ui`) in der Version der CLI, wenn es fehlt, aktualisiert es, wenn es älter ist, und startet es. Weitere Argumente gehen an das Studio:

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

Das Fenster öffnet sich sofort mit einem Startbildschirm: Das Coworkee-Logo setzt sich zusammen, darunter stehen die Version und was gerade lädt, während das Studio deine Apps liest und seine Seiten aufbaut. Ist es bereit, fliegt das Logo in die Titelleiste, nimmt dort den Platz ihres Logos ein und der Startbildschirm geht in das Studio über. Ein Klick oder `Esc` überspringt die Animation; **Weniger Bewegung** in den Einstellungen (siehe [Einstellungen](#einstellungen)) ersetzt sie durch ein einfaches Einblenden. Kann das Studio nicht starten, zeigt der Startbildschirm den Grund und einen Knopf **Schließen**.

## Die Seiten

Das Panel links zeigt, wo du bist; jede Seite, die du schon gesehen hast, ist einen Klick entfernt. `Alt+→` und `Alt+←` blättern vor und zurück, `Strg+N` beginnt eine neue App, `Strg+O` und `Strg+S` öffnen und speichern eine Spezifikation, `F1` öffnet die Hilfe. Das Abzeichen oben zeigt, ob die Spezifikation gültig ist; Probleme erscheinen auf der Seite, zu der sie gehören.

### Willkommen

Eine neue App beginnen, eine Spezifikation öffnen (`.json` aus der CLI, dem [MCP-Server](mcp.md) oder einer früheren Sitzung), eine bestehende App öffnen oder eine der zuletzt geöffneten Spezifikationen und Apps wählen. Eine Spezifikation öffnet sich im Assistenten, eine App in ihrer Übersicht, wo du sie startest, siehst, wohin sie deployt ist, und sie deployst (siehe [Bestehende App öffnen](#bestehende-app-offnen)). Darunter: **Mit einer Vorlage starten** und **Meine Apps**.

![Willkommen](../assets/screenshots/studio-welcome-light-de.webp)

#### Mit einer Vorlage starten

Die [Startvorlagen](gallery.md) (ERP, HR-Selfservice, Reparaturwerkstatt, Recruiting, CRM, Helpdesk, Asset-Portal, kleiner Shop, Events, Anträge mit Freigabe, jede mit ihren Abläufen) als Karten mit Suchfeld und Tag-Filter. Ein Klick füllt jede Seite des Assistenten mit dieser Spezifikation und öffnet *Grundlagen*; ab da ist es deine App, benenn sie um und ändere, was du willst.

![Mit einer Vorlage starten](../assets/screenshots/studio-gallery-light-de.webp)

#### Meine Apps

Jede App, die das Studio angelegt hat, landet in dieser Liste, mit Ordner, Datum und den Optionen, die von der Vorlage abweichen. Über **Ordner hinzufügen** sagst du dem Studio, wo deine Apps liegen; es sucht dort bis zu drei Ebenen tief nach `.coworkee/app.json` (schreibt die CLI) oder einer Solution mit `*.AppHost`-Projekt. So tauchen auch Apps auf, die mit `coworkee new` entstanden sind.

Zu jeder App siehst du, ob sie läuft. Das Studio schaut nach dem Prozess des AppHosts (`Shop.AppHost`), eine App aus Visual Studio oder `coworkee run` zählt also mit, und es warnt, wenn ein anderes Programm den Dashboard-Port belegt. **Starten** und **Stoppen** nutzen denselben Runner wie die Seite *Anlegen*. Solange sie läuft, öffnen die Links das Aspire-Dashboard (mit Login-Token, wenn das Studio sie gestartet hat), Web-App und API sowie Grafana und WebDataStudio. Die beiden bekommen ihre Ports erst beim Start von Aspire, ihre Links führen deshalb ins Dashboard, wo die Adresse bei der Ressource steht. Darunter stehen die letzte Zeile der Ausgabe und Links: **Übersicht und Deployments** öffnet die Übersicht der App (siehe [Bestehende App öffnen](#bestehende-app-offnen)), **Im Studio bearbeiten** öffnet sie im Assistenten, dann Ordner, Solution und VS Code.

### Grundlagen

Der Name wird Präfix jedes Projekts und Namespaces (`Shop.Api`, `Shop.Web`) und wird deshalb wie in der CLI geprüft: ein Buchstabe, dann Buchstaben oder Ziffern. Den Titel lesen die Benutzer im Browser, in der App-Leiste, auf den Anmeldeseiten und im Aspire-Dashboard. Der Speicherort ist der Ordner, in dem der Ordner der App angelegt wird. Die Karte *Versionsverwaltung* führt `git init` im neuen Ordner aus (`--git`) und nimmt das GitHub-Repository als `owner/repo` (`--repository`), womit die README ein [QuickRun](https://quickrun.org)-Badge bekommt; ein Repository, das nicht `owner/repo` ist, wird direkt unter dem Feld gemeldet.

![Grundlagen](../assets/screenshots/studio-basics-light-de.webp)

### Branding

Logo, die einundzwanzig [eingebauten Themes](../modules/theming.md) als Karten in hell und dunkel und Markenfarben mit Farbwähler. Die Live-Vorschau zeichnet die Oberfläche der App (App-Leiste, Navigation, Karten, Schaltflächen) in Farben, Schrift und Eckenradius des Themes, hell und dunkel nebeneinander. Mit Markenfarben bekommt die App ein eigenes Theme, benannt wie der Titel und basierend auf dem gewählten.

![Branding](../assets/screenshots/studio-branding-light-de.webp)

### Anmeldung

Sieben Layouts, gezeichnet als kleine animierte Skizzen der echten [Anmeldeseiten](../security/sign-in-pages.md) in den Farben des gewählten Themes: `Card` (Karte), `Split`, `Slide`, `Spotlight` (der Hintergrund füllt die Seite, das Formular schwebt in einem hohen Panel an einer Seite), `Poster` (große Schrift auf der einen Seite, ein ruhiges Formular mit unterstrichenen Feldern auf der anderen), `Stack` (Stapel: die Formularkarte vor zwei geneigten Karten) und `Minimal` (ein großes Logo und das Formular direkt auf dem Hintergrund). Darunter zeigt die Karte *Hintergründe* den einen oder die zwei Hintergründe des Layouts unter dem Namen, den das Layout ihnen gibt (*Seitenhintergrund*, *Formularseite*, *Medienseite*, *Panel*, *Poster*, *Karten dahinter*). Jeder ist der des Themes, ein Bild oder Video (eine lokale Datei oder eine http(s)-Adresse), eine Farbe oder ein Verlauf. Die Verlaufssteuerung zeigt die Farbstopps auf einem Balken: ein Klick fügt einen Stopp in der Farbe hinzu, die der Verlauf dort hat, ein Griff zieht seinen Stopp, die Zeile darunter setzt die Farbe (Farbwähler oder Text: `#rrggbb`, `#rrggbbaa`, `rgb()`, `hsl()` oder eine Theme-Farbe wie `primary`), die Position oder entfernt ihn (zwei bis acht Stopps); daneben die Art (linear, radial, konisch), der Winkel und *Animiert* sowie ein Muster des Verlaufs, wie die Seite ihn zeichnet. Die Karte *Aussehen* hat nur, was das Layout bietet: die Seite, die Oberfläche (`Solid` oder `Glass`, bei Card und Spotlight), *Aurora* (treibende Farbfelder), das Abdunkeln des Hintergrundbilds, die Neigung der Karten dahinter (Stack) und die Logogröße (Minimal), dann den Hintergrund des [Ladebildschirms](../modules/theming.md#ladebildschirm) (`Animated`, `SignInMedia` oder `Plain`). Alle Skizzen und die große Vorschau folgen Hintergründen und Aussehen. Eine Spezifikation mit den alten Layouts `Glass` oder `Aurora` öffnet als `Card` mit Glasoberfläche oder Aurora-Animation.

![Anmeldung](../assets/screenshots/studio-signin-light-de.webp)

### Architektur

Eine kompakte Reihe von Vorlagen für den App-Typ setzt Module und Infrastruktur, jede mit ihrem Kompromiss im Tooltip:

| Vorlage | Datenbank | KI-Anbieter | Redis | Für |
|---|---|---|---|---|
| Minimal | Postgres | (kein Assistent) | aus | Die Oberfläche, eine Instanz; Module kommen später |
| Business-App | Postgres | (kein Assistent) | an | Audit-Log, Dateien, Backups, Client-Entities, CI |
| Teamarbeit | Postgres | Anthropic | an | Chat, Kommentare und der Assistent über Instanzen hinweg |
| SaaS-Plattform | Postgres | Azure OpenAI | an | Mandanten, Editionen, Keycloak, RabbitMQ, Azure Blob |
| Lokale Demo | SQLite | Ollama | aus | Offline auf einem Rechner ohne Schlüssel; nur ein Schreiber gleichzeitig, keine Backups |
| Alles | Postgres | Ollama | an | Jedes Modul und jeder Container |

Unter den Vorlagen grenzt ein Filterfeld die Seite auf die Optionen ein, deren Texte das Eingegebene enthalten: Titel, Schalter (`--chat`), Paket, Beschreibung, wann sie passt, Vor- und Nachteile und die Auswahlen (`SQLite` findet die Datenbank, `OpenRouter` den KI-Assistenten). Die Treffer sind in den Karten markiert, eine Gruppe ohne Treffer wird ausgeblendet. **Karten** und **Liste**, auf der Zeile der ersten Gruppe unter dem KI-Assistenten (sie ändern nur die Gruppen), wechseln zwischen den Karten und einer Liste mit einer Zeile pro Option: Logo, Name, Schalter und Paket, die Beschreibung in zwei Zeilen (ganz im Tooltip), die Auswahlen und der Schalter. Das Studio merkt sich die gewählte Ansicht.

![Optionen filtern](../assets/screenshots/studio-architecture-filter-light-de.webp)

![Die Optionen als Liste](../assets/screenshots/studio-architecture-list-dark.webp)

**KI-Assistent** steht vorne, damit danach nur noch Karten folgen: das Modul selbst mit seinem Schalter (`--ai`) im Kopf des Abschnitts und, sobald es an ist, der [Modellanbieter](../modules/ai.md#anbieter) aus einem Raster mit Logos: Anthropic, OpenAI, Azure OpenAI, Gemini, OpenRouter, Mistral, Groq, DeepSeek, xAI, Together, Fireworks, Ollama, LM Studio oder einen beliebigen OpenAI-kompatiblen Server, mit Modell und Adresse (leer: die Standards des Anbieters). Solange das Modul aus ist, zeigt der Abschnitt nur Schalter und Beschreibung. Ollama bringt einen Container mit, der das Modell lädt. Ein hier eingegebener API-Schlüssel kommt nie in die Spezifikation: Nach dem Anlegen schreibt das Studio ihn in die User Secrets des AppHosts (`dotnet user-secrets set Parameters:ai-apikey`), sodass der Assistent eingeschaltet startet. Alles bleibt auf der [KI-Seite](../modules/ai.md#die-ki-seite) der App änderbar.

![KI-Assistent](../assets/screenshots/studio-ai-light-de.webp)

Danach kommt **Infrastruktur**: zuerst die Entscheidungen, die bestimmen, wie die App läuft, jede mit ihrer Bedeutung direkt darunter, dann Keycloak, der Blob-Speicher und Open WebUI:

- **Datenbank**: PostgreSQL (jedes Modul, Backups über die Admin-Seiten), SQL Server (keine Backups über die Admin-Seiten, ein schwerer Container) oder SQLite (kein Container, eine Datei unter `.data`, nur ein Schreiber gleichzeitig, Hintergrundjobs im Speicher, keine Backups). Ohne Postgres ist die Karte *Datenbank-Backups* deaktiviert und das Modul nicht Teil der App.
- **Redis**: SignalR-Backplane, gemeinsame Anwesenheit, Caches und Anmeldesitzungen über Instanzen hinweg; ohne bleibt alles im jeweiligen Prozess, was für eine Instanz reicht.
- **Grafana** und **WebDataStudio**: Dashboards über die Telemetrie jedes Dienstes und die App-Datenbank sowie die Datenbank im Browser, beide mit der Anmeldung des Administrators ([Grafana und WebDataStudio](../hosting/observability.md)).
- **SigNoz** (standardmäßig aus): Traces, Metriken, Logs, Dashboards und Alert-Regeln in einer Oberfläche, neben oder statt Grafana, Anmeldung über den Auth-Server ([SigNoz](../hosting/observability.md#signoz)).
- **n8n** (standardmäßig aus): Workflow-Automatisierung für Integrationen mit anderen Systemen (ERP, Mail, Chat, KI-Ketten), von Administratoren im Browser gebaut; n8n kennt die API und die Tools der App, Administratoren melden sich einmal am Auth-Server an. Die Karte nennt die Grenzen: keine Anmeldung pro Benutzer und die Sustainable Use License (frei für die eigene Nutzung, nicht zum Weiterverkauf von n8n als Dienst) ([n8n](../hosting/n8n.md)).
- **Midway** (standardmäßig aus): ein Debugging-Proxy wie Fiddler; die Admin-Einstellung *Ausgehende Aufrufe über Midway leiten* leitet die ausgehenden Aufrufe der Dienste (Webhooks, externe APIs) darüber, auch HTTPS, und der Webhook-Dialog bietet seinen Capture-Listener als Testziel an. Die Karte nennt, was es eingeschaltet aufzeichnet: Tokens und personenbezogene Daten ([Midway](../hosting/midway.md)).
- **Uptime Kuma** (standardmäßig aus): Verfügbarkeitsüberwachung mit öffentlicher Statusseite, bei jedem Start eingerichtet: ein Monitor für jeden Dienst und jedes Tool, die Statusseite `/status/<app>`; Administratoren melden sich am Auth-Server an. Die Karte nennt ihre Grenzen: ein Benutzer für alle Administratoren, und auf Azure beginnt der Verlauf mit jedem Neustart neu ([Uptime Kuma](../hosting/uptime-kuma.md)).
- **PDF-Werkzeuge (Stirling-PDF)** (standardmäßig aus): PDF-Werkzeuge für die Benutzer im Browser (zusammenfügen, teilen, komprimieren, umwandeln, OCR, signieren); Benutzer mit der Berechtigung `PdfTools.Use` melden sich am Auth-Server an und finden den Eintrag *PDF-Werkzeuge* in der Navigation. Die Karte nennt ihre Grenzen: keine Anmeldung pro Benutzer in Stirling, etwa 2 GB Speicher ([PDF-Werkzeuge](../hosting/stirling-pdf.md)).
- **AspireUI** (standardmäßig aus): eine Web-Oberfläche im AppHost, um weitere Apps und Stacks neben der App zu hosten und auszuprobieren; sie erscheinen auf der Admin-Seite *Dienste* ([AspireUI](../hosting/aspire.md#aspireui-in-einer-generierten-app)).

Darunter folgen die übrigen Gruppen (*Allgemein*, *Module*, *Code*, *Werkzeuge*) mit jeder weiteren Option von `coworkee options`: Beschreibung, Vor- und Nachteile, wann sie passt, das Paket und der Schalter von `coworkee new`. Jede Karte hat ein Symbol; bringt die Option ein Produkt mit, ist es dessen Logo auf seiner Markenfarbe: PostgreSQL, SQL Server, SQLite, Redis, Grafana, SigNoz, Keycloak, Elasticsearch, OpenSearch, Meilisearch, Kibana, RabbitMQ, n8n, LiveKit (Anrufe), Elsa, Azure, Git, GitHub, GitHub Actions und die installierbare App (PWA); WebDataStudio, AspireUI, AirWorks und Midway zeigen ihr App-Icon in Farbe. Wo eine Option ein Werkzeug oder Produkt mitbringt, öffnet ein Öffnen-Knopf auf der Karte dessen Webseite: AirWorks, AspireUI, WebDataStudio, Grafana, Keycloak, Redis, Elasticsearch, GitHub Actions, der Dev-Container und bei Datenbank, Event-Bus, Blob-Speicher und DTO-Mapping das Produkt der gewählten Auswahl (PostgreSQL, SQL Server, SQLite, RabbitMQ, Azure Blob Storage, Mapperly), dazu die Seiten von Elsa, Kibana und Open WebUI; `coworkee options` gibt dieselben Links aus. Eine Option, die nur mit einer anderen Sinn ergibt, bleibt sichtbar, aber deaktiviert, bis diese an ist, mit dem Grund als Tooltip, und fehlt solange in der Spezifikation: die *AirWorks-Pakete* (`bundled` oder `npm`) und der *AirWorks-App-Starter* mit dem *AirWorks-Client*, *Elsa-Workflows* mit *Workflows und Genehmigungen*, der *Workflow-Designer* mit *Elsa-Workflows*, *Kibana* (direkt nach *Suche*) und die *Suchmaschine* (Elasticsearch, OpenSearch oder Meilisearch) mit *Suche*, *Redis Commander* und *RedisInsight* mit Redis, *Open WebUI* mit dem Anbieter Ollama, *Datenbank-Backups* mit PostgreSQL, die Medienseite der Anmeldung mit einem Anmeldemedium, das wiederum das Layout Split oder Slide oder den Ladebildschirm *SignInMedia* braucht. Was du gewählt hast, bleibt erhalten, wenn du die andere Option aus- und wieder einschaltest. *Allgemein* enthält auch den [AirWorks-Client](../web/airworks.md) (seine Karte verlinkt die AirWorks-Dokumentation), den Farbmodus und die Selbstregistrierung; *Werkzeuge* legt einen GitHub-Actions-Workflow und einen Dev-Container an. Das Panel rechts zeigt, was die Solution enthalten wird: Projekte, die Container des Aspire-AppHosts (PostgreSQL oder SQL Server, Redis, Mailpit, Elasticsearch, OpenSearch oder Meilisearch, RabbitMQ, Azurite, Keycloak, Ollama, Open WebUI, LibreTranslate, Grafana mit Prometheus, Loki, Tempo, Collector und bei Postgres `postgres_exporter`, WebDataStudio, Kibana, Redis Commander und RedisInsight je mit oauth2-proxy, AspireUI) und die Coworkee-Pakete.

![Architektur](../assets/screenshots/studio-architecture-light-de.webp)

### Sprachen

Die Sprachen der App in einem Raster, durchsuchbar nach Code, eigenem oder englischem Namen; 23 Sprachen liefert Coworkee mit (Englisch und Deutsch sind von Anfang an aktiv), jede andere wird beim ersten Start [maschinell übersetzt](../modules/localization.md#maschinelle-ubersetzung). Darunter: die Standardsprache (eine der gewählten), die Ausgangssprache der Übersetzungen und die Übersetzungsdienste als Karten mit dem, was jeder kostet, wohin die Texte gehen und was er braucht. LibreTranslate ist kostenlos, braucht kein Konto und läuft als Container des AppHosts; DeepL, Azure und Google nehmen ihren Schlüssel aus den User Secrets (`Parameters:translation-key`), KI nutzt das Modell des Assistenten.

![Sprachen](../assets/screenshots/studio-languages-light-de.webp)

### Entities

Feature-Module mit ihren Entities: Name, Plural, Client-Entity, DTO-Mapping und ein Raster der Eigenschaften (Name, Typ, Pflicht, maximale Länge). Das Zahnrad einer Eigenschaft öffnet den Rest: Beschriftung, Standardwert, Suchfeld, eindeutig, Anzeigetext und Facette; bei einem Enum dessen Name, bei einer Referenz das Ziel (`Modul.Entity`, aus dem Designer vorgeschlagen), der angezeigte Text, das Löschverhalten und die Sammlung am Ziel; Stellen und Nachkommastellen bei Decimal und Money. Unter den Modulen stehen unter **Enums** die Wertelisten. Probleme erscheinen am Modul, an der Entity, Eigenschaft oder dem Enum, die sie betreffen. Das Panel rechts zeigt, was die CLI für die gewählte Entity erzeugt: Route der Seite, Route der API, Namen der Berechtigungen und Dateien. **Beispiel** fügt ein Sales-Modul mit Kunden und Aufträgen hinzu, mit einer Referenz dazwischen und einem Enum für den Auftragsstatus.

Die Karte **Workflow** einer Entity gibt ihr einen Ablauf ([Workflows in einer Spezifikation](cli.md#workflows)): den Zustand einer neuen Zeile, eine optionale Text-Eigenschaft, in die der Zustand zusätzlich geschrieben wird, die Übergänge (Name, aus welchen Zuständen, in welchen, Berechtigung, Kommentar) und je Zustand Farbe, eine `dateTime`-Eigenschaft als Zeitstempel beim Eintritt, eine Rolle zum Benachrichtigen und eine Genehmigung (entscheidende Rollen, die Zustände nach Genehmigung und Ablehnung, Frist und Erinnerung in Tagen, nicht durch die anfragende Person). Die erzeugte Liste bekommt eine Statusspalte mit den Aktionen.

![Entities](../assets/screenshots/studio-entities-light-de.webp)

**Diagramm** zeigt dieselben Entities als Kästen mit ihren Eigenschaften; Referenzen sind Linien von der Eigenschaft zum Ziel, mit `*` auf der referenzierenden Seite und `1` (Pflicht) oder `0..1` (optional, gestrichelt) am Ziel. Zieh einen Kasten, um ihn zu verschieben, zieh den Punkt an seinem Kopf auf einen anderen Kasten, um eine Referenz anzulegen (ein kleiner Dialog fragt nach Name, Pflicht und Löschverhalten), zieh den Hintergrund, um die Ansicht zu verschieben, und zoome mit dem Mausrad. Ein Klick auf einen Kasten öffnet die Entity im Editor neben dem Diagramm. **Automatisch anordnen** setzt referenzierte Entities über die, die sie referenzieren, **Als PNG exportieren** speichert das ganze Diagramm als Bild. Die Positionen stehen in der Spezifikation (`layout` einer Entity) und ändern nichts am erzeugten Code.

![Entity-Diagramm](../assets/screenshots/studio-entities-diagram-light-de.webp)

**Entities importieren…** liest eine Datenbank (Verbindungszeichenfolge oder SQLite-Datei), ein OpenAPI-Dokument (Datei oder Adresse) oder eine CSV-Datei, mit demselben Importer wie [`coworkee entity import`](cli.md#entities-importieren). Die Vorschau zeigt die Entities, Enums und alles, was ausgelassen wurde; **Zur Spezifikation hinzufügen** legt sie in ein Modul gleichen Namens oder in ein neues.

![Entities importieren](../assets/screenshots/studio-entities-import-light-de.webp)

### Benutzer & Rollen

Benutzer und Rollen für die Entwicklung, mit denen die App angelegt wird. Jeder Benutzer hat eine E-Mail, einen Anzeigenamen (ohne Angabe aus der E-Mail), ein optionales Passwort (leer wird es erzeugt), einen Schalter für Administratoren und Kästchen für die Rollen; der Administrator `admin@<name>.local` ist immer dabei. Rollen haben einen Namen, eine Beschreibung und Kästchen für die Berechtigungen, die die App haben wird: die der gewählten Module, der Beispiele und deiner Entities. Mit Keycloak bekommt der Realm dieselben Benutzer mit denselben Passwörtern.

![Benutzer & Rollen](../assets/screenshots/studio-users-light-de.webp)

### Prüfen

Die Zusammenfassung (mit Datenbank, KI-Anbieter, Redis, den Containern, Farbmodus, Selbstregistrierung und Werkzeugen), die Prüfung nach den Regeln der CLI, die Spezifikation als JSON (kopieren oder speichern) und die passenden Befehlszeilen. Die Spezifikation nennt jedes Bibliotheksmodul unter `options` mit `true` oder `false`, bei allen Modulen an siehst du also alle (eine von Hand geschriebene nennt nur, was von den Standardwerten abweicht); deine eigenen Module und Entitäten stehen unter `modules`, und die Zeile *Module* der Zusammenfassung nennt die eingeschalteten. Die Befehlszeilen: `coworkee new --spec` mit allem und `coworkee new` mit Schaltern für dieselbe App ohne Entities. Logo und Medien aus anderen Ordnern werden beim Speichern neben die Spezifikation kopiert, denn die CLI liest Dateien einer Spezifikation nur aus deren Ordner.

![Prüfen](../assets/screenshots/studio-review-light-de.webp)

### Anlegen

Das Studio schreibt die Spezifikation, ruft `coworkee spec validate` und `coworkee new --spec` auf und zeigt jeden Schritt der CLI, sobald er beginnt, auf Wunsch mit der ganzen Ausgabe. Ausgabeordner, Logo und Medien gehen auf die Befehlszeile. Danach listet die Karte **Anmelden** jeden Benutzer mit Passwort und Rollen auf, mit Kopierknöpfen, und sagt, ob Keycloak sie ebenfalls annimmt (sie stehen auch in `LOGIN.md` der Solution). Dann: Ordner öffnen, in VS Code, Rider oder Visual Studio öffnen, die App starten oder deployen. Ab jetzt bearbeitet der Assistent diese App: Geh auf eine beliebige Seite zurück, ändere etwas, und die letzte Seite bietet **Änderungen anzeigen** an, statt die App neu anzulegen (siehe [Bestehende App öffnen](#bestehende-app-offnen)). Eine neue App braucht einen freien Ordner: Existiert der Ordner des Namens und enthält Dateien, sagt *Grundlagen* das, und liegt dort eine App, öffnet **Diese App öffnen, um sie zu ändern** sie.

![Anlegen](../assets/screenshots/studio-generate-light-de.webp)

**App starten** führt `dotnet run --project <App-Host>` im Studio aus. Die Karte zeigt, ob der App-Host startet, läuft oder gescheitert ist, und im Fehlerfall die Zeile, die es erklärt (ein belegter Port, ein Build-Fehler). Sobald er läuft, verlinkt sie das Aspire-Dashboard (die Anmeldeadresse mit Token, aus der Ausgabe gelesen) und die Adressen von Web-App, API und Auth-Server (aus ihren Launch Settings). Solange die App noch nicht eingerichtet ist, zeigt die Karte das [Setup-Token](../security/authentication.md#setup-assistent-oder-seed) mit Kopierknopf, wie *Meine Apps* auch. Die Ausgabe des App-Hosts ist einen Klick entfernt; **Stoppen** beendet den App-Host und alles, was er gestartet hat, ebenso das Schließen des Studios.

![Laufende App](../assets/screenshots/studio-run-light-de.webp)

**Deployen** ist der optionale letzte Schritt: Wähl ein Ziel (`compose`, `azure` oder `k8s`), und das Studio startet `coworkee deploy` im Ordner der App und zeigt die Ausgabe live, am Ende mit den Adressen der Dienste und Tools und der Anmeldung des Administrators. Das schreibt die Deployment-Dateien; für ein Deployment nach Azure mit Anmeldung und Ressourcengruppe nimm **Deployen …** in der Übersicht der App (siehe [Deployen](#deployen)). Siehe [Deployment](../hosting/deployment.md).

**GitHub-Deploy-Workflow …** in der Deploy-Karte zeigt die Einstellungen des Deploy-Workflows der App (Präfix der Ressourcengruppen, Azure-Region, Branches, mit dem Branch löschen) aus `.coworkee/app.json` und schreibt `.github/workflows/deploy-azure.yml` mit `coworkee deploy azure --github`. Wurde die Datei von Hand geändert, fragt das Studio, ob es deine Änderungen überschreiben oder deine Datei behalten soll. Eine neue App bekommt den Workflow über die Option *Deploy-Workflow* in der Gruppe Tooling. Siehe [Jeden Branch mit GitHub Actions deployen](../hosting/deployment.md#jeden-branch-mit-github-actions-deployen).

![GitHub-Deploy-Workflow](../assets/screenshots/studio-deploy-workflow-light-de.webp)

### Bestehende App öffnen

*Bestehende App öffnen* auf der Willkommensseite nimmt den Ordner einer mit Coworkee angelegten App (oder einen Ordner darin). Eine App unter *Zuletzt geöffnet* und **Übersicht und Deployments** in *Meine Apps* öffnen sich genauso, und eine hier geöffnete App kommt zu *Meine Apps* dazu. An der App ändert sich nichts, und der Assistent bleibt, wie er war: Du siehst die Übersicht der App.

- Name, Ordner und die Optionen, die von der Vorlage abweichen; **Aktualisieren** liest alles neu
- **Auf diesem Rechner**: ob sie läuft, **Starten** und **Stoppen** (der Runner von *Meine Apps*), die Links zum Dashboard und zur App, das Setup-Token, solange die App nicht eingerichtet ist
- **Deployments**: jeder Eintrag in `.coworkee/deployments/*.json` im Ordner der App mit Ziel, Ressourcengruppe, Region, Azure-Konto, letztem Deployment und den öffentlichen Adressen als Links, das Aspire-Dashboard zuerst (**Aspire-Dashboard**, wenn das Deployment eines hat); **Aktualisieren** deployt ihn erneut, **Deployen …** beginnt ein neues (siehe [Deployen](#deployen))
- Ordner, Solution oder VS Code öffnen
- **Im Assistenten bearbeiten** für Änderungen an der App

![Übersicht einer App mit einem Deployment](../assets/screenshots/studio-overview-light-de.webp)

**Im Assistenten bearbeiten** (in *Meine Apps* auch **Im Studio bearbeiten**) öffnet den Assistenten auf *Prüfen* mit dem Stand der App: ihrer `.coworkee/app.json` oder, bei älteren Apps, den Optionen, die ihre Dateien zeigen. Schalte Module und Optionen ein, ergänze Sprachen, Module und Entities, dann **Änderungen anzeigen**: Das Studio ruft `coworkee add --spec ... --dry-run` im Ordner der App auf und zeigt den Plan (Optionen, Dateien zum Hinzufügen, Aktualisieren, Zusammenführen oder Löschen, Konflikte, zu erzeugende Module und Entities). **Änderungen übernehmen** führt ihn wirklich aus, mit derselben Live-Ausgabe wie *Anlegen*; Dateien, deren Änderungen sich nicht zusammenführen ließen, stehen danach als `.rej`-Dateien in der Liste, siehe [Eine bestehende App ändern](cli.md#eine-bestehende-app-andern).

Während der Assistent eine App bearbeitet, listet *Prüfen* unter **Änderungen an der App**, was sich gegenüber der geöffneten App unterscheidet (jede Option mit altem und neuem Wert, neue Entitäten), und den Befehl, der im Ordner der App dasselbe tut. Name und Ordner bleiben, wie sie sind (der Name ist das Präfix jedes Projekts und Namespaces), *Benutzer & Rollen* steht nur zur Ansicht da (die App hat sie schon angelegt; ändere sie in der App oder in ihrer `DemoSeed.cs`), und die vorhandenen Entitäten bleiben, wie sie sind; neue Module und Entitäten werden erzeugt. Ein neues Logo oder Anmeldemedium wird in den Web-Client der App kopiert. Ist die `.coworkee/app.json` der App veraltet, weil Optionen von Hand verdrahtet wurden, übernehmen die Optionen, bei denen die Pakete der App etwas anderes zeigen, den Wert der Pakete, und *Prüfen* nennt sie.

Ist die CLI nicht installiert, bietet das Studio an, `dotnet tool install -g Coworkee.Cli` auszuführen oder eine lokale CLI zu verwenden (`coworkee.exe` oder `Coworkee.Cli.dll`).

### Deployen

**Deployen …** in der Übersicht einer App deployt sie in vier Schritten nach Azure Container Apps; vor dem letzten wird nichts angelegt.

1. **Bei Azure anmelden.** Das Studio prüft, ob die [Azure CLI](https://learn.microsoft.com/cli/azure/install-azure-cli) installiert ist (sonst verlinkt es die Installation) und angemeldet ist. Wie `coworkee deploy` fragt es nach einem Token (`az account get-access-token`), denn `az account show` antwortet auch aus einem abgelaufenen Cache. **Anmelden** ruft `az login` auf, das den Browser öffnet, und prüft danach erneut. Klappt `az account show`, kommt aber kein Token (*Can't find token from MSAL cache*), hat sich die Azure CLI über den Windows-Broker angemeldet; das Studio zeigt die Lösung, `az config set core.enable_broker_on_windows=false` und `az login`, und **Beides ausführen und anmelden** erledigt das.
   Der Schalter **Eigene Azure-Anmeldung für diese App** (standardmäßig aus) gibt der App eine eigene Anmeldung, z. B. das Konto eines Kunden neben deinem eigenen: siehe [Eigene Anmeldung pro App](#eigene-anmeldung-pro-app).
2. **Abonnement.** Die Azure CLI hält mehrere Konten gleichzeitig angemeldet. Das Studio listet die Abonnements aller (`az account list --all`, deaktivierte ausgelassen), gruppiert nach Konto und Mandant, das Standardabonnement ist gewählt; das angezeigte Konto folgt dem Abonnement, das du wählst. **Mit einem anderen Konto anmelden** ruft `az login` auf und listet neu; die schon angemeldeten Konten bleiben angemeldet. Für einen Mandanten, in dem dein Konto Gast ist, trägst du vorher seine Id oder Domain (`contoso.onmicrosoft.com`) unter *Mandant* ein: die Anmeldung ruft dann `az login --tenant <mandant>` auf.
3. **Wohin.** Die Ressourcengruppe: einen neuen Namen eingeben (sie wird angelegt) oder eine deiner Gruppen wählen (`az group list`), die auch ihre Region mitbringt. Die Region (germanywestcentral, westeurope, northeurope, swedencentral, … eastus). Der Deployment-Name, die Ressourcengruppe, solange du ihn nicht änderst. Die E-Mail des Administrators, vorbelegt mit dem angemeldeten Konto. Die Tools des AppHosts: Ein eingeschaltetes Tool kommt mit, wenn die App es nutzt, aus übergibt `--without`, Mailpit (ein Test-Mailserver) kommt nur eingeschaltet mit (`--with mailpit`).
4. **Zusammenfassung.** Alles, was du gewählt hast, und der Satz *Alles wird nur in der Ressourcengruppe X angelegt*. **Deployen** führt

```bash
coworkee deploy azure --apply --yes --resource-group <rg> --location <region> --subscription <id> --name <name> [--own-azure-sign-in] [--admin-email <email>] [--without <tool>] [--with mailpit]
```

im Ordner der App aus, mit der Ausgabe live wie bei *Anlegen*. Die CLI fragt nichts (sie bekommt keine Eingabe), baut, pusht und deployt (einige Minuten), startet den Migrations-Job und schreibt den Eintrag `.coworkee/deployments/<name>.json`: Ziel, Abonnement, Tenant, Ressourcengruppe, Region, Konto, Zeitpunkt, die öffentlichen Adressen der Container Apps und die Tool-Schalter. Bei Erfolg zeigt das Studio die Adressen als Links und, wo das Passwort des Administrators steht: `.coworkee/deployments/<name>.secrets.json`, das die CLI aus git heraushält. Das Passwort selbst zeigt das Studio nie. Zurück in der Übersicht steht das Deployment in der Liste.

![Deploy-Assistent, Zusammenfassung](../assets/screenshots/studio-deploy-light-de.webp)

**Aktualisieren** bei einem Deployment öffnet denselben Assistenten mit den Werten seines Eintrags (Abonnement, Ressourcengruppe, Region, Name, Tools, eigene Anmeldung). Nach der Anmeldeprüfung geht er direkt zur Zusammenfassung, mit dem Abonnement des Eintrags gewählt (von dem Konto, das deployt hat, wenn mehrere es sehen). Sieht kein angemeldetes Konto das Abonnement mehr, sagt das Studio das beim Abonnement-Schritt und trägt den Mandanten des Eintrags unter *Mandant* ein, sodass **Mit einem anderen Konto anmelden** dort anmeldet; **Deployen** führt denselben Befehl erneut aus, und die aufbewahrten Parameter (Administrator, Passwörter, Zertifikate) bleiben, wie sie waren. **Zurück** führt zu den Schritten davor, um vorher etwas zu ändern. Was die CLI deployt, steht unter [Deployment](../hosting/deployment.md).

#### Eigene Anmeldung pro App

Die Azure CLI hält ihre Anmeldung und Einstellungen in einem Ordner, `~/.azure`, solange die Umgebungsvariable `AZURE_CONFIG_DIR` nicht woandershin zeigt. Mit **Eigene Azure-Anmeldung für diese App** nutzt das Studio einen Ordner der App in deinem Benutzerprofil, `~/.coworkee/azure/<Ordnername der App>-<Hash des App-Pfads>`, und zeigt, wo er liegt. Jeder `az`-Aufruf des Assistenten und der Prozess `coworkee deploy` bekommen `AZURE_CONFIG_DIR` darauf gesetzt, über die CLI auch der AppHost und sein Azure-CLI-Credential. **Anmelden** meldet dann nur in diesem Ordner an; die globale Anmeldung der Azure CLI bleibt, wie sie ist. Der Ordner enthält Tokens: Er liegt nie im Repository, und weder das Studio noch die CLI schreiben ihn in ein Log. Der Deployment-Eintrag merkt sich nur, dass die App ihre eigene Anmeldung nutzt (`"ownAzureSignIn": true`), sodass ein Update, aus dem Studio oder mit `coworkee deploy azure --apply --name <name>`, wieder denselben Ordner nutzt. Wer sie für ein Update ausschaltet, übergibt `--own-azure-sign-in false`.

## Erweiterungen

**Erweiterungen** in der Titelleiste listet jede Visual-Studio-Installation (2022 ab 17.14) und jede installierte Rider-Version auf diesem Rechner, mit der installierten Version der [IDE-Erweiterung](ide-extensions.md) und der neuesten aus den `ide-v*`-Releases auf GitHub. **Installieren**, **Aktualisieren** und **Entfernen** gehen pro IDE: für Visual Studio über `VSIXInstaller`, für Rider, indem das Release-Zip in den Plugin-Ordner genau dieser Rider-Version entpackt wird (Downloads werden gegen die Prüfsummen des Releases geprüft). Die IDE muss geschlossen sein; die Karte sagt das und macht weiter, sobald sie es ist.

![Erweiterungen](../assets/screenshots/studio-extensions-light-de.webp)

## KI-Assistent

Der Roboter in der Titelleiste öffnet den KI-Assistenten neben der Seite: einen Chat mit einem auf diesem Rechner installierten KI-Programmierwerkzeug (Claude Code, OpenAI Codex CLI oder Gemini CLI), das mit `coworkee mcp` verbunden ist. Ist eines installiert, wird es direkt genutzt, bei mehreren wählt eine Liste. Es läuft über dein eigenes Konto und Kontingent bei diesem Werkzeug; das Panel sagt das. Die Antwort kommt nach und nach herein, darüber die Tool-Aufrufe; **Abbrechen** beendet den Lauf, **+** beginnt eine neue Unterhaltung, Strg+Enter sendet.

- Bei geöffneter App (ihre Übersicht oder der Assistent auf ihr) arbeitet das Werkzeug im Ordner der App; hat der Lauf Dateien der App geändert, liest Studio sie neu ein, sodass Module und Optionen so erscheinen, wie sie jetzt sind (mit Rückfrage, wenn der Assistent noch nicht übernommene Änderungen hält).
- Beim Entwurf einer neuen App bekommt das Werkzeug die aktuelle Spezifikation und antwortet mit einer geänderten, die der Assistent übernimmt.

**Darf die App ändern** ist standardmäßig aus: Das Werkzeug liest dann nur Dateien und ruft die Coworkee-Tools auf, die nichts ändern (`coworkee mcp --read-only`); beim Entwurf einer neuen App bleibt es aus. Ohne Werkzeug verlinkt das Panel die Bezugsquellen und sucht mit **Erneut suchen** noch einmal. Siehe [KI-Assistent](assistant.md).

![KI-Assistent](../assets/screenshots/studio-assistant-light-de.webp)

Ohne installiertes Werkzeug verweist das Panel auf die Installer und bietet einen Knopf zum erneuten Suchen:

![Das Assistenten-Panel ohne installiertes Werkzeug](../assets/screenshots/studio-assistant-none-light-de.webp)

## Hilfe und der MCP-Server

Die Hilfe (`F1` oder das Fragezeichen) erklärt den Assistenten, die Befehle der CLI und den [MCP-Server](mcp.md): was `coworkee mcp` ist, seine Werkzeuge und die Registrierung für Claude Code, Claude Desktop und VS Code mit Kopierknöpfen.

![Hilfe mit dem MCP-Server](../assets/screenshots/studio-help-light-de.webp)

## Sprache und Updates

Das Sprachkürzel in der Titelleiste (`EN`, `DE`, `FR`, ...) öffnet ein Menü mit der Sprache des Systems und den acht Sprachen, die aktuelle abgehakt; eine Auswahl stellt das Studio sofort um und wird in den Einstellungen gemerkt; das Studio spricht Englisch, Deutsch, Französisch, Spanisch, Italienisch, Niederländisch, Polnisch und Portugiesisch. Hat nuget.org ein neueres Coworkee Studio (Vorabversionen nur, wenn das laufende Studio selbst eine ist), zeigt die Titelleiste **Update verfügbar: x.y.z**. Ein Klick speichert eine geöffnete Spezifikation, schließt das Studio, führt `dotnet tool update -g Coworkee.Cli` und `dotnet tool update -g Coworkee.Studio` auf diese Version aus (unter Windows in einem eigenen Fenster, weil ein laufendes Tool seine Dateien nicht ersetzen kann) und startet das Studio mit der Spezifikation neu. Von der Kommandozeile: [`coworkee self-update`](cli.md#weitere-befehle).

## Einstellungen

Die Einstellungen in der Hilfe: Sprache (die des Systems oder eine der acht), Farbmodus, weniger Bewegung (einfaches Einblenden statt des animierten Startbildschirms), die zu verwendende CLI (leer für das globale Tool, eine Programmdatei oder `Coworkee.Cli.dll`), eine Quelle der Vorlage (`.nupkg` oder Ordner, als `--template-source` übergeben) und ein lokaler Paket-Feed, den das Restore der neuen App neben nuget.org nutzt. Sie liegen pro Benutzer zusammen mit den zuletzt geöffneten Spezifikationen, der Liste *Meine Apps* und ihren Ordnern im Anwendungsdatenordner unter `Coworkee/Studio/settings.json`.
