# KI-Assistent

Der KI-Assistent lässt ein KI-Programmierwerkzeug, das schon auf deinem Rechner installiert ist, an einer Coworkee-App arbeiten: Claude Code, OpenAI Codex CLI oder Gemini CLI. Bei jedem Lauf verbindet er das Werkzeug mit dem [MCP-Server der CLI](mcp.md). Es legt dann Module, Entities, Eigenschaften, Optionen und Migrationen mit denselben Befehlen an, die du selbst eintippen würdest, und schlägt mit `search_docs` in der Doku nach.

!!! note "Dein eigenes Konto und Kontingent"
    Der KI-Assistent bringt keine eigene KI und kein Abo mit. Er startet das Werkzeug, das du installiert hast, angemeldet mit deinem Konto, und jede Antwort geht von deinem Tarif oder API-Kontingent dort ab.

Du kannst ihn an drei Stellen nutzen:

| Wo | Wie |
|---|---|
| Kommandozeile | `coworkee assistant` startet das Werkzeug mit seiner eigenen Terminal-Oberfläche im Ordner der App |
| [Coworkee Studio](studio.md#ki-assistent) | Der Roboter in der Titelleiste öffnet ein Chat-Panel, sowohl beim Entwurf einer neuen App als auch bei einer geöffneten |
| [IDE-Erweiterungen](ide-extensions.md#ki-assistent) | Die Seite *KI-Assistent* im Toolfenster von Visual Studio und Rider |

## Unterstützte Werkzeuge

CLI und Studio suchen das Programm eines Werkzeugs im `PATH` (unter Windows als `.exe`, `.cmd` oder `.bat`) und in den Ordnern, die die Installer verwenden (`~/.local/bin`, `~/.claude/local`, der npm-Ordner, `/opt/homebrew/bin`, `/usr/local/bin`). Gestartet wird es dabei nicht. Installiere eines und melde dich darin einmal im Terminal an:

| Werkzeug | Installation | Wie der KI-Assistent es startet |
|---|---|---|
| [Claude Code](https://code.claude.com/docs/en/setup) | Nativer Installer oder npm | `claude -p --output-format stream-json`, der MCP-Server aus einer temporären Datei mit `--mcp-config` und `--strict-mcp-config`, der Hinweis zu Coworkee mit `--append-system-prompt`, die erlaubten Tools mit `--allowedTools`, die nächste Runde mit `--resume` |
| [OpenAI Codex CLI](https://developers.openai.com/codex/cli) | npm oder Homebrew | `codex exec --json` mit der Sandbox `read-only`, MCP-Server und Hinweis als `-c`-Overrides dieses Laufs, die nächste Runde mit `codex exec resume` |
| [Gemini CLI](https://geminicli.com/docs/get-started/installation/) | npm oder Homebrew | headless mit `--output-format stream-json`; Gemini CLI liest MCP-Server nur aus Einstellungsdateien, deshalb bekommt der Lauf eine temporäre Kopie der System-Einstellungen des Rechners mit dem Coworkee-Server (`GEMINI_CLI_SYSTEM_SETTINGS_PATH`) und `--allowed-mcp-server-names coworkee`; die nächste Runde mit `--resume` |

Die Konfiguration gilt nur für den einen Lauf: In die Einstellungen des Werkzeugs wird nichts geschrieben, deine anderen MCP-Server bleiben, wie sie sind, und die temporären Dateien werden danach gelöscht. Der Prompt geht über die Standardeingabe an das Werkzeug, nie in eine Befehlszeile. Kein Schlüssel und kein Passwort gehen an das Werkzeug; es nutzt seine eigene Anmeldung.

Ollama wird nicht angeboten: Es führt Modelle aus, hat aber keinen eigenen Agenten, der Schritt für Schritt Dateien liest und MCP-Tools aufruft, und eine solche Schleife selbst zu bauen, ist nicht Aufgabe der CLI.

## Was das Werkzeug darf

In Studio und IDE läuft das Werkzeug headless, es ist also niemand da, der seine Rückfragen beantwortet. Was es darf, legt deshalb ein Schalter fest: **Darf die App ändern**. Er gilt für Dateien und Coworkee-Befehle gleichermaßen.

Ist der Schalter aus (Standard), darf das Werkzeug nur die Dateien der App lesen und die Coworkee-Tools aufrufen, die nichts ändern. Der Server läuft dann als `coworkee mcp --read-only` und bietet nur `list_options`, `get_spec_schema`, `get_spec_example`, `validate_spec`, `run_doctor` und `search_docs` an; `add_module`, `remove_entity`, `add_migration`, `update_packages`, `create_app` und die anderen gibt es für das Werkzeug nicht. Alles andere, was es versucht, wird abgelehnt und steht in der Antwort als *Not allowed*.

Ist **Darf die App ändern** an, bekommt das Werkzeug alle Coworkee-Tools und darf zusätzlich Folgendes:

| Werkzeug | Zusätzlich |
|---|---|
| Claude Code | Dateien bearbeiten und schreiben, `dotnet`- und `coworkee`-Befehle ausführen (`--permission-mode acceptEdits`) |
| Codex | Im Ordner der App schreiben und Befehle in seiner Sandbox ausführen (`--sandbox workspace-write`) |
| Gemini CLI | Dateien bearbeiten (`--approval-mode auto_edit`) |

Schalter, die die Berechtigungsprüfungen eines Werkzeugs pauschal abschalten (`--dangerously-skip-permissions`, `bypassPermissions`, `danger-full-access`, `yolo`), verwendet der KI-Assistent nie. Bei `coworkee assistant` fragt dich das Werkzeug selbst, wie in jeder anderen Terminal-Sitzung.

## Kommandozeile

```bash
cd Shop
coworkee assistant              # das einzige installierte Werkzeug oder eine Auswahl
coworkee assistant --tool codex
```

Der Befehl startet das Werkzeug im Ordner der App (dem aktuellen Ordner oder dem nächsten darüber mit einer `.slnx`). Solange es läuft, geht Strg+C an das Werkzeug. Ist keines installiert, sagt der Befehl, wo du eines bekommst, und endet mit 1. Sind mehrere installiert und gibt es kein Terminal für die Rückfrage (Skripte, CI), braucht er `--tool`.

`coworkee` ohne Argumente zeigt im Terminal das Logo und ein kurzes Menü: zuerst den KI-Assistenten, dann neue App, App starten, Coworkee Studio und die Hilfe. Bei umgeleiteter Ausgabe, in CI (`CI` gesetzt) oder ohne Terminal gibt der Befehl stattdessen die Hilfe aus. In umgeleiteter Ausgabe, bei `coworkee mcp` und bei `--json` erscheint das Logo nie. `NO_COLOR` schaltet seine Farben ab.

![coworkee ohne Argumente im Terminal: das Logo, das Menü und die Eingabeaufforderung](../assets/screenshots/cli-menu-wide.webp){ width=620 }

Terminals mit weniger als 60 Spalten bekommen ein kleines Logo:

![Dasselbe in einem Terminal mit 50 Spalten](../assets/screenshots/cli-menu-narrow.webp){ width=360 }

Wenn kein Werkzeug installiert ist:

![coworkee assistant ohne installiertes Werkzeug: wo man eines bekommt](../assets/screenshots/cli-assistant-none.webp){ width=620 }

## Studio und IDE

![Das Assistenten-Panel im Coworkee Studio: die Antwort mit den Werkzeugaufrufen darüber](../assets/screenshots/studio-assistant-light-de.webp)

![Die Seite KI-Assistent im Toolfenster von Visual Studio und Rider](../assets/screenshots/ide-assistant-light.webp)

Während eines Laufs erscheint die Antwort Stück für Stück, darüber jeder Tool-Aufruf (`list_options Modules`, `add_module Sales`, eine gelesene Datei). **Abbrechen** beendet das Werkzeug und alles, was es gestartet hat. Jede Frage setzt die Unterhaltung fort, bis du **Neue Unterhaltung** wählst.

- Bei geöffneter App arbeitet das Werkzeug im Ordner der App. Hat der Lauf Dateien der App geändert und ist sie noch zu sehen, liest das Studio sie neu ein, damit Übersicht oder Assistent die aktuellen Module und Optionen zeigen. Hast du im Assistenten Änderungen, die noch nicht übernommen sind, fragt das Studio vorher (**App neu einlesen** oder **Meine Änderungen behalten**). In der IDE werden Projekte neu geladen, die der Lauf hinzugefügt oder geändert hat. Es gibt immer nur einen Lauf zur gleichen Zeit, auch wenn die IDE in mehreren Fenstern offen ist.
- Beim Entwurf einer neuen App im Studio bekommt das Werkzeug die aktuelle Spezifikation als `spec.json` und antwortet mit einer geänderten Spezifikation als `json`-Block, die der Assistent übernimmt. Die Datei liegt für jede Unterhaltung in einem neuen temporären Ordner (unter Linux und macOS nur für dich lesbar, gelöscht, sobald du eine neue Unterhaltung beginnst oder das Studio schließt). Die App anlegen oder Dateien ändern kann das Werkzeug hier nicht, egal, wie der Schalter steht (Server nur lesend, keine Datei-Werkzeuge): Die App legst du selbst mit **App anlegen** an.
- Schließt du Studio, wird ein laufendes Werkzeug samt allem beendet, was es gestartet hat (auch `coworkee mcp`), und seine temporären Dateien werden gelöscht.
