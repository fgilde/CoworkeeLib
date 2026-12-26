# Globale Suche

Eine Suche umfasst alles, was ein Benutzer lesen darf: Benutzer, Rollen, Gruppen, Dateien, Berichte, Chats und die eigenen Datensätze der App. Die Befehlspalette (**Strg+K**) zeigt die Treffer Gruppe für Gruppe, sobald sie da sind. Die Seite `/search?q=` listet alle mit einem Filter pro Typ auf, und KI-Clients nutzen das MCP-Tool `global_search`.

## Was eine Suche findet

| Eingabe | Findet |
|---|---|
| `max` | zuerst Werte, die mit *max* beginnen, dann Werte, die es enthalten |
| `max power` | Datensätze, bei denen jedes Wort in einem der durchsuchten Felder steht |
| `"Max Power"` | nur Werte, die genau dem Text entsprechen |
| `users:max` oder `type:users max` | sucht nur in einem Provider; `user:` und `prod:` funktionieren auch (der Anfang des Provider-Namens) |
| eine GUID | den Datensatz mit dieser Id |

Jeder Treffer bekommt nach denselben Regeln eine Bewertung von 0 bis 1 (gleich 1, Anfang etwa 0,85, Wortanfang etwa 0,65, Teil etwa 0,45, alle Wörter 0,3). Deshalb lassen sich Treffer verschiedener Provider gemeinsam sortieren. `Weight` eines Providers skaliert seine Bewertungen.

## Datensätze deiner OData-Sets

Ein mit `AddODataEntity` registriertes Set wird mit einer Zeile im selben Modul durchsuchbar:

```csharp title="MyApp.Catalog/CatalogModule.cs"
context.Services.AddODataEntity<Product>("Products", CatalogPermissions.Products.View);
context.Services.AddGlobalSearch<Product>(s => s
    .Fields(p => p.Name, p => p.Barcode, p => p.Description)
    .Subtitle(p => p.Barcode)
    .Thumbnail(p => p.ImageDataUrl)
    .Page("/catalog/products")
    .Icon("ViewCarousel"));
```

