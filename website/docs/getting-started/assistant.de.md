# KI-Assistent

Der KI-Assistent lässt ein KI-Programmierwerkzeug, das schon auf deinem Rechner installiert ist, an einer Coworkee-App arbeiten: Claude Code, OpenAI Codex CLI oder Gemini CLI. Jeder Lauf verbindet das Werkzeug mit dem [MCP-Server der CLI](mcp.md); so legt es Module, Entities, Properties, Optionen und Migrationen mit denselben Befehlen an, die du tippen würdest, und schlägt mit `search_docs` in der Doku nach.

!!! note "Dein eigenes Konto und Kontingent"
    Der KI-Assistent bringt keine eigene KI und kein Abo mit. Er startet das Werkzeug, das du installiert hast, angemeldet mit deinem Konto, und jede Antwort zählt gegen dessen Tarif oder API-Kontingent.

Es gibt ihn an drei Stellen:

| Wo | Wie |
|---|---|
| Kommandozeile | `coworkee assistant` startet das Werkzeug mit seiner eigenen Terminal-Oberfläche im Ordner der App |
| [Coworkee Studio](studio.md#ki-assistent) | Der Roboter in der Titelleiste öffnet ein Chat-Panel, beim Entwurf einer neuen App und bei geöffneter App |
| [IDE-Erweiterungen](ide-extensions.md#ki-assistent) | Die Seite *KI-Assistent* im Toolfenster von Visual Studio und Rider |

## Unterstützte Werkzeuge

CLI und Studio finden ein Werkzeug an seinem Programm im `PATH` (unter Windows als `.exe`, `.cmd` oder `.bat`) und in den Ordnern, die seine Installer verwenden (`~/.local/bin`, `~/.claude/local`, der npm-Ordner, `/opt/homebrew/bin`, `/usr/local/bin`). Beim Finden wird es nie gestartet. Installiere eines und melde dich einmal im Terminal darin an:

| Werkzeug | Installation | Wie der KI-Assistent es startet |
|---|---|---|
| [Claude Code](https://code.claude.com/docs/en/setup) | Nativer Installer oder npm | `claude -p --output-format stream-json`, der MCP-Server aus einer temporären Datei mit `--mcp-config` und `--strict-mcp-config`, der Hinweis zu Coworkee mit `--append-system-prompt`, die erlaubten Tools mit `--allowedTools`, die nächste Runde mit `--resume` |
| [OpenAI Codex CLI](https://developers.openai.com/codex/cli) | npm oder Homebrew | `codex exec --json` mit der Sandbox `read-only`, MCP-Server und Hinweis als `-c`-Overrides dieses Laufs, die nächste Runde mit `codex exec resume` |
| [Gemini CLI](https://geminicli.com/docs/get-started/installation/) | npm oder Homebrew | headless mit `--output-format stream-json`; Gemini CLI liest MCP-Server nur aus Einstellungsdateien, deshalb bekommt der Lauf eine temporäre Kopie der System-Einstellungen des Rechners mit dem Coworkee-Server (`GEMINI_CLI_SYSTEM_SETTINGS_PATH`) und `--allowed-mcp-server-names coworkee`; die nächste Runde mit `--resume` |

Die Konfiguration gilt nur für den einen Lauf: In die Einstellungen des Werkzeugs wird nichts geschrieben, deine anderen MCP-Server bleiben, wie sie sind, und die temporären Dateien werden danach gelöscht. Der Prompt geht über die Standardeingabe an das Werkzeug, nie in eine Befehlszeile. Kein Schlüssel und kein Passwort gehen an das Werkzeug; es nutzt seine eigene Anmeldung.

Ollama wird nicht angeboten: Es führt Modelle aus, hat aber keinen eigenen Agenten, der Schritt für Schritt Dateien liest und MCP-Tools aufruft, und eine solche Schleife gehört nicht in die CLI.

## Was das Werkzeug darf

In Studio und IDE läuft das Werkzeug headless, ohne jemanden, der seine Rückfragen beantwortet. Ohne **Darf die App ändern** (Standard) darf es nur die Dateien der App lesen und die Coworkee-Tools aufrufen, die nichts ändern: Der Server läuft als `coworkee mcp --read-only` und bietet nur `list_options`, `get_spec_schema`, `get_spec_example`, `validate_spec`, `run_doctor` und `search_docs` an, `add_module`, `remove_entity`, `add_migration`, `update_packages`, `create_app` und die anderen gibt es für das Werkzeug dann nicht. Alles andere wird abgelehnt, und die Antwort listet es als *Not allowed*. Der Schalter gilt für Dateien und Coworkee-Befehle gleichermaßen. Mit **Darf die App ändern** bekommt das Werkzeug alle Coworkee-Tools und:

| Werkzeug | Zusätzlich |
|---|---|
| Claude Code | Dateien bearbeiten und schreiben, `dotnet`- und `coworkee`-Befehle ausführen (`--permission-mode acceptEdits`) |
| Codex | Im Ordner der App schreiben und Befehle in seiner Sandbox ausführen (`--sandbox workspace-write`) |
| Gemini CLI | Dateien bearbeiten (`--approval-mode auto_edit`) |

Schalter, die die Berechtigungsprüfungen eines Werkzeugs pauschal abschalten (`--dangerously-skip-permissions`, `bypassPermissions`, `danger-full-access`, `yolo`), verwendet der KI-Assistent nie. Mit `coworkee assistant` fragt dich das Werkzeug selbst, wie in jeder anderen Terminal-Sitzung.

## Kommandozeile

```bash
cd Shop
coworkee assistant              # das einzige installierte Werkzeug oder eine Auswahl
coworkee assistant --tool codex
```

Es startet im Ordner der App (dem Ordner mit der `.slnx` im aktuellen oder darüber). Strg+C gehört währenddessen dem Werkzeug. Ist keines installiert, nennt der Befehl die Bezugsquellen und endet mit 1; bei mehreren ohne Terminal für die Frage (Skripte, CI) braucht er `--tool`.

`coworkee` ohne Argumente zeigt im Terminal das Logo und ein kurzes Menü: zuerst den KI-Assistenten, dann neue App, App starten, Coworkee Studio und die Hilfe. Umgeleitet, in CI (`CI` gesetzt) oder ohne Terminal gibt es die Hilfe genau wie bisher aus; das Logo erscheint nie in umgeleiteter Ausgabe, bei `coworkee mcp` oder bei `--json`. `NO_COLOR` schaltet seine Farben ab, Terminals unter 60 Spalten bekommen ein kleines.

![coworkee ohne Argumente im Terminal: das Logo, das Menü und die Eingabeaufforderung](../assets/screenshots/cli-menu-wide.webp){ width=620 }

In einem Terminal unter 60 Spalten ist das Logo das kleine:

![Dasselbe in einem Terminal mit 50 Spalten](../assets/screenshots/cli-menu-narrow.webp){ width=360 }

Ohne installiertes Werkzeug:

![coworkee assistant ohne installiertes Werkzeug: wo man eines bekommt](../assets/screenshots/cli-assistant-none.webp){ width=620 }

## Studio und IDE

![Das Assistenten-Panel im Coworkee Studio: die Antwort mit den Werkzeugaufrufen darüber](../assets/screenshots/studio-assistant-light-de.webp)

![Die Seite Assistent im Werkzeugfenster von Visual Studio und Rider](../assets/screenshots/ide-assistant-light.webp)

Ein Lauf zeigt die Antwort, während sie hereinkommt, mit jedem Tool-Aufruf darüber (`list_options Modules`, `add_module Sales`, eine gelesene Datei). **Abbrechen** beendet das Werkzeug mit allem, was es gestartet hat, **Neue Unterhaltung** fängt von vorn an; sonst setzt jede Frage die Unterhaltung fort.

- Bei geöffneter App arbeitet das Werkzeug im Ordner der App. Hat der Lauf Dateien der App geändert und ist sie noch zu sehen, liest Studio sie neu ein, sodass Übersicht oder Assistent die Module und Optionen zeigen, wie sie jetzt sind; hält der Assistent eigene, noch nicht übernommene Änderungen, fragt Studio vorher (**App neu einlesen** oder **Meine Änderungen behalten**). In der IDE werden Projekte neu geladen, die der Lauf hinzugefügt oder geändert hat. Es läuft immer nur ein Lauf, auch wenn die IDE in mehreren Fenstern offen ist.
- Beim Entwurf einer neuen App im Studio bekommt das Werkzeug die aktuelle Spezifikation als `spec.json` in einem neuen temporären Ordner je Unterhaltung (unter Linux und macOS nur für dich lesbar, gelöscht mit einer neuen Unterhaltung und beim Schließen von Studio) und antwortet mit einer geänderten Spezifikation als `json`-Block; der Assistent übernimmt sie. Die App anlegen oder Dateien ändern kann es dann nicht, was auch der Schalter sagt (Server nur lesend, keine Datei-Werkzeuge): Das bleibt **App anlegen** im Studio.
- Schließt du Studio, endet ein laufendes Werkzeug mit allem, was es gestartet hat (darunter `coworkee mcp`), und seine temporären Dateien werden gelöscht.
