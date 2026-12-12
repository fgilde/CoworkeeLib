# KI-Assistent und MCP

`Coworkee.Ai` lässt ein Sprachmodell (Claude, GPT, ein lokales Modell über Ollama, ...) mit der App über dieselben Requests arbeiten, die auch die Oberfläche nutzt. Jedes Werkzeug ist ein Dispatcher-Request; Berechtigungen, Validierung und Audit gelten für den Assistenten genau wie für einen Menschen.

Neue Apps haben es (Option `ai` in Template und CLI, standardmäßig an); von Hand hängt ein Modul von `CoworkeeAiModule` ab (es braucht das Settings-Modul). Es bringt die Tabellen `cw.AiToolCalls` (Werkzeug-Audit), `cw.AiChatSessions` und `cw.AiChatMessages` (Unterhaltungen) mit: Migration anlegen. Mit dem Modul [Aufbewahrung](retention.md) legen `ai-tool-calls` und `ai-sessions` fest, wie lange sie bleiben.

## Werkzeuge

```csharp
services.AddAiTool<SearchAssetsQuery>("search_assets", "Finds assets by text, folder and tags.");
services.AddAiTool<TagAssetsCommand>("tag_assets", "Adds tags to assets.");
```

Auch ohne Registrierung wird jeder Request eines geladenen Moduls zum Werkzeug, der ein `Result` liefert und `[RequiresPermission]` oder `[AiTool]` trägt. Sein Name ist der Typname in Snake Case ohne `Command` oder `Query` (`GetBrandsQuery` → `get_brands`) oder `[AiTool(Name = ...)]`; seine Beschreibung ist `[AiTool("...")]`, sonst `[Description]`. `[AiTool(Exclude = true)]` hält einen Request heraus, zum Beispiel einen, der Berechtigungen ändert; Requests mit einer `Stream`- oder Datei-Eigenschaft sind nie Werkzeuge. Ein mit `AddAiTool` registrierter Request geht dem gefundenen vor.

```csharp
[RequiresPermission(CatalogPermissions.Brands.View)]
[Description("Lists brands, optionally filtered by name.")]
public sealed record GetBrandsQuery(string? Search) : IQuery<Result<IReadOnlyList<BrandDto>>>;
```

Ein Benutzer bekommt die Werkzeuge nur mit `Ai.Chat` und jedes Werkzeug nur mit jeder Berechtigung, die seine `[RequiresPermission]`-Attribute nennen (bei mehreren Attributen: alle). Der Request-Typ wird zum Eingabeschema des Werkzeugs, das `Result` zu seiner Ausgabe, geformt von den Response-Filtern wie die Antworten der API und nach 20.000 Zeichen gekürzt. Fehler erreichen das Modell als Meldungen, auf die es reagieren kann.

Die Bibliothek bringt diese Werkzeuge mit:

