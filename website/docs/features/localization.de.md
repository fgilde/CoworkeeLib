---
title: "Lokalisierung und maschinelle Übersetzung für Blazor"
description: "Coworkee liefert Oberfläche, Kontoseiten und Mails in 23 Sprachen, Administratoren schalten Sprachen zur Laufzeit zu, den Rest übersetzt ein Dienst."
---

# Lokalisierung

Die eigenen Seiten zu übersetzen ist der kleinere Teil der Arbeit. Der größere ist alles, was du nicht selbst geschrieben hast: die Tabelle, ihre Filter, die Anmeldeseiten, die Mail mit dem Link zum Zurücksetzen des Passworts.

Coworkee bringt diese Texte in 23 Sprachen mit. Sprachen und Übersetzungen liegen in der Datenbank. Ein Administrator kann also im laufenden Betrieb eine Sprache einschalten oder eine Formulierung korrigieren, und was dann noch fehlt, ergänzt ein Übersetzungsdienst.

## Die 23 Sprachen

Arabisch, Bulgarisch, Chinesisch (vereinfacht), Dänisch, Deutsch, Englisch, Französisch, Griechisch, Indonesisch, Italienisch, Japanisch, Khmer, Koreanisch, Kroatisch, Niederländisch, Polnisch, Portugiesisch (Brasilien), Russisch, Schwedisch, Spanisch, Tschechisch, Türkisch und Ukrainisch. Das gilt für die Seiten und Komponenten der Module, die Kontoseiten des Auth-Servers und die Mail-Vorlagen.

Schlüssel jedes Textes ist der englische Wortlaut, eine englische Datei musst du also nicht pflegen; die übrigen 22 Sprachen kommen als Übersetzungsdateien mit. Eine frische Installation bietet Englisch und Deutsch an, alle anderen Sprachen schaltest du auf der Seite *Sprachen* zu. Willst du gleich mit einer anderen Auswahl starten, gib sie der CLI mit:

```bash
coworkee new Shop --languages en,de,fr --default-language de
```

Dieselben Werte landen in `Coworkee:Localization` in der `appsettings.json`. Dort kannst du jede Kultur eintragen, nicht nur die 23. Gibt es für eine Kultur keine mitgelieferten Texte, wird sie beim ersten Start maschinell übersetzt.

Das Sprachmenü der App-Leiste, die Seite *Sprachen* und die Sprach-Chips der Mail-Vorlagen zeigen jede Sprache mit einer Flagge. Sie steht für die eigene Region der Kultur (`de-AT` → Österreich) oder, wenn es keine gibt, für das übliche Land der Sprache (`en` → Vereinigtes Königreich, `pt` → Brasilien, weil die mitgelieferten portugiesischen Texte brasilianisch sind). Ein anderes Land pro Sprache legst du auf dem Client fest:

```csharp
builder.Services.AddCoworkeeClient(baseAddress, o => o.LanguageRegions["en"] = "US");
```

## Texte zur Laufzeit ändern

![Die Seite Sprachen mit nach Sprache gruppierten Kulturen, jede mit Schalter, die Standardsprache mit Stern markiert](../assets/screenshots/languages-light.webp){ .shot loading=lazy }

*Sprachen* zeigt jede Kultur, nach Sprache gruppiert. Schaltest du eine ein, werden ihre fehlenden Texte übersetzt. Schaltest du sie aus, wechseln ihre Benutzer mit einem kurzen Hinweis zur Standardsprache. Offene Browser bekommen die Änderung über die Realtime-Verbindung mit.

*Übersetzungen* zeigt jeden Schlüssel mit dem mitgelieferten und dem bearbeiteten Text je Sprache. Eine Änderung dort hat Vorrang vor der Bibliothek und den JSON-Dateien deiner App und braucht kein Deployment. Fragt eine Seite einen Schlüssel ab, für den es keine Übersetzung gibt, meldet ihn der Client, und er erscheint auf derselben Seite. Das hilft, wenn eine neue Maske schnell fertig werden musste. Für beide Seiten brauchst du `Localization.Manage`.

In deinen eigenen Razor-Komponenten injizierst du `CoworkeeLocalizer` und verwendest den englischen Text als Schlüssel:

```razor
@inject CoworkeeLocalizer L
<MudButton>@L["Save"]</MudButton>
<MudText>@L["Delete {0}? This cannot be undone.", brand.Name]</MudText>
```

Willst du einen Bibliothekstext in der App anders formulieren, kopiert `coworkee texts export --lang de --keys "Filter*"` die passenden Schlüssel in die `Localization/de.json` deiner App. Vorhandene Einträge bleiben dabei erhalten. Du kannst den Befehl also nach einem Update erneut ausführen, ohne deine Formulierungen zu verlieren.

## Maschinelle Übersetzung

Ein fehlender Text geht an einen Übersetzungsdienst, sobald die Sprache eingeschaltet wird, nach jedem Start oder wenn ein Administrator auf *Sprachen* auf die Schaltfläche klickt. Platzhalter wie `{0}` sind geschützt; ein Ergebnis, dem einer fehlt, wird verworfen. Das Ergebnis wird wie eine Änderung von Hand gespeichert. Du siehst es also unter *Übersetzungen*, und jeder mit der Berechtigung kann es korrigieren.

| Dienst | Kosten | Hinweis |
|---|---|---|
| LibreTranslate | kostenlos, Open Source | läuft als Container; Standard neuer Apps |
| MyMemory | kostenlos | 5.000 Zeichen am Tag, 50.000 mit Kontakt-E-Mail |
| DeepL | 500.000 Zeichen im Monat frei | Schlüssel mit `:fx` am Ende nutzen die Free-API |
| Azure AI Translator | 2 Millionen Zeichen im Monat frei | über 100 Sprachen |
| Google Cloud Translation | etwa 500.000 Zeichen im Monat frei | Basic (v2) |
| KI | pro Token | Anbieter und Modell des [KI-Assistenten](../modules/ai.md) |

Im Aspire-AppHost fügst du LibreTranslate mit einer Zeile hinzu. Der Container lädt nur die Modelle der genannten Sprachen und legt sie in einem Volume ab, das sich alle Apps auf dem Rechner teilen (der erste Start lädt sie herunter, das dauert einen Moment):

```csharp title="AppHost.cs"
builder.AddCoworkeeApp("myapp", options => options.UseLibreTranslate(["en", "de", "fr", "es", "it"]));
```

Für die Dienste mit Schlüssel gibt es `UseTranslation`. Ohne AppHost sind das ganz normale Einstellungen wie `Localization.TranslationProvider` und `Localization.TranslatorKey`.

Wenn du der Bibliothek eine Sprache hinzufügst, führ `build/localization-check.ps1 -Lang fr` aus. Das Skript gleicht die Sprache mit den deutschen Dateien ab, bis hin zu Platzhaltern und den Tags in den Mail-Vorlagen, und endet mit einem Exit-Code ungleich 0, wenn etwas nicht passt.

**Stand:** 21 der 23 Sprachen sind neu und wurden stichprobenartig geprüft, nicht von Muttersprachlern; am unsichersten sind Khmer und Arabisch. Schaltest du später eine Sprache ein, die nicht in der Liste von `UseLibreTranslate` steht, erweitere die Liste und starte den AppHost neu.

Referenz: [Lokalisierung](../modules/localization.md), [Einstellungen der maschinellen Übersetzung](../modules/localization.md#maschinelle-ubersetzung), [`coworkee texts export`](../modules/localization.md#bibliothekstexte-andern).
