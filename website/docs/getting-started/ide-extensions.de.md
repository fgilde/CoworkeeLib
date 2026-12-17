# IDE-Erweiterungen

Die Coworkee-Erweiterungen für **Visual Studio** und **Rider** bringen die [Kommandozeile](cli.md) und [Coworkee Studio](studio.md) in die IDE. Öffnest du eine Coworkee-Solution, zeigt die IDE ihre Coworkee-Version, meldet, wenn eine neuere erschienen ist, und öffnet neben deinem Code ein Toolfenster **Coworkee**: Update, Module, Entities, Migrationen, Texte, Optionen, Berechtigungen, Datenbank und Ausführen, in den Farben und der Schrift der IDE. Andere Solutions bleiben unberührt: kein Fenster, kein Befehl, kein Prozess.

![Das Coworkee-Toolfenster: Übersicht einer App](../assets/screenshots/ide-overview-dark.webp)

## Installieren

| Wo | |
|---|---|
| Visual Studio 2022 (17.14 oder neuer) und 2026 (Community, Professional, Enterprise) | [Visual Studio Marketplace](https://marketplace.visualstudio.com/items?itemName=fgilde.Coworkee), oder **Erweiterungen → Erweiterungen verwalten** und nach *Coworkee* suchen |
| Rider 2024.3 und neuer | [JetBrains Marketplace](https://plugins.jetbrains.com/plugin/de.coworkee.ide), oder **Settings → Plugins → Marketplace** und nach *Coworkee* suchen |
| Beide, aus dem Release | [Coworkee für Visual Studio (`.vsix`)](https://github.com/fgilde/CoworkeeLib/releases?ide=vsix) oder [Coworkee für Rider (`.zip`)](https://github.com/fgilde/CoworkeeLib/releases?ide=zip) herunterladen, Version IDE_VERSION ([Release-Notizen](https://github.com/fgilde/CoworkeeLib/releases?ide=release)); die `.vsix` per Doppelklick installieren, in Rider **Settings → Plugins → ⚙ → Install Plugin from Disk** |
| Beide, aus Coworkee Studio | **Erweiterungen** in der Titelleiste, siehe [unten](#aus-coworkee-studio) |

Die Erweiterung erkennt eine Coworkee-Solution an `.coworkee/app.json` oder an `<CoworkeeVersion>` bzw. `Coworkee.*`-Paketen in `Directory.Packages.props`; auch Apps, die vor den Erweiterungen entstanden sind, werden also erkannt.

### Aus Coworkee Studio

Der Knopf **Erweiterungen** in der Titelleiste des Studios listet jede Visual-Studio-Installation (über `vswhere`) und jede Rider-Version auf diesem Rechner, jeweils mit der installierten Version der Erweiterung und der neuesten aus den GitHub-Releases. **Installieren**, **Aktualisieren** und **Entfernen** gehen pro IDE. Die IDE muss dafür geschlossen sein: Die Karte sagt das und macht weiter, sobald sie es ist. Eine frisch installierte Erweiterung lädt beim nächsten Start der IDE.

![Coworkee Studio: die Erweiterungen pro IDE](../assets/screenshots/studio-extensions-light-de.webp)

## Die CLI dahinter

Die Erweiterungen sind dünne Hüllen: Jede Seite liefert die Coworkee-CLI auf deinem Rechner (`coworkee ide`). Beide IDEs zeigen also dieselben Seiten, und die ändern sich mit der CLI, nicht mit der Erweiterung.

- Nötig ist **CLI 0.1.57 oder neuer**. Fehlt sie oder ist sie älter, zeigt die IDE eine Benachrichtigung mit **Installieren** bzw. **Aktualisieren**; das führt `dotnet tool install -g coworkee.cli` (bzw. `update`) aus und zeigt die Ausgabe in der Ausgabe *Coworkee*.
- Ohne .NET SDK verweist die Benachrichtigung stattdessen auf den Download.
- Die CLI kommt aus der Umgebungsvariable `COWORKEE_CLI` (Pfad zu `coworkee.exe`, für lokale Builds), sonst aus `PATH`, sonst aus `~/.dotnet/tools`.

### `coworkee ide`

Die Hüllen starten es; selbst brauchst du es nur, um die Seiten im Browser zu sehen oder eine Hülle für einen anderen Editor zu bauen.

```bash
coworkee ide --solution C:\dev\Shop --theme dark --lang de
```

| Option | |
|---|---|
| `--solution <ordner>` | Die Coworkee-Solution (Standard: der aktuelle Ordner) |
| `--parent <pid>` | Prozess-ID der IDE; der Host endet mit ihr |
| `--theme dark\|light` | Farbmodus (Standard `dark`) |
| `--accent`, `--background`, `--foreground` `#rrggbb` | Farben der IDE |
| `--font <familie>`, `--font-size <punkte>` | Schrift der IDE (die Größe mit Punkt, `9.5`) |
| `--lang <code>` | `en`, `de`, `fr`, `es`, `it`, `nl`, `pl` oder `pt` (Standard: die des Systems) |

Der Host lauscht auf `127.0.0.1` an einem freien Port und gibt eine JSON-Zeile aus, `{"url":"http://127.0.0.1:<port>/?token=<zufall>"}`. Das Token wird zum Cookie; eine Anfrage ohne bekommt 403, andere lokale Prozesse können die Seiten also nicht steuern. Er endet, wenn der Elternprozess endet oder stdin schließt. Logs gehen nach stderr; stdout und stdin tragen nur das Protokoll, ein JSON-Objekt pro Zeile:

| Richtung | Zeile | |
|---|---|---|
| IDE → Host | `{"theme":"dark","accent":"#7160e8","background":"#1f1f1f","foreground":"#e6e6e6","font":"Segoe UI","fontSize":9}` | Die IDE hat ihr Theme gewechselt; die Seiten färben sich um |
| IDE → Host | `{"navigate":"/entities/new?module=Sales"}` | Eine Seite öffnen (Kontextmenüs); nur Pfade der App |
| Host → IDE | `{"open":"C:\\dev\\Shop\\src\\Shop.Sales\\Domain\\Invoice.cs","line":12}` | Eine erzeugte Datei im Editor öffnen |
| Host → IDE | `{"notify":"Migration AddInvoices added","level":"info"}` | Eine Benachrichtigung (`info`, `warning`, `error`) |
| Host → IDE | `{"reloadSolution":true,"files":[...]}` | Projekte oder die Solution haben sich auf der Platte geändert |
| Host → IDE | `{"version":"0.1.56","latest":"0.1.57"}` | Coworkee-Version der App und die neueste, für die Statusleiste |

## Die Seiten

Die Leiste links wechselt zwischen den Seiten. In einem schmalen Toolfenster (unter 600 Pixeln, die übliche Breite, seitlich angedockt) tritt ein Menü oben an ihre Stelle: Es zeigt die aktuelle Seite und listet dieselben Seiten, auch per Tastatur (Enter öffnet es, die Pfeiltasten wählen). Eine Größenänderung wechselt zwischen beiden und lässt dich auf deiner Seite; lange Vorgänge (Update, Migrationen, Datenbank, Ausführen) schreiben ihre Ausgabe in ein Log-Panel unten, ihre Knöpfe bleiben gesperrt, solange sie laufen. Ein Fehler zeigt die Meldung der CLI, nie eine leere Fläche.

### Übersicht

Name und Ordner der App, ihre Coworkee-Version und ob es eine neuere gibt, die Module mit der Zahl ihrer Entities, die Migrationen, die Optionen, die vom Standard abweichen, und ein Knopf für `coworkee doctor`.

### KI-Assistent

![Die Seite Assistent im Werkzeugfenster: die Antwort mit den Aufrufen, die das Werkzeug gemacht hat](../assets/screenshots/ide-assistant-light.webp)

In einem schmalen Werkzeugfenster schrumpft die Seite auf den Chat unter dem Seitenmenü:

![Die Seite Assistent in einem schmalen Werkzeugfenster](../assets/screenshots/ide-assistant-narrow-dark.webp){ width=360 }

Ein Chat mit einem auf diesem Rechner installierten KI-Programmierwerkzeug (Claude Code, OpenAI Codex CLI oder Gemini CLI) im Ordner der Solution, verbunden mit `coworkee mcp`; es läuft über dein eigenes Konto und Kontingent bei diesem Werkzeug. Die Antwort kommt mit ihren Tool-Aufrufen nach und nach herein; **Abbrechen** beendet den Lauf, **Neue Unterhaltung** fängt von vorn an, und die Unterhaltung bleibt, während du andere Seiten öffnest. **Darf die App ändern** (Dateien und Coworkee-Befehle) ist standardmäßig aus. Projekte, die der Lauf hinzugefügt oder geändert hat, lädt die IDE neu. Siehe [KI-Assistent](assistant.md).

### Update

Führt zuerst `coworkee update --dry-run` aus und zeigt, was das Update ändern würde: die Version, Breaking Changes, die angewendeten Upgrade-Regeln und die manuellen Schritte mit ihren Dateien. **Update** führt es wirklich aus. Siehe [`coworkee update`](cli.md#weitere-befehle).

### Module und Entities

**Modul hinzufügen** nimmt das Modul, seine erste Entity und die Eigenschaften in einem Raster auf (Name, Typ einschließlich Referenzen und Enums, Pflicht, Länge, eindeutig, Geldbetrag) und zeigt den Befehl, der darunter läuft. **Entity hinzufügen** tut dasselbe für eine weitere Entity eines Moduls. Eine bestehende Entity listet ihre Eigenschaften: hinzufügen, ändern und entfernen, oder die Entity entfernen; die Seite zeigt zuerst den Probelauf und schreibt erst nach deiner Bestätigung. Das sind die Befehle aus [Erzeugte Entities ändern](cli.md#erzeugte-entities-andern); Code, der nicht mehr die erzeugte Form hat, wird aufgelistet, nicht geändert. Danach öffnet sich die wichtigste erzeugte Datei im Editor.

![Modul hinzufügen](../assets/screenshots/ide-modules-new-light.webp)

![Entity hinzufügen](../assets/screenshots/ide-entities-new-light.webp)

![Eine Entity ändern](../assets/screenshots/ide-entities-edit-dark.webp)

### Migrationen

Die Migrationen der App, angewendet oder ausstehend, wenn die App läuft, ein Hinweis, wenn das Modell Änderungen ohne Migration hat, und ein Feld, um eine anzulegen (`coworkee migrations add`).

![Migrationen](../assets/screenshots/ide-migrations-light.webp)

### Texte

Alle Schlüssel aus `Localization/<kultur>.json` als Raster, eine Spalte pro Sprache. Fehlende Übersetzungen sind hervorgehoben, **Nur fehlende** filtert sie, eine Zelle speichert beim Verlassen. Sprachen kommen hier hinzu, und die Bibliothekstexte einer Sprache kopiert `texts export` (siehe [Lokalisierung](../modules/localization.md#bibliothekstexte-andern)).

![Texte](../assets/screenshots/ide-texts-dark.webp)

### Optionen

Die [Optionen](cli.md#optionen) der App als Schalter und Felder mit ihren Beschreibungen; eine Änderung führt `coworkee add` bzw. `coworkee remove` aus, zuerst als Probelauf. Ist die `.coworkee/app.json` der App veraltet (Optionen von Hand verdrahtet), zeigt die Seite, was die Pakete der App sagen, und nennt diese Optionen in einem Hinweis; `coworkee add` speichert den korrigierten Stand.

![Optionen](../assets/screenshots/ide-options-dark.webp)

### Berechtigungen

Die Berechtigungskonstanten der App mit Gruppe, Anzeigename, Eltern und den Demo-Rollen, die sie haben, gelesen aus den Definitionen und `DemoSeed.cs`. Filter nach Text oder Rolle.

![Berechtigungen](../assets/screenshots/ide-permissions-light.webp)

### Datenbank, Ausführen und Doku

**Datenbank** befüllt, sichert, stellt wieder her und setzt die lokale Datenbank zurück (Wiederherstellen und Zurücksetzen fragen vorher). **Ausführen** startet und stoppt `coworkee run` und verlinkt App, API, Auth-Server und das Aspire-Dashboard. **Doku** durchsucht diese Website; Treffer öffnen sich im Browser.

![Datenbank](../assets/screenshots/ide-database-light.webp)

![Ausführen](../assets/screenshots/ide-run-light.webp)

## Visual Studio

![Visual Studio: das Coworkee-Toolfenster neben dem Projektmappen-Explorer, mit seinem Coworkee-Kontextmenü](../assets/screenshots/ide-visualstudio-dark.webp)

- Das Fenster: **Ansicht → Weitere Fenster → Coworkee**. Seine Beschriftung zeigt die Coworkee-Version der App.
- Eine Infoleiste meldet, wenn die CLI fehlt oder zu alt ist und wenn die App ein Update bekommen kann (**Update anzeigen** öffnet die Update-Seite).
- Projektmappen-Explorer: Das Kontextmenü der Solution, eines Projekts, eines Ordners oder einer Datei hat ein Untermenü **Coworkee** mit *Add module…*, *Add entity here…* (das Modul des angeklickten Projekts oder Ordners ist vorausgewählt), *Texts* und *Migrations*.
- Getippt wird in der Seite; die Tastenkürzel von Visual Studio (Build, Debuggen, `Strg+Q`, ...) funktionieren trotzdem, solange sie den Fokus hat.
- Hat die CLI die Solution-Datei geändert (ein neues Modul), fragt Visual Studio wie gewohnt, ob es die Solution neu laden soll; geänderte Projekte werden neu geladen.
- Die Seiten laufen in WebView2 mit einem Profil unter `%LOCALAPPDATA%\Coworkee\VisualStudio\WebView2`.

![Visual Studio: eine erzeugte Entity im Coworkee-Toolfenster ändern](../assets/screenshots/ide-visualstudio-entity-dark.webp)

## Rider

![Rider: das Coworkee-Toolfenster neben dem Editor, die Coworkee-Version in der Statusleiste](../assets/screenshots/ide-rider-light.webp)

- Das Fenster: das Toolfenster **Coworkee** rechts. Die Statusleiste zeigt `Coworkee 0.1.56` und `· 0.1.57 available`, wenn es eine neuere Version gibt; ein Klick öffnet das Fenster.
- Benachrichtigungen für die CLI und das Update; das Kontextmenü der Solution und der Projekte im Explorer hat dasselbe Untermenü **Coworkee** wie in Visual Studio.
- Erzeugte Dateien öffnen sich im Editor; Rider übernimmt die geänderten Dateien und Projekte.
- Die Seiten laufen im eingebetteten Browser (JCEF).

![Rider: die Texte aller Sprachen im Coworkee-Toolfenster](../assets/screenshots/ide-rider-texts-light.webp)

## Fehlerbehebung

| Was du siehst | Was zu tun ist |
|---|---|
| Kein Coworkee-Fenster, kein Menü | Die Solution wird nicht erkannt: Sie braucht `.coworkee/app.json` oder `Coworkee.*`-Pakete in `Directory.Packages.props`. |
| „Die Coworkee-CLI ist nicht installiert“ | **Installieren** in der Benachrichtigung, oder `dotnet tool install -g coworkee.cli`. Eine IDE, die vor der Installation gestartet wurde, findet sie trotzdem in `~/.dotnet/tools`. |
| „Das .NET SDK wurde nicht gefunden“ | Das [.NET SDK](https://dotnet.microsoft.com/download) installieren, dann die IDE neu starten. |
| Rider: „Der eingebettete Browser (JCEF) ist in dieser IDE nicht verfügbar“ | Kommt bei Remote Development und manchen Linux-Setups vor. **Im Browser öffnen** zeigt dieselben Seiten in deinem Browser. |
| Visual Studio: „Die WebView2-Runtime fehlt“ | Die [WebView2-Runtime](https://go.microsoft.com/fwlink/p/?LinkId=2124703) installieren oder **Im Browser öffnen** nutzen. |
| „Coworkee wurde beendet“ | Der Host-Prozess ist beendet; die Fläche zeigt seine letzten Meldungen, **Neu starten** startet ihn wieder. |
| Ein lokaler Build der CLI | `COWORKEE_CLI` vor dem Start der IDE auf dessen `coworkee.exe` setzen. |
