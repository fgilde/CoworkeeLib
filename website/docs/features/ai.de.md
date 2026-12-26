---
title: "KI-Assistent und MCP-Server für .NET-Anwendungen"
description: "Ein KI-Assistent in deiner ASP.NET-Core- und Blazor-App, der über Tools mit den Berechtigungen des Benutzers arbeitet, 14 Modell-Anbieter und ein MCP-Server unter /mcp."
---

# KI-Assistent und MCP

![Assistentenfenster mit der Liste der Unterhaltungen und einer Antwort mit Tool-Chips](../assets/screenshots/mcp-ai-window-dark.png){ .shot loading=lazy }

Benutzer mit `Ai.Chat` öffnen den Assistenten über die Schaltfläche unten rechts (oder mit `Strg+I`). Er antwortet als der angemeldete Benutzer und nutzt dieselben Requests wie die Oberfläche, sieht und ändert also genau das, was diese Person sehen und ändern darf. Die Chips unter einer Antwort zeigen, welche Tools er aufgerufen hat.

## Tools sind deine vorhandenen Requests

Du musst keine eigene Tool-Schicht pflegen. Jeder Request eines Moduls, der ein `Result` liefert und `[RequiresPermission]` oder `[AiTool]` trägt, wird zum Tool. Die `[Description]` erklärt dem Modell, was er tut, der Request-Typ ist das Eingabeschema:

```csharp
[RequiresPermission(CatalogPermissions.Brands.View)]
[Description("Lists brands, optionally filtered by name.")]
public sealed record GetBrandsQuery(string? Search) : IQuery<Result<IReadOnlyList<BrandDto>>>;
```

Mit `[AiTool(Exclude = true)]` bleibt ein Request draußen. Das bietet sich für alles an, was Berechtigungen ändert. Mit dem OData-Modul kommen `list_data_sets` und `query_data` dazu, die jedes registrierte Entity-Set lesen, mit denselben Zeilenfiltern wie die Tabellen. In der Demo beantwortet der Assistent damit Fragen zu den 100.000 Aufträgen, ohne dass jemand ein Tool dafür geschrieben hat.