| Werkzeug | Modul | |
|---|---|---|
| `list_data_sets` | OData | die Entity-Sets, die der Benutzer lesen darf, mit Name und Typ jedes Felds und den Feldern mit Index (`indexed`) |
| `query_data` | OData | Zeilen eines Sets mit `filter`, `orderBy`, `select`, `top` (1 bis 50, Standard 20) und `skip`: Berechtigungen, Zeilenfilter, ausgeblendete Eigenschaften und [Abfragegrenzen](../web/odata.md) der Tabellen gelten |
| `global_search` | OData | die [globale Suche](../web/global-search.md) über jede Art von Datensatz, die der Benutzer lesen darf (`query`, `types`, `limit` 1 bis 50 pro Anbieter) |
| `generate_report` | Reporting | baut mit dem KI-Modell der App eine Berichtsdefinition aus einer Beschreibung (`Reports.Manage`); `create_report` und `update_report` speichern sie, siehe [Bericht mit KI erstellen](reporting.md#einen-bericht-mit-ki-erstellen) |

Weitere Requests der Module (Benutzer, Rollen, Berichte, ...) sind nach der Regel oben Werkzeuge.

`query_data` liest die Schlüssel der passenden Zeilen einmal, in der gewünschten Reihenfolge, und nimmt Gesamtzahl und Seite daraus; die Zeilen der Seite werden dann per Schlüssel gelesen, mit allen Filtern. Ein Filter, den kein Index bedient, liest die Tabelle so einmal statt einmal für die Zählung und noch einmal für die Seite: Auf einer Tabelle mit 6,9 Millionen Zeilen sanken die gelesenen Seiten von 1,4 auf 0,7 Millionen. Es liest höchstens `Coworkee:OData:KeyedRowLimit` Schlüssel (Standard 50.000, die Einstellung der [per Schlüssel gelesenen Listen](../web/odata.md#listen-nach-schlussel); `0` schaltet es ab): Bei mehr passenden Zeilen hört es nach einem Schlüssel mehr auf, zählt sie wie bisher und liest die Seite per Schlüssel, solange sie unter den gelesenen Schlüsseln liegt, sonst wie bisher. Die Antwort ist in jedem Fall dieselbe.

`list_data_sets` nennt die `indexed`-Felder jedes Sets: die erste Eigenschaft jedes Schlüssels und Index im EF-Modell des Sets (ein gefilterter Index bedient nur Abfragen mit seinem Filter und bleibt weg) und die, die das Set mit `IndexedFields` angibt. Die Werkzeugbeschreibungen sagen dem Modell, möglichst auf ihnen zu filtern und zu sortieren, denn ein Filter auf einem anderen Feld liest die ganze Tabelle. Eine Tabelle einer fremden Datenbank, deren EF-Mapping einige ihrer Indizes nicht enthält, gibt sie am Set an:

```csharp
services.AddODataEntity<Shipment>("Shipments", ShipmentPermissions.View, o => o.IndexedFields(s => s.HouseBill, s => s.UpdatedAt));
```

Felder, die der Benutzer nicht lesen darf, fehlen in `indexed` wie in den Feldern.

## Das Assistenten-Fenster

- **Assistenten-Fenster** für Benutzer mit `Ai.Chat`: ein Knopf unten rechts (oder wo die [Anzeige](#wo-der-assistent-erscheint) ihn hinlegt, und immer `Strg+I`) öffnet einen Chat mit den Werkzeugen aller Module, als angemeldeter Benutzer. Es gibt ihn klein, groß oder als Vollbild, auf Telefonen immer als Vollbild; er fehlt, solange der Assistent nicht aktiv ist oder dem Benutzer `Ai.Chat` fehlt. Die alte Route `/assistant` öffnet das Fenster.
- **Unterhaltungen** bleiben pro Benutzer auf dem Server: benannt nach der ersten Nachricht (scheitert die erste Nachricht, bleibt der Titel *Neue Unterhaltung*), in der Seitenleiste umbenannt, gelöscht und durchsucht, live in jedem offenen Tab und Teil von Export und Löschung der personenbezogenen Daten.
- **Gestreamte Antworten** erscheinen, während sie entstehen, als Markdown, das weder Markup noch Daten trägt: rohes HTML erscheint als Text, Bilder werden zu Links. Links zu anderen Sites verlieren Query und Fragment und zeigen ihren Host, App-Links bleiben, wie sie sind, Mail-Links behalten nur die Adresse, andere Schemata führen nirgendwohin; ein untergeschobener Link trägt so keine Daten hinaus.
- **Werkzeug-Chips** unter jeder Antwort zeigen, was der Assistent getan hat; mit `AssistantLinks` verlinken sie auf das, was er angelegt oder geändert hat:

    ```csharp
    builder.Services.AddCoworkeeClient(baseAddress, options =>
        options.AssistantLinks["add_edit_product"] = "/catalog/products/{id}");
    ```

- **[MCP-Server](mcp.md)** unter `/mcp` mit denselben Werkzeugen, für Claude Desktop, Claude Code, VS Code, Cursor und andere MCP-Clients, angemeldet mit einem [API-Schlüssel](../security/api-keys.md).
- **Werkzeug-Audit** für Benutzer mit `Ai.Audit` (*Administration > Monitoring > KI-Werkzeugaufrufe*, `/cw/admin/ai-tool-calls`, OData-Set `AiToolCalls`): jeder Aufruf mit seiner Eingabe (Werte, die nach Geheimnissen aussehen, maskiert, nach 4.000 Zeichen gekürzt), Erfolg oder Fehler, Dauer, Benutzer, Kanal (`chat`, `chat-local` für [Abfragen, die der Browser beantwortet hat](#antworten-aus-den-lokalen-daten-des-browsers), oder `mcp`) und API-Schlüssel; die Ausgabe wird nicht gespeichert.
- Queries laufen sofort. Jedes Command, das Daten ändert, wartet: das Fenster zeigt genau, was der Assistent ausführen will (Eingaben, die nach Geheimnissen aussehen, maskiert), mit *Ausführen* und *Abbrechen*, destruktive hervorgehoben, und erst der Klick des Benutzers führt es aus. Ein Produkt per Chat anlegen kostet einen Klick. Text, der in Daten oder in der Unterhaltung untergeschoben wurde, kann so nie eigenmächtig etwas ändern. Eine neue Nachricht verwirft einen wartenden Aufruf.
- Ein wartender Aufruf wird mit ASP.NET Data Protection verschlüsselt gespeichert (den Schlüsselbund zwischen API-Instanzen teilen), nur einmal entschieden, auch wenn zwei Tabs gleichzeitig klicken, und läuft nie zweimal.

Das Fenster spricht mit `/api/v1/ai`: `GET status`, `GET tools` (die Werkzeuge des Benutzers), `GET|POST sessions` (`?search=`; eine neue Unterhaltung darf ihre eigene `id` mitbringen, die die Chatseite für einen Entwurf vor der ersten Nachricht nutzt; eine schon vorhandene Id antwortet mit `409`), `GET|PUT|DELETE sessions/{id}` sowie `POST sessions/{id}/messages` und `POST sessions/{id}/confirm`, die mit `application/x-ndjson` antworten: ein `AiStreamEvent` pro Zeile, `delta` (Text), `tool` (ein Werkzeugaufruf), `client_action` (`Action`: Aufruf-ID, Name und JSON-Argumente für den Client), `client_query` (eine Abfrage, die der Client aus seiner [lokalen Kopie](#antworten-aus-den-lokalen-daten-des-browsers) beantworten darf, beantwortet mit `POST sessions/{id}/client-results`), dann `done` (die gespeicherte Nachricht) oder `error`. Die Antwort läuft zu Ende und wird gespeichert, auch wenn der Browser geht. Die KI-Seite nutzt `GET connection`, `POST connection/models` und `POST connection/test`, das Audit `GET tool-calls?channel=` (`Ai.Audit`).

Nachrichten, Bestätigungen, Modelllisten und Verbindungstests laufen über die Ratenlimit-Policy `ai` (standardmäßig 30 Anfragen pro Minute und Aufrufer, `Coworkee:RateLimiting:Policies:ai` oder die Seite [Ratenlimits](../security/rate-limiting.md)), wie der MCP-Server.

![Assistenten-Fenster mit Unterhaltungen](../assets/screenshots/mcp-ai-window-dark.png){ .shot }

![Ein löschendes Werkzeug wartet auf die Bestätigung](../assets/screenshots/mcp-ai-confirm-light.png){ .shot }

![Der Assistent auf dem Telefon](../assets/screenshots/mcp-ai-mobile-light.png){ .shot }

## Dateien für die KI

![Dateien an einer Frage in einem KI-Chat](../assets/screenshots/ai-files-light.webp){ .shot }

Die Büroklammer neben der Eingabe des Assistenten-Fensters und eines KI-Chats gibt dem Modell mit der nächsten Nachricht Dateien mit (auch eine Nachricht nur mit Dateien und ohne Text). In einem Chat von Personen gehen die Dateien einer Nachricht, die [`@AI`](chat.md#der-assistent-im-chat) erwähnt, genauso mit.

| Datei | Geht an das Modell als |
|---|---|
| Bilder (`png`, `jpeg`, `gif`, `webp`) | das Bild selbst, bei jedem Anbieter; ein Modell, das keine Bilder liest, lehnt die Anfrage ab, also läuft der Turn noch einmal mit einem Hinweis anstelle jedes Bildes, und die Antwort endet mit *Das Bild konnte nicht gelesen werden: Das KI-Modell versteht keine Bilder.* (in der Sprache des Lesers) |
| PDFs | das Dokument bei Anthropic, OpenAI und Azure OpenAI; bei anderen Anbietern ein Hinweis, dass das Modell es nicht lesen kann |
| Text (`text/*`, JSON, XML, CSV, YAML, Markdown, Code-Dateien) | sein Text, höchstens 50.000 Zeichen |
| alles andere, leere oder zu große Dateien | ein Hinweis mit dem Namen |

Höchstens 10 Dateien pro Nachricht, je 10 MB und zusammen 20 MB (das Fenster prüft vor dem Senden, der Server noch einmal: `400`). Die Unterhaltung behält nur die Namen (*📎 bericht.pdf*), nicht die Dateien: Eine spätere Frage in derselben Unterhaltung sieht ihren Inhalt nicht mehr. `POST sessions/{id}/messages` nimmt sie als `files: [{ "name", "contentType", "data" }]` (`data` Base64) in `AiSendRequest`.

Andere Module fragen den Assistenten genauso über `IAiChatResponder` (`Coworkee.Application.Ai`): eine Liste von Beiträgen (`AiChatTurn` mit Autor, Text und `AiChatFile`s), die Antwort gestreamt über einen Callback, als aktueller Benutzer und mit Werkzeugen, die nur lesen; der Chat nutzt ihn für `@AI`.

## Wo der Assistent erscheint

Die globale Einstellung `Ai.Display` legt fest, wo Benutzer den Assistenten finden; Administratoren setzen sie unter **Administration > Benutzeroberfläche > Kopfzeile** (`/cw/admin/header`), die KI-Seite verlinkt dorthin. `Ai.Enabled` entscheidet weiterhin, ob der Assistent überhaupt da ist, und `Strg+I` öffnet ihn in jedem Modus.

| `Ai.Display` | |
|---|---|
| `BottomRight` | schwebender Knopf unten rechts (Standard) |
| `BottomLeft` | schwebender Knopf unten links; das Fenster öffnet links |
| `AppBar` | ein Knopf in der App-Leiste, Element `assistant` der [verwalteten Kopfzeile](../ui/client.md#verwaltete-kopfzeile), standardmäßig vor dem Info-Knopf |
| `Navigation` | ein Eintrag *Assistent* in der Navigation (`/assistant`) |
| `Off` | kein Knopf, nur `Strg+I` und die Befehlspalette |

Ohne schwebenden Knopf öffnet das Fenster oben rechts unter der App-Leiste.

### Der Assistent kennt die Oberfläche

Mit jeder Nachricht schickt das Fenster einen `AiUiContext` (`Ui` von `AiSendRequest` und `AiConfirmRequest`): das Menü, das der Benutzer sieht (Menüpfad, Titel, Adresse; platziert, ausgeblendet und übersetzt wie in der Navigation, die Administration zuletzt), die aktuelle Seite, die Themes, den Farbmodus, die Sprachen, Rechts-nach-links und die Client-Aktionen. Der Server setzt das, gekürzt auf etwa 4.000 Zeichen, in den Systemprompt; „Wie ändere ich die Farben?“ bekommt so einen Klickpfad wie *Administration > System > Themes* mit den Titeln, die der Benutzer sieht, nie eine Seite, die er nicht öffnen kann, und das Angebot, dorthin zu gehen. Seiten außerhalb des Menüs und Detailseiten findet das Modell stattdessen mit `find_pages`; so wächst der Prompt nicht mit der App.

Wofür eine Seite da ist, sagt `Description` am Navigationseintrag oder `[AssistantPage]` an der Seitenkomponente (ein Satz, gern mit Stichwörtern; ein Übersetzungsschlüssel geht auch). `find_pages` sucht darin. Die Admin-Seiten der Bibliothek haben eine.

```csharp
new CoworkeeNavItem("Products", "/catalog/products", Icons.Material.Outlined.Inventory, CatalogPermissions.View,
    Description: "Products, prices and stock; import from Excel.");
```

**Client-Aktionen** sind Werkzeuge, die der Browser ausführt, nicht der Server. Das Modell bekommt nur die, die der Client angemeldet hat; der Server streamt ein `client_action`-Ereignis, auf dem Server läuft kein Request und nichts landet im Audit. Das Fenster führt die Aktion sofort aus, ohne Bestätigung (sie ändern nur die Ansicht, die der Benutzer zurückstellen kann), prüft ihre Argumente und vermerkt das Ergebnis unter der Antwort („Switched to dark mode“ oder „Unknown theme: Neon“, übersetzt).

| Aktion | |
|---|---|
| `navigate` | öffnet eine Seite der App, die der Benutzer öffnen darf, oder bietet sie als Knopf *Dorthin* an (`offer`) |
| `set_theme`, `set_color_mode`, `set_right_to_left`, `set_language` | Darstellung, wie in den Menüs als Benutzereinstellung gespeichert |
| `find_pages` | Seiten, die der Benutzer öffnen darf und die zu Wörtern passen, auch Detailseiten und Seiten außerhalb des Menüs, mit Adressvorlage und Parametern |
| `read_page` | die offene Seite: ihre Listen (Zustand, Gesamtzahl, angehakte Zeilen, Facetten mit Anzahlen, Spalten), der Datensatz einer Detailseite, ihre Reiter und Anker |
| `set_table_state` | Suche, Facetten, Sortierung, Spalten oder eine gespeicherte Ansicht einer Liste der Seite |
| `highlight`, `find_anchor`, `open_tab`, `find_setting` | zeigen, wo etwas ist (siehe [Den Nutzer führen](#den-nutzer-fuhren)) |
| `open_create` | der Anlegen-Dialog einer Liste, vorausgefüllt, zum Speichern durch den Benutzer |

Eine Aktion mit `Answers` schickt ihr Ergebnis an das Modell zurück (`AssistantActionResult.Answer`, sonst `succeeded` und die Notiz), damit es damit weiterarbeitet: `navigate` antwortet `opened`, `offered`, `not_found` oder `not_allowed`, `read_page`, was die Seite zeigt. Der Server wartet darauf bis zu `Ai.LocalQueryTimeout` Sekunden; ohne Antwort erfährt das Modell, dass der Client gebeten wurde. Eigene kommen als `IAssistantClientAction` dazu:

```csharp
builder.Services.AddScoped<IAssistantClientAction, OpenCartAction>();

sealed class OpenCartAction(NavigationManager nav, CartState cart) : IAssistantClientAction
{
    public string Name => "open_cart";
    public string Description => "Opens the shopping cart and answers how many items are in it.";
    public JsonElement Parameters { get; } = JsonDocument.Parse("""{"type":"object","properties":{}}""").RootElement;
    public bool Answers => true;

    public Task<AssistantActionResult> RunAsync(JsonElement arguments, CancellationToken cancellationToken)
    {
        nav.NavigateTo("/cart");
        return Task.FromResult(new AssistantActionResult(true, "Opened the cart", Answer: new { items = cart.Count }));
    }
}
```

Namen bestehen aus Buchstaben, Ziffern, `_` und `-`; der Name eines Server-Werkzeugs meint immer das Server-Werkzeug. Client-Aktionen nur für Änderungen an der Ansicht verwenden: sie laufen ohne Rückfrage.

### Den Nutzer führen

Der Assistent antwortet nicht nur, er zeigt. Auf „Wo ändere ich die Farben?“ öffnet er die Navigation und die Gruppe *Administration > System* und setzt eine Markierung auf *Themes*: Die Seite drumherum wird abgedunkelt, ein kurzer Text erklärt die Stelle, *Verstanden* (oder ein Klick, Esc, das Verlassen der Seite, die nächste Nachricht) schließt sie.

![Markierung des Assistenten auf einem Menüeintrag](../assets/screenshots/ai-guide-coach-mark-light.webp){ .shot loading=lazy }

Was er tut, hängt davon ab, wie der Benutzer fragt:

- **„Mach das“** (Standard): Er schreibt über das Werkzeug, wie immer nach der Bestätigung des Benutzers, und öffnet oder markiert dann das Ergebnis. Werkzeug-Ergebnisse bringen die Seite dessen mit, was sie angelegt oder geändert haben, als `link` (siehe unten).
- **„Wie mache ich …“ / „Zeig mir“**: Er ändert nichts. Er öffnet die Seite, markiert das Bedienelement oder öffnet den Anlegen-Dialog der Liste vorausgefüllt (`open_create`), und der Benutzer speichert selbst.
- **Woanders**: Auf der offenen Seite markiert er sofort, auf eine andere Seite geht er nur, wenn der Benutzer dorthin wollte; sonst bietet er einen Knopf *Dorthin* an.

**Seiten.** Jede Seite, die der Benutzer öffnen darf, wird automatisch gefunden: die Menüeinträge, die Seiten der Bibliothek und die gerouteten Komponenten der App (`CoworkeeClientOptions.PageAssemblies`, standardmäßig die Einstiegs-Assembly; liegen Seiten in anderen Assemblys, kommen diese dazu). `navigate` prüft die Adresse gegen sie und gegen die `[Authorize]`-Richtlinien und Rollen des Benutzers, bevor es etwas öffnet, und antwortet sonst `not_found` oder `not_allowed`. Eine Seite ausnehmen oder sie und ihre Parameter beschreiben:

```razor
@page "/orders/{Id:guid}"
@attribute [AssistantPage(Description = "One order with its lines, documents and history.")]

@code {
    [Parameter] public Guid Id { get; set; }

    [SupplyParameterFromQuery(Name = "tab")]
    [Description("The tab to open: lines, documents or history.")]
    public string? Tab { get; set; }
}
```

`[AssistantPage(Hidden = true)]` nimmt eine Seite aus (der Einrichtungsassistent, Rahmenseiten). Routen-Einschränkungen (`int`, `guid`, ...) werden geprüft, `/orders/drill` ist also `not_found`.

**Listen.** `read_page` liest die Listen der Seite, `set_table_state` ändert sie, wie der Benutzer es täte: „nur die Produkte von Werkbank“ setzt die Facetten, die Adresse folgt, und der Facetten-Chip zeigt, was sich geändert hat. Auf die Liste einer Seite, die der Assistent gerade geöffnet hat, wartet es bis zu drei Sekunden und antwortet sofort `applied`; die neue Gesamtzahl kommt mit, wenn sie binnen zwei Sekunden gezählt ist, sonst `null`. `navigate` lässt Query-Werte weg, die den Zustand einer Liste tragen; Filter kommen also nur über `set_table_state`. `list_facets` (ein Server-Werkzeug) liefert die Facetten jeder Datenmenge mit ihren Anzahlen, auch einer Seite, die nicht offen ist. Facettenwerte werden über ihre Beschriftungen gefunden; das Modell baut nie einen OData-Filter für die Ansicht des Benutzers.

![Die Produktliste nach „nur die Produkte von Werkbank“, mit Facetten-Chip und Markierung](../assets/screenshots/ai-guide-filtered-list-dark.webp){ .shot loading=lazy }

**Anker.** Was `highlight` zeigen kann, trägt einen Schlüssel: `nav:<href>` und `navgroup:<text>` für das Menü, `appbar:<element>`, `table:<key>:search|new|export|views|columns`, `facet:<key>:<gruppe>`, `row:<key>:<id>`, `record:<key>:<id>` am Kopf einer Detailseite, `tab:<host>:<reiter>`, `setting:<reiter>:<name>` (`setting:user:<name>` für die eigenen Einstellungen im Konto) und `action:<seite>:new` an den *Neu*-Knöpfen der Bibliothek. `find_anchor` listet die der offenen Seite und des Menüs, `find_setting` findet eine Einstellung mit Seite und Anker, `open_tab` öffnet einen Reiter. Eigene Stellen markiert `GuideAnchor` (oder die Attribute `data-guide` und `data-guide-label`):

```razor
<GuideAnchor Key="action:orders:import" Label="@L["Import orders"]">
    <MudButton OnClick="ImportAsync">@L["Import"]</MudButton>
</GuideAnchor>
```

Eine Seite mit Reitern meldet sie an, damit `open_tab` und `highlight` zum richtigen wechseln:

```csharp
[Inject] private AssistantSurface Surface { get; set; } = null!;
private MudTabs? _tabs;
private IDisposable? _assistantTabs;

protected override void OnInitialized() =>
    _assistantTabs = Surface.Register(AssistantTabs.Of("order", [new("lines", L["Lines"]), new("documents", L["Documents"])], () => _tabs));

public void Dispose() => _assistantTabs?.Dispose();
```

Jedes `MudTabPanel` bekommt die Klasse `cw-guide-tab-<key>` innerhalb eines Elements mit `data-guide-tabs="<host>"`; MudBlazor setzt nur `Class` auf den Reiter-Knopf. Eine Detailseite sagt mit `Surface.ShowRecord("Orders", () => Id.ToString())` in `OnInitialized`, welchen Datensatz sie zeigt (die Funktion folgt den Parametern der Seite; das Ergebnis beim Verlassen freigeben); „dieser hier“ meint dann ihn. Die Seiten der Bibliothek für Benutzer, Rollen, Chats, Dokument- und Mail-Vorlagen tun das.

**Ergebnisse.** `[EntityPage]` am Ergebnis-DTO, oder am Request, wenn das Ergebnis keinen Wert hat, gibt dem Werkzeug-Ergebnis die Seite des Datensatzes mit:

```csharp
[EntityPage("/orders/{Id}")]
public sealed record OrderDto(Guid Id, string Number);

[EntityPage("/orders/{Result}")] // die Guid, die ein Anlegen liefert
public sealed record CreateOrder(OrderRequest Order) : ICommand<Result<Guid>>;
```

Platzhalter nennen Eigenschaften des Ergebnisses, wie das Modell es bekommt (nach den [Response-Filtern](../web/response-filters.md): eine verborgene Eigenschaft erreicht es nie über einen Link), sonst des Requests; `{Result}` ist das Ergebnis selbst. Das Modell bekommt `{"result": ..., "link": "/orders/..."}` und öffnet ihn über `navigate`, das ihn wie jede andere Adresse prüft. Benutzer, Rollen, Mail- und PDF-Vorlagen der Bibliothek verlinken auf ihre Seiten.

**Anleiten.** `open_create` öffnet den Anlegen-Dialog einer Liste. Die Werte erreichen den Dialog nur über `OnCreateWith` der Tabelle; mit nur `OnCreate` öffnet er leer:

```razor
<CoworkeeDataTable T="OrderDto" EntitySet="Orders" OnCreateWith="CreateAsync" CreatePermission="@OrderPermissions.Create" ... />

@code {
    // Schlüssel sind Eigenschaften von OrderDto (nie Id), Werte höchstens 500 Zeichen
    private Task CreateAsync(IReadOnlyDictionary<string, string> values) =>
        OrderDialog.ShowAsync(Dialogs, new OrderForm { Customer = values.GetValueOrDefault("Customer") });
}
```

Ein *Neu*-Knopf außerhalb einer Liste (so bei den Dokument- und Mail-Vorlagen der Bibliothek) meldet seinen Dialog bei der Seite an, und `read_page` listet ihn unter `creates`:

```csharp
// die Werte füllen beschreibbare Eigenschaften des Formulars über ihren Namen (Text, Zahlen, ja/nein, Enum-Werte; nie Id, höchstens 500 Zeichen)
protected override void OnInitialized() =>
    _assistantCreate = Surface.Register(AssistantCreate.For<OrderForm>("orders", L["Orders"], form => InvokeAsync(() => CreateAsync(form))));
```

Nichts davon schreibt Daten: Markierungen, Listen, Reiter und Dialoge ändern nur die Ansicht, der Benutzer speichert selbst, und jedes Schreiben läuft weiter über einen bestätigten Befehl mit den Berechtigungen des Benutzers. In Tests spielt `FakeClaude` aus [Coworkee.Testing](../testing.md#der-assistent) das Modell.

### Antworten aus den lokalen Daten des Browsers

Hält die App [Client-Entities](../ui/client-entities.md), liegen im Browser vollständige Kopien einiger OData-Sets. Der Assistent liest sie dort statt in der Datenbank: ein `query_data` auf so ein Set dauert im Browser Millisekunden statt einer Datenbankabfrage (bei einem großen Set Sekunden, in einem gemessenen Fall 28 Sekunden). Apps ändern nichts; es gilt für jedes Set, das eine Tabelle oder eigener Code gestartet hat und das vollständig und nicht auf den Server umgeschaltet ist.

1. Mit jeder Nachricht nennt das Fenster diese Sets in `AiUiContext.LocalSets` (aus `IClientDataCache.LocalSets`).
2. Ruft das Modell `query_data` auf einem davon auf, streamt der Server ein `client_query`-Ereignis (`Action`: Aufruf-ID, `query_data`, die JSON-Argumente) und wartet.
3. Das Fenster führt die Abfrage auf der Kopie aus (`IClientDataCache.QueryLocallyAsync`: Filter, Sortierung, `top` 1 bis 50, `skip`, `select`) und schickt `AiClientResult` (Aufruf-ID, Ausgabe) an `POST /api/v1/ai/sessions/{id}/client-results`. Die Ausgabe hat die Form des Server-Werkzeugs, `{"rows":[{"Name":"Drill"}],"total":1}`, mit denselben Feldnamen und demselben JSON.
4. Der Server gibt sie dem Modell wie sein eigenes Werkzeugergebnis, nach 20.000 Zeichen gekürzt, und protokolliert den Aufruf mit dem Kanal `chat-local`.

Der Server führt die Abfrage selbst aus (Kanal `chat`), wenn der Browser sie nicht beantworten kann: die Kopie ist nicht vollständig oder auf den Server umgeschaltet, der Filter geht über die [lokale Auswertung](../ui/client-entities.md#was-lokal-lauft) hinaus (`any`, `all`, unbekannte Funktionen) oder nennt ein Feld, das der Zeilentyp des Clients nicht hat, ein `select` nennt ein Feld, das der Zeilentyp nicht hat oder der Server nicht liefert, ohne `select` fehlt dem Zeilentyp ein Feld, das das Server-Werkzeug liefern würde (das [Client-Entity-Manifest](../ui/client-entities.md#endpunkte) nennt sie als `Fields`), oder die Argumente lassen sich nicht lesen. Eine lokale Antwort enthält also nie weniger als die des Servers: ein schmalerer Zeilentyp des Clients beantwortet nur Abfragen, die Felder auswählen, die er hat. Das Fenster schickt dann sofort `null`, damit der Server nicht wartet. Kommt innerhalb von `Ai.LocalQueryTimeout` Sekunden (standardmäßig 4, 1 bis 30) keine Antwort, etwa weil der Tab geschlossen wurde, führt der Server sie ebenfalls aus.

An der Sicherheit ändert sich nichts: eine Kopie enthält genau die Zeilen und Felder, die das eigene OData-Lesen des Benutzers liefert (Berechtigungen, Zeilenfilter, verborgene Eigenschaften), die Antwort zeigt also nichts, was das Server-Werkzeug nicht zeigen würde, und sie geht nur in den eigenen Durchlauf dieses Benutzers. Nur `query_data` geht an den Browser; jedes andere Werkzeug und jede Datenänderung mit ihrer Bestätigung bleibt auf dem Server. Antworten kann nur der Benutzer des laufenden Durchlaufs (der wartende Aufruf ist nach Benutzer, Unterhaltung und Aufruf-ID geschlüsselt; jeder andere bekommt `404`), nur solange er wartet, und nur mit einem JSON-Objekt von höchstens 200.000 Zeichen (sonst `400`).

`global_search` bleibt auf dem Server: die Befehlspalette findet im Browser nur die Anbieter lokaler Sets, die anderen (Benutzer, Rollen, Dateien, ...) brauchen ohnehin den Server. Der [MCP-Server](mcp.md) hat keinen Browser und liest immer auf dem Server.

Abschalten mit `Ai.LocalQueries` = `false`. Der wartende Aufruf liegt im Speicher der API-Instanz, die den Durchlauf streamt, wie die Sperre gegen parallele Nachrichten eines Benutzers: mit mehreren API-Instanzen die Anfragen eines Benutzers an dieselbe Instanz leiten (Sticky Sessions), sonst findet die Antwort nichts Wartendes und der Server führt die Abfrage nach der Wartezeit aus.

## Anbieter

Der Assistent spricht über `IChatClient` aus `Microsoft.Extensions.AI` mit dem Modell, mit denselben Werkzeugen, Regeln und demselben Audit für jeden Anbieter. Die meisten Anbieter sprechen die OpenAI-Chat-API und unterscheiden sich nur in Adresse, Schlüssel und Modellen; der Katalog (`AiProviderCatalog` in `Coworkee.Contracts.Ai`) kennt sie:

| Anbieter | Id | Braucht | Standardmodell | Schlüssel holen | Hinweise |
|---|---|---|---|---|---|
| Anthropic | `anthropic` | Schlüssel | `claude-opus-5-5` | [console.anthropic.com](https://console.anthropic.com/settings/keys) | die zuverlässigste Werkzeugnutzung |
| OpenAI | `openAI` | Schlüssel | `gpt-5` | [platform.openai.com](https://platform.openai.com/api-keys) | GPT-Modelle (ChatGPT) |
| Azure OpenAI | `azureOpenAI` | Endpunkt, Deployment, Schlüssel | (das Deployment) | [Azure-Portal](https://portal.azure.com/#view/Microsoft_Azure_ProjectOxford/CognitiveServicesHub/~/OpenAI) | Daten bleiben in deinem Azure-Mandanten; v1-API von Azure OpenAI |
| Google Gemini | `gemini` | Schlüssel | `gemini-2.5-flash` | [aistudio.google.com](https://aistudio.google.com/apikey) | OpenAI-kompatible API von Google; Gratis-Kontingent |
| OpenRouter | `openRouter` | Schlüssel | `anthropic/claude-sonnet-4.5` | [openrouter.ai/keys](https://openrouter.ai/keys) | Hunderte Modelle hinter einem Schlüssel, `:free`-Modelle kosten nichts |
| Mistral | `mistral` | Schlüssel | `mistral-large-latest` | [console.mistral.ai](https://console.mistral.ai/api-keys) | gehostet in der EU; kostenloser Experiment-Plan |
| Groq | `groq` | Schlüssel | `openai/gpt-oss-120b` | [console.groq.com](https://console.groq.com/keys) | offene Modelle mit hoher Geschwindigkeit; Gratis-Kontingent |
| DeepSeek | `deepSeek` | Schlüssel | `deepseek-chat` | [platform.deepseek.com](https://platform.deepseek.com/api_keys) | niedrige Preise; Server in China |
| xAI Grok | `xai` | Schlüssel | `grok-4` | [console.x.ai](https://console.x.ai) | Grok-Modelle |
| Together AI | `together` | Schlüssel | `meta-llama/Llama-3.3-70B-Instruct-Turbo` | [api.together.ai](https://api.together.ai/settings/api-keys) | offene Modelle in der Cloud |
| Fireworks AI | `fireworks` | Schlüssel | `accounts/fireworks/models/llama-v3p3-70b-instruct` | [fireworks.ai](https://fireworks.ai/account/api-keys) | offene Modelle in der Cloud |
| Ollama | `ollama` | nichts | `llama3.2` | [ollama.com](https://ollama.com/search) | lokal und offline; kleine Modelle rufen Werkzeuge weniger zuverlässig auf |
| LM Studio | `lmStudio` | ein geladenes Modell | (das geladene Modell) | [lmstudio.ai](https://lmstudio.ai) | lokal; den Server der App LM Studio starten (`http://localhost:1234/v1`) |
| Eigener Server | `openAICompatible` | Basisadresse, Modell | | | jeder Server, der die OpenAI-Chat-API spricht: Gateways, vLLM, LiteLLM, ein Firmen-Proxy |

Anbieter ohne Werkzeugaufrufe (etwa Perplexity) passen nicht: Der Assistent arbeitet über Werkzeuge.

### Die KI-Seite

Host-Administratoren mit `Settings.Manage` richten ihn unter **Administration > System > KI** (`/cw/admin/ai-settings`) ein: Assistent einschalten, eine Anbieter-Karte wählen, Adresse, Schlüssel und Modell eingeben und speichern. Änderungen gelten ab der nächsten Nachricht, ohne Neustart. Dieselbe Seite schaltet den [MCP-Server](mcp.md) an und aus.

![KI-Seite](../assets/screenshots/ai-admin-light.webp){ .shot }

- **Schlüssel**: verschlüsselt gespeichert und nie zurück an den Browser geschickt; die Seite zeigt ihn maskiert mit *Ersetzen* und *Entfernen*. Wechseln Anbieter oder Adresse, entfällt der gespeicherte Schlüssel beim Speichern, damit er nie einen anderen Server erreicht.
- **Modelle laden** fragt den Anbieter mit dem eingegebenen Schlüssel nach seinen Modellen (`/models` der OpenAI-kompatiblen APIs, `/v1/models` von Anthropic, `/api/tags` von Ollama); jeder andere Name lässt sich eintippen.
- **Verbindung testen** schickt einen kurzen Prompt und eine Werkzeugprobe und zeigt Latenz, Antwort und ob das Modell Werkzeuge aufruft, oder den Fehler des Anbieters.
- **Erweitert**: Temperatur, maximale Ausgabe-Tokens, Werkzeugrunden pro Nachricht, [Antworten aus den lokalen Daten des Browsers](#antworten-aus-den-lokalen-daten-des-browsers) und wie lange auf sie gewartet wird, zusätzliche Header (`HTTP-Referer` und `X-Title` nennen deine App bei OpenRouter) und ein Schlüssel-Header für Server, die den Schlüssel in einem anderen Header als `Authorization: Bearer` erwarten (etwa `api-key`).

![Verbindungstest](../assets/screenshots/ai-admin-test-dark.webp){ .shot }

### Einstellungen

Die Seite schreibt die KI-Einstellungen. Es gibt sie nur global, damit kein Mandant den Assistenten einschaltet oder Grenzen auf dem Schlüssel des Hosts anhebt; sie haben auch Standardwerte in der Konfiguration, etwa aus dem App-Host oder aus Umgebungsvariablen:

| Einstellung | |
|---|---|
| `Ai.Enabled` | an oder aus, standardmäßig `false` |
| `Ai.Display` | wo der Assistent erscheint, siehe [oben](#wo-der-assistent-erscheint); standardmäßig `BottomRight` |
| `Ai.Provider` | eine Anbieter-Id der Tabelle oben, standardmäßig `anthropic` |
| `Ai.Model` | leer: der Standard des Anbieters; Azure OpenAI: der Deployment-Name |
| `Ai.Endpoint` | leer: die Adresse des Anbieters; Azure-OpenAI-Ressource (`https://acme.openai.azure.com`), Ollama- oder LM-Studio-Adresse oder die Basisadresse eines eigenen Servers |
| `Ai.ApiKey` | API-Schlüssel (geheim) |
| `Ai.Headers` | zusätzliche Header, ein `Name: Wert` pro Zeile |
| `Ai.AuthHeader` | Header, der den Schlüssel statt `Authorization: Bearer` trägt |
| `Ai.Temperature` | leer: der Standard des Modells; 0 bis 2, niedriger antwortet vorhersehbarer |
| `Ai.MaxOutputTokens` | leer: der Standard des Anbieters (16000 bei Anthropic) |
| `Ai.MaxToolRounds` | wie viele Werkzeugrunden eine Antwort dauern darf, standardmäßig `10` |
| `Ai.LocalQueries` | Abfragen von Sets, die der Browser lokal hält, werden dort beantwortet, standardmäßig `true`; siehe [oben](#antworten-aus-den-lokalen-daten-des-browsers) |
| `Ai.LocalQueryTimeout` | Sekunden, die der Server auf die lokale Antwort des Browsers wartet, bevor er die Abfrage selbst ausführt, standardmäßig `4`, 1 bis 30 |
| `Mcp.Enabled` | der [MCP-Server](mcp.md) zur Laufzeit, standardmäßig `true`; braucht keinen Anbieter |

Mit [n8n](../hosting/n8n.md#ki-modelle-in-n8n) des AppHosts kommen Anbieter, Endpunkt und Schlüssel auch in Zugangsdaten von n8n, damit seine KI-Knoten denselben Anbieter nutzen; ein geleerter Schlüssel löscht sie dort.

```json
{
  "Coworkee": {
    "Settings": {
      "Defaults": {
        "Ai.Enabled": "true",
        "Ai.Provider": "azureOpenAI",
        "Ai.Endpoint": "https://acme.openai.azure.com",
        "Ai.Model": "gpt-5-assistant"
      }
    }
  }
}
```

### Neue Apps

`coworkee new` nimmt Anbieter, Modell und Adresse (`--ai-provider`, `--ai-model`, `--ai-endpoint`, siehe [CLI](../getting-started/cli.md)); das Studio bietet dasselbe in seiner KI-Karte. Der Schlüssel kommt nie in die Spezifikation oder auf die Kommandozeile: Der App-Host liest ihn, und wahlweise Endpunkt und Modell, aus seinen User Secrets:

```bash
dotnet user-secrets set Parameters:ai-apikey sk-... --project src/Shop.AppHost
dotnet user-secrets set Parameters:ai-endpoint https://acme.openai.azure.com --project src/Shop.AppHost
dotnet user-secrets set Parameters:ai-model gpt-5-assistant --project src/Shop.AppHost
```

Mit Schlüssel startet der Assistent eingeschaltet. `--ai-provider ollama` fügt einen Ollama-Container hinzu, der das Modell lädt; `lmStudio` schaltet den Assistenten ohne Schlüssel ein und spricht mit LM Studio auf demselben Rechner.

### Im Code

`AiConnections` liest die aktuelle Verbindung und erzeugt Chat-Clients darauf, für eigene Funktionen (Zusammenfassungen, Übersetzungen):

```csharp
public sealed class Summaries(AiConnections ai)
{
    public async Task<string?> SummarizeAsync(string text, CancellationToken ct)
    {
        using var client = await ai.CreateClientAsync(ct); // null, solange der Assistent aus oder unvollständig ist
        return client is null ? null : (await client.GetResponseAsync($"Summarize: {text}", cancellationToken: ct)).Text;
    }
}
```

Ein anderer Modelldienst (Bedrock, ein Gateway mit eigenem SDK) kommt über `IAiChatClientFactory` hinein:

```csharp
services.AddSingleton<IAiChatClientFactory, BedrockChatClients>();

internal sealed class BedrockChatClients : IAiChatClientFactory
{
    public IChatClient Create(AiConnection connection) => new BedrockChatClient(connection.EffectiveModel!);
}
```

Das Modul nimmt seinen HTTP-Client `Coworkee.Ai` aus dem Standard-Resilience-Handler, den die Service-Defaults jedem Client geben: Antworten dauern oft länger als seine Timeouts, und die Clients der Anbieter wiederholen selbst. In den Service-Defaults der App ist dafür nichts nötig.
