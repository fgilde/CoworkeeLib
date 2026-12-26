# Query-Builder

Mit `QueryBuilder` klicken sich Benutzer einen Filter zusammen: verschachtelte Gruppen *alle / eine* aus Bedingungen, jede mit einem Feld, einem Operator passend zum Typ des Felds und einem Werteeditor für diesen Typ. Die Komponente ist unabhängig davon, wo die Daten liegen. Die Abfrage ist ein einfaches Modell, das sich in OData-`$filter`-Text und in einen LINQ-Ausdruck übersetzen und als JSON speichern lässt.

Komponente, Modell und beide Übersetzer liegen in `Coworkee.Client.Blazor.Components.Query` und nutzen nur MudBlazor, sie funktionieren also in jeder Blazor-App. Die [Datentabelle](data-table.md#erweiterter-filter) nutzt sie als *Erweiterten Filter*.

![Query-Builder](../assets/screenshots/advanced-filter.png){ .shot }

```razor
<QueryBuilder Fields="Fields" @bind-Value="_query" Localize="text => L[text]" />

@code {
    private QueryGroup _query = new();

    private static readonly QueryField[] Fields =
    [
        new("Number", "Nummer", QueryFieldType.Text),
        new("Status", "Status", QueryFieldType.Enum) { Options = [new("Open", "Offen"), new("Shipped", "Unterwegs")] },
        new("Total", "Summe", QueryFieldType.Number),
        new("OrderDate", "Auftragsdatum", QueryFieldType.DateTime),
        new("Paid", "Bezahlt", QueryFieldType.Boolean),
        new("Customer.Name", "Kunde", QueryFieldType.Text),
        new("CustomerId", "Kunde", QueryFieldType.Guid) { Lookup = SearchCustomersAsync },
    ];

    private string? Filter => ODataQueryTranslator.ToFilter(_query, Fields);
}
```

| Parameter | |
|---|---|
| `Fields` | die angebotenen Felder |
| `Value`, `ValueChanged` | die Abfrage; der Builder ändert sie direkt und löst nach jeder Änderung `ValueChanged` aus |
| `Localize` | übersetzt die englischen Texte und Operatornamen des Builders |
| `ShowPreview` | die Vorschau als Text, OData und JSON (Standard `true`) |
| `ShowImportExport` | JSON-Import und -Download (Standard `true`) |
| `MaxDepth` | wie tief sich Gruppen verschachteln lassen (3; 0 erlaubt nur Bedingungen) |
| `Dense` | kompakte Eingaben (Standard `true`) |
| `Now` | "jetzt" für relative Datumsangaben; standardmäßig die lokale Uhr |

## Umordnen

Jede Bedingung und Gruppe hat einen Ziehgriff, Schaltflächen für hoch und runter und ein Aktionsmenü, damit alles auch mit der Tastatur geht:

- ziehst du eine Bedingung auf eine andere, landet sie davor, ziehst du sie auf eine Gruppe, am Ende dieser Gruppe; eine Gruppe wird mit ihren Bedingungen verschoben
- das Menü verschiebt einen Knoten *in* eine andere Gruppe oder *aus* seiner Gruppe, *packt* ihn in eine neue Gruppe und *löst* eine Gruppe *auf* (nur wenn sich die Bedeutung dadurch nicht ändert: Die Gruppe ist nicht negiert und hat eine einzige Bedingung oder dasselbe *Alle* / *Eine* wie die umgebende Gruppe)
- mit *Auswahl gruppieren* in ihrer Gruppe fasst du angekreuzte Bedingungen in einer neuen Gruppe zusammen
- der Schalter *Alle* / *Eine* einer Gruppe lässt sich jederzeit ändern

Tiefer als `MaxDepth` lässt sich nichts verschieben: Das Menü bietet zu tiefe Ziele nicht an, und dort etwas abzulegen bewirkt nichts. Der *Erweiterte Filter* der Datentabelle nutzt denselben Builder.

## Felder

Ein `QueryField` hat einen Namen (den Eigenschaftspfad, `Customer.Name` oder `Customer/Name`), eine Beschriftung und einen `QueryFieldType`:

| Typ | Operatoren | Werteeditor |
|---|---|---|
| `Text` | enthält, enthält nicht, ist gleich, ist ungleich, beginnt mit, endet mit, ist eines von, ist keines von, ist leer, ist nicht leer | Text; eine Liste von Einträgen für *ist eines von* |
| `Number` | =, &ne;, >, &ge;, <, &le;, liegt zwischen, liegt nicht zwischen, ist eines von, ist keines von | Zahl |
| `Boolean` | ist ja, ist nein | |
| `Date`, `DateTime` | ist am, ist nicht am, vor, nach, am oder vor, am oder nach, zwischen, nicht zwischen, heute, diese Woche, diesen Monat, dieses Jahr, in den letzten n Tagen, in den nächsten n Tagen | Datumsauswahl, Anzahl Tage |
| `Enum` | ist eines von, ist keines von, ist, ist nicht | Auswahl der `Options` |
| `Guid` | ist, ist nicht, ist eines von, ist keines von | Auswahl der `Options`, Suche über `Lookup`, sonst Text |

`Options` machen jedes Feld zur Auswahl. `Lookup` sucht Auswahlwerte beim Tippen (`Func<string?, CancellationToken, Task<IReadOnlyList<QueryOption>>>`), und eine Regel merkt sich die Beschriftungen der so gefundenen Werte. `Nullable = true` ergänzt *ist leer* und *ist nicht leer*, `Operators` schränkt die Liste der Operatoren ein, `Category` gruppiert die Feldauswahl.

`Flags = true` kennzeichnet ein `[Flags]`-Enum: *ist* und *ist eines von* prüfen dann einzelne Flags (`Options has 'Express'`). In einer Datentabelle kommen die Felder aus den Spalten. Hat der Server eine Facette für eine Enum-Eigenschaft, richtet sich das Enum nach ihr: Ein Client-Typ mit `[Flags]` für ein Enum, das auf dem Server ein einfaches ist, vergleicht mit `eq`.

## Übersetzen

```csharp
string? filter = ODataQueryTranslator.ToFilter(query, fields);              // OData $filter, null wenn nichts filtert
Expression<Func<Order, bool>> predicate = LinqQueryTranslator.ToExpression<Order>(query, fields);
IQueryable<Order> rows = db.Orders.Where(query, fields);                     // EF Core übersetzt es
IEnumerable<Order> local = orders.Where(query, fields);                      // im Speicher
string text = QueryDescriber.Describe(query, fields, l);                     // "Status ist eines von Offen, Unterwegs und Summe ist mindestens 100"
```

Beide Übersetzer verstehen eine Abfrage gleich:

- Text wird ohne Groß-/Kleinschreibung verglichen (`contains(tolower(Name),'drill')`, `Name.ToLower().Contains("drill")`), und Text, der null ist, passt nie;
- Datumswerte werden nach ganzen Tagen verglichen, im Offset von `now` (das optionale letzte Argument jedes Übersetzers, standardmäßig die lokale Uhr): *ist am 11. Okt.* ist `ge 2026-10-11T00:00:00+02:00 and lt 2026-10-12T00:00:00+02:00`, *diese Woche* beginnt am Montag;
- Enums werden nach Membername verglichen (`Status eq 'Shipped'`), gespeicherte Abfragen funktionieren also auch, wenn ein Enum umsortiert wurde;
- eine fehlende Navigation zählt als null (`Customer.Name` eines Auftrags ohne Kunde);
- unvollständige Bedingungen und leere Gruppen fallen weg, eine Abfrage ist also auch während der Bearbeitung immer gültig;
- Hochkommas in Werten werden verdoppelt (`'O''Neil'`).

Die Tests schicken jeden Operator durch beide Übersetzer und durch die OData-Engine der [Client-Entities](client-entities.md) und erwarten dieselben Zeilen.

## Speichern

```csharp
string json = QueryJson.Serialize(query);
QueryGroup? back = QueryJson.Deserialize(json);   // null für Text, der keine Abfrage ist
```

JSON nutzt Namen für Enums und lässt leere Werte weg:

```json
{"logic":"Or","children":[{"kind":"rule","field":"Status","operator":"In","values":["Open","Shipped"]},
 {"kind":"group","logic":"And","children":[{"kind":"rule","field":"Total","operator":"GreaterThanOrEqual","value":"100"}]}]}
```

Werte werden als sprachneutraler Text gespeichert: Zahlen mit Punkt, Datumswerte als `yyyy-MM-dd`, Enums nach Membername, eine Abfrage bedeutet also in jeder Sprache dasselbe. Mit den Schaltflächen der Vorschau laden Benutzer die Abfrage herunter oder laden eine aus eingefügtem JSON.

## Modell

| Typ | |
|---|---|
| `QueryGroup` | `Logic` (`And`, `Or`), `Not`, `Children`; `Rules()` durchläuft alle Regeln, `IsEmpty` |
| `QueryRule` | `Field`, `Operator`, `Value`, `Value2` (Obergrenze von *zwischen*), `Values` (*ist eines von*), `Labels` |
| `QueryOperators` | `For(field)`, `NeedsValue`, `IsList`, `IsRange`, `IsComplete`, `Label(op, type)` |
| `QueryDates` | der Tagesbereich einer Datumsregel |

Die Teile lassen sich auch einzeln rendern: `QueryGroupEditor`, `QueryRuleEditor` und `QueryValueEditor` für ein eigenes Layout.