Trägt ein Request mehrere `[RequiresPermission]`-Attribute, braucht der Benutzer alle davon, um das Tool zu nutzen. Module bringen auf demselben Weg eigene Tools mit, etwa `global_search` über die [globale Suche](../web/global-search.md) und `generate_report`, das einen [Bericht aus einer Beschreibung](../modules/reporting.md#einen-bericht-mit-ki-erstellen) baut.

Abfragen laufen sofort. Commands warten auf deine Bestätigung:

![Der Assistent wartet auf Bestätigung, bevor er einen destruktiven Command ausführt](../assets/screenshots/mcp-ai-confirm-light.png){ .shot loading=lazy }

Das Fenster zeigt, was der Assistent ausführen will, mit maskierten Geheimnissen, und erst dein Klick auf *Ausführen* startet es. Text, den jemand in einen Datensatz oder in den Chat geschmuggelt hat, kann deshalb nichts von allein ändern. Ein wartender Aufruf liegt verschlüsselt auf dem Server und läuft höchstens einmal, auch wenn zwei Tabs gleichzeitig klicken.

Antworten kommen als Markdown, das für die Anzeige entschärft ist: Rohes HTML erscheint als Text, Bilder werden zu Links, und externe Links verlieren ihre Query, damit sie keine Daten hinaustragen.

**Stand:** Bei mehreren API-Instanzen brauchen wartende Assistenten-Aufrufe einen gemeinsamen Data-Protection-Schlüsselring, und die Sperre, die zwei gleichzeitige Antworten für denselben Benutzer verhindert, gilt nur pro Instanz.

## Der Assistent führt dich durch die App

Frag „Wo ändere ich die Farben?“, und der Assistent öffnet das Menü und setzt eine Markierung auf *Themes*, mit einer kurzen Erklärung und *Verstanden*. „Nur die Produkte von Werkbank“ setzt die Facetten der offenen Liste. „Zeig mir, wie ich ein Produkt anlege“ öffnet den Anlegen-Dialog vorausgefüllt, und du speicherst selbst. „Leg ein Produkt an“ legt es an (nach deiner Bestätigung) und öffnet das Ergebnis.

Der Assistent findet jede Seite, die du öffnen darfst, auch Detailseiten. Auf eine andere Seite wechselt er nur, wenn du darum gebeten hast; sonst bietet er eine Schaltfläche *Dorthin* an.

![Markierung des Assistenten auf einem Menüeintrag](../assets/screenshots/ai-guide-coach-mark-light.webp){ .shot loading=lazy }

Das funktioniert in jeder App ohne eigenen Code. Mit `[EntityPage]` an einem DTO verlinken angelegte Datensätze auf ihre Seite, und mit `GuideAnchor` markierst du eigene Stellen ([Den Nutzer führen](../modules/ai.md#den-nutzer-fuhren)).

## In Chats

Schreib `@AI` in einen Chat mit anderen Personen, um dort den Assistenten zu fragen. Er antwortet im Chat für alle, mit den Berechtigungen der Person, die ihn erwähnt hat. Deine eigenen KI-Chats stehen in der Chatliste neben den Chats mit Personen. Auch sie öffnen sich als Panels, und du kannst Dateien anhängen ([Chat](../modules/chat.md#der-assistent-im-chat)).

![Der Assistent antwortet in einem Chat mit mehreren Personen](../assets/screenshots/chat-ai-mention-light.webp){ .shot }

## 14 Anbieter, zur Laufzeit umschaltbar

Das Modell steckt hinter `IChatClient` aus `Microsoft.Extensions.AI`. Host-Admins wählen es unter **Administration > System > KI**. Schon die nächste Nachricht nutzt es, ohne Neustart.

| Anbieter | Id | | Anbieter | Id |
|---|---|---|---|---|
| Anthropic (Standard) | `anthropic` | | Groq | `groq` |
| OpenAI | `openAI` | | DeepSeek | `deepSeek` |
| Azure OpenAI | `azureOpenAI` | | xAI Grok | `xai` |
| Google Gemini | `gemini` | | Together AI | `together` |
| OpenRouter | `openRouter` | | Fireworks AI | `fireworks` |
| Mistral | `mistral` | | Ollama (lokal) | `ollama` |
| Eigener, OpenAI-kompatibel | `openAICompatible` | | LM Studio (lokal) | `lmStudio` |

Der Schlüssel wird verschlüsselt gespeichert und nie an den Browser zurückgegeben. *Verbindung testen* schickt einen kurzen Prompt und eine Probe für Tool-Aufrufe. Mach das, bevor du am Framework zweifelst: Kleine lokale Modelle rufen Tools weniger zuverlässig auf. Eigene Funktionen, etwa eine Schaltfläche für Zusammenfassungen, holen sich mit `AiConnections.CreateClientAsync` einen Client auf derselben Verbindung.

## Die App als MCP-Server

Jede App stellt ihre Tools außerdem unter `/mcp` per Streamable HTTP bereit. Claude Desktop, Claude Code, VS Code oder Cursor verbinden sich mit einem persönlichen API-Schlüssel und handeln als dessen Besitzer; ein KI-Anbieter ist dafür nicht nötig.

```bash
claude mcp add --transport http myapp https://myapp.example/mcp --header "Authorization: Bearer cwk_..."
```

Schlüssel legst du unter *Konto > API-Schlüssel* an, mit einer Laufzeit von 7 bis 365 Tagen und einem Teil deiner eigenen Berechtigungen. Der Server speichert nur einen SHA-256-Hash und prüft bei jeder Anfrage die aktuellen Berechtigungen des Benutzers. `tools/list` zeigt nur, was der Aufrufer nutzen darf, Commands sind als destruktiv markiert, damit der Client vorher nachfragt, und jeder Aufruf landet im Audit der KI-Tool-Aufrufe.

Die CLI hat mit `coworkee mcp` einen eigenen MCP-Server für den Schritt davor: Ein Agent auf deinem Rechner schreibt und prüft die Spezifikation einer App, legt sie an und ergänzt Module und Entities mit denselben Befehlen, die du tippen würdest.

Referenz: [KI-Assistent und MCP](../modules/ai.md), [MCP-Server der App](../modules/mcp.md), [API-Schlüssel](../security/api-keys.md), [MCP-Server der CLI](../getting-started/mcp.md).