Die Suche findet genau das, was die OData-Liste des Sets liefert: Es gelten die Berechtigung des Sets, der Mandant, die [Zeilenregeln](odata.md#regeln-pro-zeile) und Soft Delete. Durchsuchst du eine ausgeblendete Eigenschaft, schlägt der Start der App fehl. Gesucht wird in zwei Runden: Werte, die mit dem Text beginnen (oder der Datensatz einer eingegebenen Id), kommen sofort, danach Werte, die jedes Wort enthalten.

Felder können über eine Navigation lesen (`t => t.Customer!.Name`). Sie werden in der Abfrage gelesen und folgen den [Navigationsregeln](odata.md#navigationen-folgen-ihrem-ziel), ein ausgeblendetes Ziel wird also weder gefunden noch angezeigt. `Title`, `Subtitle`, `Url` und `Thumbnail` laufen auf der geladenen Zeile, die keine Navigationen hat. Um Werte anderer Zeilen zu zeigen, nimmst du Felder.

`$search` auf der OData-Liste des Sets (und ihren Exporten) und das Suchfeld ihrer [Datentabellen](../ui/data-table.md#suchfelder) suchen in denselben Feldern, außer die Entity nennt mit `ISearchable` eigene oder das Set gibt sie mit `AddODataEntity(..., o => o.SearchFields(...))` an. Ohne `Fields` verwendet die globale Suche die Felder des Sets, du pflegst also nur eine Liste für alle drei:

```csharp
context.Services.AddODataEntity<Product>("Products", CatalogPermissions.Products.View, o => o.SearchFields(p => p.Name, p => p.Barcode));
context.Services.AddGlobalSearch<Product>(s => s.Subtitle(p => p.Barcode).Url(p => $"/catalog/products/{p.Id}"));
```

| Option | Standard |
|---|---|
| `Fields(...)` | die `SearchFields` des Sets, sonst Pflicht; das erste Feld ist der Titel |
| `Title`, `Subtitle` | erstes Feld, keiner |
| `Url(p => ...)` | `Page` mit einer Suche nach dem Titel |
| `Page("/list")` | die Listenseite; ein Treffer öffnet sie mit einer Suche nach dem Datensatz |
| `Thumbnail(p => ...)` | keins; Data-URLs über 32 KB bleiben weg |
| `Name`, `Group` | das Entity-Set in Kleinbuchstaben, das Entity-Set |
| `Icon("Person")` | ein Material-Icon-Name (oder SVG-Markup) |
| `Weight(0.8)` | 1 |
| `LeadFields(when, ...)` | keine; siehe [Leitfelder](#leitfelder-fur-groe-sets) |

### Leitfelder für große Sets

Eine Suche über mehrere Textspalten liest jede Zeile, die der Benutzer sehen darf, denn kein Datenbankindex kann `LOWER(spalte) LIKE` über eine Handvoll Spalten beantworten. Bei ein paar tausend Zeilen dauert das Millisekunden. Bei Millionen dauert es länger als der Timeout des Providers (`Coworkee:GlobalSearch:ProviderTimeout`, 3 s), und der Benutzer bekommt nichts.

`LeadFields` nennt Spalten, die ein Index beantworten kann (eine Nummer, ein Schlüssel). Immer wenn die Bedingung gilt, werden diese Spalten zuerst allein durchsucht:

```csharp title="MyApp.Shipping/ShippingModule.cs"
context.Services.AddGlobalSearch<Shipment>(s => s
    .Fields(x => x.DisplayNumber, x => x.HouseBill, x => x.ContainerNumber)
    // ein Benutzer, der jede Sendung sieht: zuerst die Nummernspalte, sie liegt in einem Index
    .LeadFields((scope, ct) => scope.GetRequiredService<IShipmentScope>().SeesAllAsync(ct), x => x.Number));
```

`when` läuft einmal pro Suche, im Scope des Providers und angemeldet als der Benutzer. Liefert es true, durchsucht jede Runde zuerst die Leitfelder und schickt deren Treffer sofort. Die übrigen Felder füllen danach den Rest des Limits:

- Bei fünf Treffern in den Leitfeldern laufen die langsamen Runden gar nicht.
- Bei weniger laufen sie trotzdem. Brechen sie am Timeout ab, sind die Treffer der Leitfelder schon gesendet (der Provider endet mit ihnen als `TimedOut`).

Ein Leitfeld darf für ein Suchfeld einspringen, das kein Index beantworten kann: `x.Number` für `x.Number ?? x.HouseBill`, wenn `HouseBill` auch durchsucht wird. Leitfelder werden nicht zu Suchfeldern für `$search`, die Datentabellen oder lokale Kopien, und Gesamtzahlen (`totals=true`) zählen weiter die Treffer von `Fields`.

Solange die Leitfelder weniger Treffer finden als das Limit, kostet jede Runde eine Abfrage mehr. Für kleine Sets sollte die Bedingung deshalb false liefern.

### Zuerst die lokalen Kopien

Ist das Set eine [Client-Entity](../ui/client-entities.md) und ihre Kopie im Browser vollständig, durchsucht die Befehlspalette beim Tippen die Kopie und zeigt deren Treffer sofort. Die Treffer des Servers kommen ohne Duplikate dazu (gleicher Link oder gleicher Titel und Untertitel). Die Kopie enthält nur Zeilen, die der Benutzer lesen darf.

Dafür teilt der Provider dem Client mit, wie er suchen soll (`GlobalSearchProviderDto.Local` in `/providers`): die Felder als OData-Pfade, die Eigenschaften für Titel und Untertitel und den Link als Vorlage (`/catalog/products/{Id}`) oder die Listenseite. Coworkee ermittelt das, indem es `Title`, `Subtitle` und `Url` auf zwei erfundenen Zeilen aufruft. Sie müssen also Eigenschaften der Zeile selbst lesen (Texte, Ids, Zahlen).

In diesen Fällen läuft die Suche nur auf dem Server:

- ein Titel besteht aus zwei Werten, ein Link enthält einen maskierten oder formatierten Wert, oder ein Feld ist kein Eigenschaftspfad
- die globale Suche ist auf einer anderen Entity definiert als dem gespiegelten Set
- die Suche hat einen Typfilter (`users:max`) oder Anführungszeichen
- noch keine Seite hat die Kopie in diesem Besuch gestartet (das macht eine Tabelle des Sets)

## Provider der Bibliothek

| Provider | Findet | Berechtigung |
|---|---|---|
| `users` | Name, Benutzername, E-Mail; öffnet den Benutzer | `Identity.Users.View` |
| `roles`, `groups` | Name und Beschreibung | `Identity.Roles.View`, `Identity.Groups.View` |
| `files` | Dateinamen; öffnet die Dateiseite mit der Vorschau | `Files.View` |
| `reports` | Berichte, die der Benutzer sieht (eigene, Mandant, eigene Rollen) | `Reports.View` |
| `chats` | die eigenen Unterhaltungen, deren Nachrichten die Wörter enthalten | `Chat.Use` |

Seiten und Aktionen findet die Palette selbst, weil der Browser sie schon kennt.

## Eigene Provider

Für alles andere, zum Beispiel ein fremdes System, implementierst du `IGlobalSearchProvider`. Provider sind Singletons. Jede Suche bekommt einen eigenen Scope, sodass die Provider nebeneinander laufen können.

```csharp
public sealed class TicketSearch : IGlobalSearchProvider
{
    public string Name => "tickets";
    public string Group => "Tickets";
    public string? Icon => "ConfirmationNumber";
    public string? Permission => "Tickets.View";

    public async IAsyncEnumerable<GlobalSearchHit> SearchAsync(GlobalSearchQuery query, GlobalSearchContext context, [EnumeratorCancellation] CancellationToken ct)
    {
        var tickets = context.Services.GetRequiredService<ITicketService>();
        foreach (var ticket in await tickets.FindAsync(query.Text, context.Limit, ct))
        {
            var match = SearchMatch.Best(query, ticket.Title, ticket.Number);
            yield return new GlobalSearchHit(Name, Group, ticket.Title)
            {
                Url = $"/tickets/{ticket.Id}", Id = ticket.Id.ToString(), Score = match?.Score ?? 0.3, Highlights = match?.Highlights ?? [],
            };
        }
    }
}

services.AddGlobalSearchProvider<TicketSearch>();
```

Für [Gesamtzahlen](#seiten-und-gesamtzahlen) implementiert ein Provider zusätzlich `Task<long?> CountAsync(GlobalSearchQuery query, GlobalSearchContext context, CancellationToken ct)`. Die Standardimplementierung des Interfaces liefert null.

## Suchindex (Elasticsearch)

Mit dem [Suchmodul](../modules/search.md) wird ein Index-Alias zum Provider. Der Index kann die Regeln der Datenbank nicht anwenden. Jedes Dokument braucht deshalb seinen Mandanten (`tenantId`, oder ein anderes Feld, das du mit `TenantField` setzt), und `Where` ergänzt die Filter, die ein Benutzer braucht.

```csharp
services.AddGlobalSearchIndex("myapp-products", s => s
    .Fields("name", "barcode").Subtitle("barcode")
    .Url("/catalog/products?id={id}")
    .Permission(CatalogPermissions.Products.View));
```

## Endpunkte

| Endpunkt | Antwort |
|---|---|
| `GET /api/v1/search?q=&types=&limit=&skip=&totals=` | alle Treffer, die besten zuerst, und wie jeder Provider geendet hat (`GlobalSearchResult`) |
| `GET /api/v1/search/stream?q=&types=&limit=&skip=&totals=` | JSON-Zeilen (`application/x-ndjson`): jeder Treffer, sobald er gefunden ist, dann eine Zeile pro Provider mit `Done`, `TimedOut` oder `Failed` |
| `GET /api/v1/search/providers` | die Provider, die der Benutzer nutzen darf, mit `Local` für die Suche in einer lokalen Kopie |
| `GET /api/v1/search/fields` | die angegebenen Suchfelder jedes Sets, das der Benutzer lesen darf, als OData-Pfade, für [Datentabellen](../ui/data-table.md#suchfelder) |

`types` ist eine kommagetrennte Liste von Provider-Namen. `limit` ist die Zahl der Treffer pro Provider (`Coworkee:GlobalSearch:DefaultLimit`, Standard 5, höchstens `MaxLimit`, Standard 50). Ein Provider, der nach `Coworkee:GlobalSearch:ProviderTimeout` (3 s) noch sucht, endet als `timedOut` und hält die anderen nicht auf. Bricht der Browser die Anfrage ab, hören alle Provider auf. Treffer laufen wie jede Antwort der API durch die [Response-Filter](response-filters.md), ein `ResponseFilter<GlobalSearchHit>` kann also Untertitel vor manchen Benutzern verbergen.

### Seiten und Gesamtzahlen

Eine Ergebnisseite mit einer Tabelle pro Typ, in der man blättern kann, fragt immer nur einen Typ ab:

- `skip` lässt die ersten Treffer des Providers aus (höchstens `Coworkee:GlobalSearch:MaxSkip`, Standard 1000). Jede Seite liest die Treffer davor mit.
- `totals=true` ergänzt, wie viele Datensätze insgesamt passen, als `GlobalSearchProviderStatus.Total` (im Stream als `Total` in der letzten Zeile des Providers).

Sets, die mit `AddGlobalSearch` durchsucht werden, zählen die Zeilen, die die Suche finden kann: jedes Wort in einem der Felder, dieselben Zeilen und Mandanten wie bei den Treffern. Dein eigener Provider zählt, wenn er `CountAsync` implementiert; sonst bleibt `Total` null.

```csharp
// Seite 3 der Sendungen, 5 pro Seite, mit der Gesamtzahl für "x-y von n"
var result = await search.SearchAsync("S0522", ["shipment"], limit: 5, skip: 10, totals: true);
var shown = result.Hits;                                  // Treffer 11 bis 15
var total = result.Providers.Single().Total;              // z. B. 42
```

Der BFF gibt den Stream Zeile für Zeile weiter, ohne ihn zu puffern, und schickt `X-Accel-Buffering: no` für nginx. Andere Proxys vor der App dürfen `application/x-ndjson` auch nicht puffern.

Das MCP-Tool `global_search` (`query`, `types`, `limit`) liefert dasselbe Ergebnis wie der JSON-Endpunkt und liest nur.
