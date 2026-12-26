# MCP-Server der CLI

`coworkee mcp` startet einen [Model-Context-Protocol](https://modelcontextprotocol.io)-Server über stdio. Ein KI-Agent wie Claude Code oder Claude Desktop kann dann mit dir eine App planen, ihre Spezifikation schreiben, sie anlegen und Module und Entities ergänzen, mit denselben Befehlen, die du selbst eintippen würdest.

Dieser MCP-Server gehört zur Kommandozeile und läuft auf deinem Rechner. Eine erzeugte App hat unter `/mcp` einen eigenen MCP-Endpunkt mit den Tools der App, siehe [KI-Assistent und MCP](../modules/ai.md).

## Registrieren

Die CLI muss als globales Tool installiert sein (`dotnet tool install -g Coworkee.Cli`).

=== "Claude Code"

    ```bash
    claude mcp add coworkee -- coworkee mcp
    ```

=== "Claude Desktop"

    ```json title="claude_desktop_config.json"
    {
      "mcpServers": {
        "coworkee": { "command": "coworkee", "args": ["mcp"] }
      }
    }
    ```

=== "VS Code"

    ```json title=".vscode/mcp.json"
    {
      "servers": {
        "coworkee": { "type": "stdio", "command": "coworkee", "args": ["mcp"] }
      }
    }
    ```

In anderen Clients trägst du denselben Befehl ein: `coworkee` mit dem Argument `mcp`. `coworkee mcp --help` zeigt diese Beispiele.

`coworkee mcp --read-only` bietet nur die Tools an, die nichts ändern: `list_options`, `get_spec_schema`, `get_spec_example`, `validate_spec`, `run_doctor` und `search_docs`. Die anderen werden nicht aufgeführt und lassen sich nicht aufrufen. Das passt für einen Client, der dich beraten, die App aber nicht ändern soll; der [KI-Assistent](assistant.md) startet den Server so, solange *Darf die App ändern* aus ist. Jedes Tool gibt an, ob es nur liest (`ReadOnly` seines `McpServerTool`-Attributs, das Clients als `readOnlyHint` sehen). Fehlt die Angabe, schlägt ein Test fehl.

## Tools

| Tool | Was es tut |
|---|---|
| `list_options` | Die [Optionen](cli.md#optionen) mit Id, Art, Standard, Auswahl, Vor- und Nachteilen und wann man sie wählt; auf Wunsch eine Gruppe |
| `get_spec_schema` | JSON Schema einer [App-Spezifikation](cli.md#app-spezifikationen) |
| `get_spec_example` | Eine vollständige Beispiel-Spezifikation |
| `validate_spec` | Prüft eine Spezifikation und, wenn ein Ordner angegeben ist, auch ihre Logo- und Mediendateien; `warn`-Zeilen nennen Optionen, die ignoriert werden, weil die Option, die sie brauchen, aus ist |
| `create_app` | `coworkee new` aus einer Spezifikation oder aus Name und Optionen, in einem Ordner; `users` fügt Benutzer für die Entwicklung hinzu (`email[:rolle,rolle][:admin]`), die Antwort listet sie mit ihren Passwörtern |
| `add_module` | `coworkee module add` mit Entity, Eigenschaften, Client-Entity und Mapping |
| `add_entity` | `coworkee entity add` |
| `remove_module` | `coworkee module remove`: ein mit `add_module` angelegtes Modul samt seiner Einbindung; `dryRun` listet auf, was sich ändern würde |
| `remove_entity` | `coworkee entity remove` |
| `add_property`, `change_property`, `remove_property` | `coworkee entity property add`, `change`, `remove`: eine Eigenschaft einer erzeugten Entity in allen Dateien; Stellen, die nicht in der erzeugten Form sind, werden aufgelistet, nicht geändert |
| `import_entities` | `coworkee entity import` (Datenbank, OpenAPI oder CSV) |
| `add_migration` | `coworkee migrations add` |
| `add_seed` | `coworkee seed add`: ein [Seed-Contributor](../fundamentals/persistence.md#seed-contributors) im Migrationsprojekt oder einem Modul; es entsteht nur der Code, ausgeführt wird er von den Migrationen |
| `add_option` | `coworkee add` oder, mit `remove`, `coworkee remove`: Optionen einer bestehenden App wie `reports`, `eventBus rabbitMq` oder `languages=fr,it`; `dryRun` liefert den Plan |
| `run_doctor` | `coworkee doctor` |
| `update_packages` | `coworkee update` |
| `search_docs` | Durchsucht diese Dokumentation (den veröffentlichten Suchindex; offline nur die Seitentitel) |

Die Tools, die etwas ändern, starten die CLI als Kindprozess im angegebenen Ordner und geben Exit-Code und Ausgabe zurück, verhalten sich also genau wie die Befehle. Ein abgebrochener Aufruf beendet den Prozess samt allem, was er gestartet hat. `create_app` löst die Dateien einer Spezifikation im angegebenen Ordner auf und lehnt Pfade außerhalb ab. Eine App anzulegen dauert ein paar Minuten, für das Template, den Restore und, wenn nötig, die erste Migration.

## Eine Sitzung

> Leg in C:\work eine Shop-App an: ohne Beispiele, ohne Chat, mit Dateien und dem Theme Forest in unserem Grün #0a7d5a. Sie braucht Kunden (Name, E-Mail) und Bestellungen (Nummer, Summe, Bestelldatum), die Benutzer den ganzen Tag filtern.

Der Agent liest `list_options` und `get_spec_schema`, schreibt eine Spezifikation mit einem Modul `Sales`, markiert `Order` als Client-Entity, prüft sie mit `validate_spec` und ruft `create_app` auf. Danach erweitern `add_entity` und `add_migration` die App auf dieselbe Weise.

Der Server gibt dem Agenten diese Reihenfolge beim Verbinden vor, eine einfache Bitte genügt also.
