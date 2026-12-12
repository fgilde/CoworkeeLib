# Datentabellen

`CoworkeeDataTable<T>` ist ein MudBlazor-Datagrid auf einem [OData-Set](../web/odata.md). Der Server blättert, sortiert, filtert und zählt; die Tabelle ergänzt Suche, Facetten, Export, Auswahl und die Schaltflächen zum Anlegen, Bearbeiten und Löschen mit ihren Berechtigungen.

```razor
<CoworkeeDataTable T="ProductDto" EntitySet="Products" Expand="Brand" SearchFields="SearchFields" MultiSelection="true" ExportFileName="products"
                   CreatePermission="@CatalogPermissions.Products.Create" EditPermission="@CatalogPermissions.Products.Edit" DeletePermission="@CatalogPermissions.Products.Delete"
                   OnCreate="CreateAsync" OnEdit="EditAsync" OnDelete="DeleteAsync" DescribeItem="p => p.Name">
    <Columns>
        <PropertyColumn Property="p => p.Name" />
        <PropertyColumn Property="p => p.Brand!.Name" Title="Brand" />
        <PropertyColumn Property="p => p.Rate" Format="0.00" />
    </Columns>
</CoworkeeDataTable>
```

![Produkte mit geöffneter Marken-Facette](../assets/screenshots/products.png){ .shot }

| Parameter | |
|---|---|
| `EntitySet` | Name des OData-Sets |
| `Columns` | MudBlazor-Spalten; verschachtelte Eigenschaften sortieren als `Brand/Name` |
| `Expand` | zu ladende Navigationseigenschaften, z. B. `"Brand"` |
| `Filter` | ein fester OData-Filter zusätzlich zur Auswahl des Benutzers |
| `SearchFields` | OData-Pfade, in denen das Suchfeld sucht (`contains`, ohne Groß-/Kleinschreibung, z. B. `Brand/Name`); ohne sie die Felder, die das Set auf dem Server angibt, siehe [Suchfelder](#suchfelder) |
| `Searchable` | `false` blendet das Suchfeld aus, auch wenn das Set Suchfelder angibt (Standard `true`) |
| `Facets` | Facettenmenüs anzeigen (Standard `true`) |
| `MultiSelection` | Checkboxen und eine Schaltfläche *Delete n* |
| `OnCreate`, `OnEdit`, `OnDelete` | Callbacks; die Tabelle lädt danach jeweils neu |
| `CreatePermission`, `EditPermission`, `DeletePermission` | blenden die Schaltflächen ohne Berechtigung aus |
| `DescribeItem` | Text für die Löschbestätigung |
| `CreateText` | Beschriftung des Anlegen-Buttons (`New`); übergib einen Textschlüssel, die Tabelle übersetzt ihn |
| `Exportable`, `ExportFileName` | Export der aktuellen Ansicht (Filter, Sortierung, sichtbare Spalten) als Excel, CSV und JSON mit Fortschrittsdialog (Zeilen, Prozent, Abbrechen); große Exporte laufen als Hintergrundjob, siehe [Import und Export](../web/import-export.md#fortschritts-stream-und-einmaliger-download) |
| `Importable`, `ImportPermission` | ein *Import*-Button, der den [Import-Assistenten](../web/import-export.md) öffnet |
| `ToolBarContent` | zusätzliche Schaltflächen in der Werkzeugleiste |
| `SearchPlaceholder`, `NoRecordsText` | Platzhalter des Suchfelds (`Search`) und Text einer leeren Liste (`Nothing found.`) |
| `PageSize` | Zeilen pro Seite (25); beim endlosen Scrollen kommen die Zeilen in Blöcken von mindestens 50 |
| `PageMode` | `FromSettings` (Standard), `Pager` oder `EndlessScroll`, siehe [Seiten oder endloses Scrollen](#seiten-oder-endloses-scrollen) |
| `FillHeight`, `Height` | die Zeilen scrollen innerhalb der Tabelle, höchstens `Height` hoch (jede CSS-Länge, Standard `EndlessHeight`), siehe [Seiten oder endloses Scrollen](#seiten-oder-endloses-scrollen); `FillHeight="false"` lässt die Seite die ganze Tabelle scrollen |
| `EndlessHeight` | Höhe der scrollenden Zeilen beim endlosen Scrollen, jede CSS-Länge (`calc(100vh - 300px)`); `Height` geht vor |
| `Groupable`, `ReorderableColumns`, `ResizableColumns`, `DensityToggle` | Gruppierung, Spalten per Drag & Drop verschieben, Spaltenbreite ziehen und die Dichte-Schaltfläche (alle `true`) |
| `DataSource` | Zeilen aus einer anderen Quelle als dem OData-Set, siehe unten |
| `ColumnFilters` | ein Filter in jedem Spaltenkopf, siehe [Spaltenfilter](#spaltenfilter) (Standard `options.DataTable.ColumnFilters`, `true`) |
| `FacetLayout` | `Bar` (Pillen über den Zeilen, Standard) oder `Panel` (eine Seitenleiste mit allen Facetten offen), siehe [Facetten](#facetten) |
| `FacetSettings` | das letzte Wort der Seite je Facette: Ansicht, *eines von / alle von*, Ausschluss, Ausblenden |
| `PageFacets` | Facettengruppen der Seite selbst, gezeigt und gewählt mit denen des Servers (siehe [Facetten der Seite](#facetten-der-seite)) |
| `History`, `ItemId` | eine Verlaufsaktion je Zeile und ein Knopf *Gelöschte Datensätze*, siehe [Verlauf eines Datensatzes](../modules/auditing.md#verlauf-eines-datensatzes-und-wiederherstellen); `ItemId` wählt die Id (sonst die Eigenschaft `Id`) |
| `AdvancedFilter` | die Schaltfläche *Erweiterter Filter* mit dem [Query-Builder](query-builder.md) (Standard `options.DataTable.AdvancedFilter`, `true`) |
| `QueryFields` | die Felder des Query-Builders; standardmäßig die Eigenschaftsspalten und die Referenz-Facetten |
| `SavedViews`, `ColumnChooser`, `UrlState`, `StateKey` | das Ansichtenmenü, das Spaltenmenü, der Zustand in der Adressleiste (alle `true`) und der Name seines Parameters (standardmäßig der Set-Name in Kleinbuchstaben), siehe [Spalten, Gruppierung und Ansichten](#spalten-gruppierung-und-ansichten) |
| `RowHref`, `OnRowClick` | eine Zeile per Klick öffnen, siehe [Zeilen-Links](#zeilen-links) |
| `RowClassFunc` | zusätzliche CSS-Klassen pro Zeile, z. B. `cw-row-error`, siehe [Zeilenklassen](#zeilenklassen) |
| `RowActions` | `false` lässt die Aktionsspalte weg (Öffnen, Bearbeiten, Löschen, Verlauf); Zeilen öffnen weiter per Klick, siehe [Zeilen-Links](#zeilen-links) |
| `Toolbar`, `ColumnChooserContent`, `ViewMenuContent`, `SearchText`, `Sort`, `FacetsLoaded`, `TotalCountChanged`, `ColumnFilterSort`, `ItemTemplate`, `View` | für einen eigenen Listen-Look der Seite, siehe [Ein eigener Listen-Look](#ein-eigener-listen-look) |
| `ChildRowContent` | Inhalt unter einer Zeile, den ein Umschalter davor öffnet |
| `RealtimeTopic` | das Thema, das die Tabelle neu lädt; standardmäßig `type:{T ohne Dto}` (`BrandDto` folgt `Brand`), `""` schaltet es ab; Tabellen über einer `DataSource` bleiben still |
| `SelectedItemsChanged`, `OnLoaded` | die Auswahl hat sich geändert; eine Seite Zeilen ist angekommen |

Die Tabelle lädt von selbst neu, wenn ihre `[Realtime]`-Entity sich ändert (siehe [Realtime](../modules/realtime.md#anderungen-an-entities)). `ReloadAsync()` lädt von außen neu, etwa aus einer `RealtimeSubscription`. `Selection` liefert die Facettenauswahl, `CurrentFilter` den OData-Filter, den die Tabelle sendet (fester Filter, Facetten, Spaltenfilter, erweiterter Filter und Suche).

Für Sets, die als [Client-Entities](client-entities.md) markiert sind, filtert, sucht, sortiert und zählt die Tabelle im Browser, sobald die Zeilen angekommen sind; ein Schalter in ihrer Werkzeugleiste zeigt, wo gesucht wird, und lässt die Wahl. Solange der Browser antwortet, wartet das Suchfeld nach der letzten Taste 90 ms statt 300 ms, die Zeilen folgen also dem Tippen.

### Suchfelder

Eine Angabe je Set gilt für `$search`, das Suchfeld jeder Tabelle des Sets und die [globale Suche](../web/global-search.md):

```csharp
services.AddODataEntity<Product>("Products", CatalogPermissions.Products.View, o => o.SearchFields(p => p.Name, p => p.Barcode, p => p.Brand!.Name));
services.AddGlobalSearch<Product>(s => s.Subtitle(p => p.Barcode).Page("/catalog/products")); // ohne Fields: die von oben
```

Eine Tabelle ohne `SearchFields` fragt den Server einmal je Sitzung nach den Feldern ihres Sets (`GET /api/v1/search/fields`) und zeigt das Suchfeld, wenn es welche gibt. Sie kommen aus dem `ISearchable` der Entity, sonst aus `SearchFields` von `AddODataEntity`, sonst aus den `Fields` von `AddGlobalSearch`; Felder, die der Benutzer nicht lesen darf (`HideUnless`, verborgene, eingeschränkte Navigationen), und Felder, die kein Eigenschaftspfad sind (eine Verkettung), fallen weg. Ein Set ohne Angabe bekommt wie bisher kein Suchfeld (`$search` sucht weiter in allen Texteigenschaften). `SearchFields` der Seite geht vor, `Searchable="false"` entfernt das Feld.

## Facetten

Facetten kommen vom Server (`[ProvideFacet]` an der Entität, siehe [OData und Facetten](../web/odata.md#facetten)) mit ihren Werten, Anzahlen und dem OData-Filter jedes Werts. Die Tabelle zeigt jede Facette in einer Ansicht, die zu ihren Werten passt:

| Ansicht | für | Standard für |
|---|---|---|
| `Checkbox` | eine Liste mit Anzahlen, einer Suche über langen Listen und *mehr anzeigen* | Text und Referenzen |
| `Chips` | Chips mit Anzahlen | Enums und Flags mit bis zu 8 Werten |
| `Select` | eine Auswahlliste, kompakt für lange Listen | |
| `Buttons` | eine Reihe von Schaltflächen, bei Einfachauswahl mit *Alle* vorne | Radio-Facetten mit bis zu 4 Werten |
| `Swatches` | Farbpunkte, die Farbe aus `[FacetColor]`, einem Meta-Wert `color` oder dem Wert selbst | |
| `Tree` | Werte an einem Trenner aufgeteilt ("image/png" unter "image") | |
| `Toggle` | alle, ja oder nein | `bool` |
| `Range` | ein Histogramm über einem Bereichsregler mit zwei Griffen (`MudExRangeSlider`, Pfeiltasten, Bild auf/ab, Pos1 und Ende bewegen einen Griff) mit Feldern *von* und *bis*; Schieben filtert, sobald die Griffe ruhen | Zahlen mit `FacetType.Range` |
| `Dates` | Vorgaben (heute, diese Woche, letzte 30 Tage, ...), ein Histogramm nach Tagen, Monaten oder Jahren und ein eigener Zeitraum, eingetippt oder zwischen dem ersten und letzten Tag geschoben | Datumswerte |

![Aufträge mit der Facetten-Leiste](../assets/screenshots/facets-panel.png){ .shot }

Enum-Werte zeigen ihr `[Display(Name)]`, sonst ihre `[Description]`, sonst den Membernamen in Worten (`InTransit` wird zu *In transit*), übersetzt wie jeder andere Text. Adresse, gespeicherte Ansichten und der OData-Filter behalten den Membernamen, eine neue Beschriftung bricht also keinen Link.

### Wie Werte verknüpft werden

| `FacetCombine` | Bedeutung | OData |
|---|---|---|
| `Any` (Standard) | Zeilen mit einem der gewählten Werte | `(Status eq 'Open' or Status eq 'Shipped')` |
| `All` | Zeilen mit allen gewählten Werten, für Werte, die zugleich gelten können, etwa `[Flags]`-Enums | `(Options has 'Express' and Options has 'Insured')` |
| `Single` | ein Wert auf einmal | `Color eq 'Red'` |

Mit `AllowExclude` lässt sich ein Wert auch ausschließen: die Schaltfläche &#8856; in Listen, ein Rechtsklick auf Chips. Ausgeschlossene Werte werden mit `not` verknüpft: `(Status eq 'Open' and not (Status eq 'Cancelled'))`. Gruppen verknüpfen sich immer mit `and`.

Die Anzahlen folgen den anderen Auswahlen, lassen aber die eigene Auswahl einer Gruppe weg, wie in Shop-Filtern: nach *Offen* zeigt *Unterwegs* weiter, wie viele Zeilen es hinzufügen würde. Die Tabelle schickt die Auswahl getrennt vom übrigen Filter im Header `Coworkee-Facets`; [Client-Entities](client-entities.md) zählen im Browser genauso. Gruppen mit *alle von* zählen mit ihrer eigenen Auswahl, weil jeder weitere Wert einschränkt.

Die Facetten kommen in einem eigenen Request (`$top=0`, ohne `$count`, ohne `$expand`), die Zeilen erscheinen also, ohne auf sie zu warten. Die Tabelle fragt sie an, wenn sich Filter, Suche, Facettenauswahl oder Gruppenauswahl ändern, und nach `ReloadAsync()` (geänderte Zeilen, ein Live-Update), nicht für eine andere Seite oder Sortierung; ein neuerer Filter bricht den vorigen Request ab. Ein fehlgeschlagener Facetten-Request lässt die Zeilen in Ruhe und wird beim nächsten Laden wiederholt. Wie der Server sie zählt und welche Gruppen Datenbankabfragen bleiben: [OData und Facetten](../web/odata.md#wie-facetten-gezahlt-werden).

### Eine Facette einstellen

Auf dem Server, neben `[ProvideFacet]`:

```csharp
[ProvideFacet(Label = "Status")]
[FacetBehavior(View = FacetView.Chips, AllowExclude = true, Switchable = true)]
public SalesOrderStatus Status { get; set; }

[ProvideFacet(Label = "Options")]
[FacetBehavior(Combine = FacetCombine.All, Switchable = true)]
public SalesOrderOptions Options { get; set; }   // [Flags]-Enum: jedes Flag ist ein Wert

[ProvideFacet(Label = "Total", Type = FacetType.Range)]
[FacetBehavior(Buckets = 16)]
public decimal Total { get; set; }
```

oder ohne die Entität anzufassen:

```csharp
services.ConfigureFacet<SalesOrder>(o => o.Region, f => { f.View = FacetView.Select; f.AllowExclude = true; });
```

Mit `Switchable` wechseln Benutzer zwischen *eines von* und *alle von* (wo Werte zugleich gelten können) und zwischen den passenden Ansichten (das Regler-Menü einer Facette); ihre Wahl gehört zu gespeicherten Ansichten. Ohne Angabe bedeutet `MultiSelect = false` an `[ProvideFacet]` `Single` und `GroupOperator = And` `All`. `TreeSeparator` teilt Werte für die Ansicht `Tree` (`"Europe / Germany"`), `Buckets` legt die Balken eines Zahlen-Histogramms fest (12).

Die Seite hat das letzte Wort:

```razor
<CoworkeeDataTable T="SalesOrderDto" EntitySet="SalesOrders" FacetLayout="FacetLayout.Panel" FacetSettings="FacetSettings" ...>

@code {
    private static readonly Dictionary<string, FacetSettings> FacetSettings = new()
    {
        ["region"] = new() { View = FacetView.Select, AllowExclude = true },
        ["customer"] = new() { Hidden = true },
    };
}
```

Schlüssel sind die Facetten-Schlüssel: der Eigenschaftsname in camelCase (`orderDate`).

#### Facetten der Seite

Was der Server nicht facettieren kann (einen Wert hinter einer Sammlung, etwa die Rollen eines Benutzers), bringt die Seite selbst: `PageFacets` nimmt `FacetGroupDto`s, deren Optionen ihren eigenen OData-Filter tragen. Sie erscheinen als Pills neben denen des Servers, kombinieren und zeigen sich als Chips genauso, und ihr Filter ist Teil von `CurrentFilter`. Der Server zählt sie nicht: ein negativer `Count` zeigt keine Zahl.

```razor
<CoworkeeDataTable T="UserRow" EntitySet="Users" PageFacets="_facets" ...>

@code {
    private IReadOnlyList<FacetGroupDto> _facets = [];

    protected override async Task OnInitializedAsync() => _facets =
    [
        new("Roles", "Rollen", "Roles", FacetKind.CheckboxList, FacetOperator.Or,
            [.. (await Api.GetRolesAsync()).Select(r => new FacetOptionDto(JsonSerializer.SerializeToElement(r.Id), r.Name, true, -1, $"Roles/any(x: x/RoleId eq {r.Id})"))],
            true, 1000) { Combine = FacetCombine.Any },
    ];
}
```

`CoworkeeUserSelection` nutzt das für seine Facetten *Rollen* und *Gruppen* ([Benutzerauswahl](../fundamentals/event-targets.md#benutzerauswahl)).

**Bereiche**: Zahlen-Facetten mit `FacetType.Range` und Datums-Facetten bekommen ihren kleinsten und größten Wert und ein Histogramm, dessen Balken Optionen mit eigenem Filter sind; Client-Entities zählen sie so lokal nach. Der gewählte Bereich ist ein Wert, `(Total ge 40 and Total le 100)`. Datumsvorgaben bleiben relativ: eine gespeicherte Ansicht mit *letzte 7 Tage* meint die letzten 7 Tage, wann immer sie öffnet.

### Flaggen und andere Wertdarstellungen

`[CountryCode]` markiert eine Eigenschaft, die ein Land enthält (`"DE"`, `"DEU"`, `"Germany"`, `"Deutschland"`): ihre Facetten-Optionen, die Chips gewählter Facetten und die Tabellenzellen zeigen die Flagge des Landes vor dem Text. Die Flaggen liefert die Bibliothek mit (flag-icons, MIT), ohne CDN.

```csharp
[ProvideFacet(Label = "Country")]
[CountryCode]                         // = [FacetDisplay("country")]
public string CountryIsoAlpha2Code { get; set; } = "";
```

Das Attribut wirkt auch auf Client-DTOs: eine `PropertyColumn` einer markierten Eigenschaft rendert über den Renderer der Darstellung, sofern die Seite kein eigenes `CellTemplate` mitgibt. Eine Entity, die das Attribut nicht tragen kann, bekommt die Darstellung ihrer Facette im Code mit `services.ConfigureFacet<T>(x => x.Country, f => f.Display = FacetDisplayAttribute.Country)` ([Facetten ohne Attribute](../web/odata.md#facetten-ohne-attribute)); ein generiertes DTO bekommt das Attribut aus seiner Generierungskonfiguration (`Property(x => x.Country).Attribute("[CountryCode]")`).

Jede andere Darstellung ist ein Name, den die App vergibt: Eigenschaft mit `[FacetDisplay("port")]` markieren (die Facette schickt ihn als `display` an den Client) und auf dem Client einen Renderer für diesen Namen registrieren:

```csharp
builder.Services.AddCoworkeeClient(baseAddress, o => o.ValueRenderers.Add(new PortRenderer()));

public sealed class PortRenderer : IFacetValueRenderer
{
    public string Display => "port";

    // Value: der Wert der Option (oder der Zelle), Label: wie er sich liest; Chips gewählter Facetten geben nur das Label mit
    public RenderFragment Render(FacetValueContext context) => builder =>
    {
        // a UN/LOCODE label such as "DEHAM Hamburg" starts with the country
        if (CountryCodes.Resolve(context.Label.Length >= 2 ? context.Label[..2] : null) is { } code)
        {
            builder.AddContent(0, FlagImages.Image(code, 14, "", "margin-inline-end:6px"));
        }
        builder.AddContent(1, context.Label);
    };
}
```

`ValueRenderers.Add("country", ...)` ersetzt den eingebauten Flaggen-Renderer. Auf Seiten zeigen `<CountryFlag Code="DE" Size="16" />` und `<LanguageFlag Culture="de-AT" />` eine einzelne Flagge.

### Facetten anderswo

Die Facetten-Komponenten funktionieren auch ohne Tabelle, etwa neben einem Diagramm oder in einem Bericht:

```razor
<FacetPanel Groups="_groups" Selection="_selection" />           @* oder <FacetBar ... /> *@

@code {
    private readonly FacetSelection _selection = new();
    private IReadOnlyList<FacetGroupDto> _groups = [];

    protected override async Task OnInitializedAsync()
    {
        _selection.Changed += () => InvokeAsync(LoadAsync);
        await LoadAsync();
    }

    private async Task LoadAsync()
    {
        var page = await OData.QueryAsync<OrderDto>("SalesOrders", new ODataQuery
        {
            Filter = _selection.ToFilter(), Top = 0, Facets = true, FacetContext = _selection.Context(null, _groups),
        });
        _groups = page.Facets;
        StateHasChanged();
    }
}
```

`FacetGroupView` zeigt eine Gruppe (`FacetStyles` einmal rendern), `FacetSelection` hält die Auswahl und schreibt den OData-Filter (`ToFilter()`, `GroupFilter(key)`), `Facets.View(group)` und `Facets.Combine(group)` sagen, was eine Gruppe zeigt und wie sie verknüpft.

## Spaltenfilter

Wie in QuickGrid lässt sich jede Spalte filtern: das Filtersymbol im Spaltenkopf (oder *Filter* im Spaltenmenü) öffnet einen kleinen Editor passend zum Typ der Spalte. Ein ausgefülltes Symbol zeigt, dass die Spalte gefiltert ist, und jeder Filter erscheint als Chip über der Tabelle; sein &times; entfernt ihn, *Alle entfernen* entfernt Filter und Facetten zusammen.

| Spaltentyp | Editor | OData |
|---|---|---|
| Text | *enthält*, *beginnt mit*, *ist gleich* und ein Wert | `contains(tolower(Name),'dri')`, `startswith(...)`, `Name eq 'Drill'` |
| Zahlen | *=*, *>*, *<*, *zwischen* (ein Schieberegler zwischen kleinstem und größtem Wert) | `Rate gt 3`, `Rate ge 3 and Rate le 10` |
| Datum | *ist*, *nach*, *vor*, *zwischen* (ganze Tage, ein Datumsregler zwischen erstem und letztem Tag) | `Added ge 2026-02-01T00:00:00+01:00 and Added lt ...` |
| Enums, Ja/Nein | Checkboxen, mehrere sind Alternativen | `(Kind eq 'Hand' or Kind eq 'Power')` |
| eine Spalte mit Facette | die Optionen der Facette mit ihren Anzahlen; eine Datums- oder Zahlenbereich-Facette bringt Histogramm und Regler mit | der Filter der Facette |

**Facetten und Spaltenfilter sind dasselbe.** Hat das Set eine Facette auf der Eigenschaft der Spalte, zeigt der Spaltenfilter deren Optionen und Anzahlen; ein Haken dort oder im Facettenmenü ist dieselbe Auswahl (derselbe Chip, dieselbe URL). Eine Spalte auf einer Navigationseigenschaft nutzt die Facette ihres Schlüssels: `Brand.Name` nutzt eine Facette auf `BrandId`. Die Grenzen der *zwischen*-Regler kommen vom Server: zwei Abfragen mit je einer Zeile, nach der Spalte sortiert (`$orderby=Price asc&$top=1`), innerhalb des eigenen `Filter` der Tabelle.

Die Filter werden mit `and` an den OData-Filter der Tabelle gehängt. Der Server beantwortet sie, bei [Client-Entities](client-entities.md) auch der Browser: sie nutzen nur, was beide verstehen (`eq`, `ne`, `gt`, `ge`, `lt`, `le`, `and`, `or`, `not`, `contains`, `startswith`, `endswith`, `tolower`). Sie gehören zum Zustand der Tabelle: gespeicherte Ansichten, geteilte Links und die Adresszeile behalten sie.

### Ab- und einschalten

Spaltenfilter sind standardmäßig an. Jede Ebene kann das ändern:

```razor
@* die ganze Tabelle *@
<CoworkeeDataTable T="ProductDto" EntitySet="Products" ColumnFilters="false" ...>
    <Columns>
        @* nur diese Spalte, obwohl die Tabelle sie abschaltet *@
        <PropertyColumn Property="p => p.Name" Filterable="true" />
        @* diese Spalte nie *@
        <PropertyColumn Property="p => p.Description" Filterable="false" />
        @* nur bestimmte Operatoren *@
        <PropertyColumn Property="p => p.Barcode" FilterOperators="@(new() { FilterOperator.String.Equal })" />
    </Columns>
</CoworkeeDataTable>
```

Template-Spalten haben keine Eigenschaft und sind nicht filterbar. Für die ganze App, je Typ:

```csharp
builder.Services.AddCoworkeeClient(new Uri(builder.HostEnvironment.BaseAddress), options =>
{
    options.DataTable.ColumnFilters = true;   // Standard jeder Tabelle
    options.DataTable.FilterOperators<DateTime>(FilterOperator.DateTime.After, FilterOperator.DateTime.Before, DataTableFilters.Between);
    options.DataTable.FilterOperators<Guid>(); // keine Operatoren: Guid-Spalten sind nicht filterbar
});
```

Die Reihenfolge: `Filterable`/`FilterOperators` der Spalte, dann die Optionen für den Typ, dann die Standards oben.

### Eigener Editor

`FilterTemplate` an einer Spalte ersetzt den Editor. Er bekommt MudBlazors `FilterContext`; Filterdefinitionen mit der Spalte und einem von MudBlazors `FilterOperator`s macht die Tabelle zu OData:

```razor
<PropertyColumn Property="p => p.Rate" Title="Rate">
    <FilterTemplate>
        <MudButton OnClick="@(() => context.Actions.ApplyFilterAsync(new FilterDefinition<ProductDto>
            { Id = Guid.NewGuid(), Column = context.FilterDefinition!.Column, Operator = FilterOperator.Number.GreaterThanOrEqual, Value = 4m }))">
            Ab Rate 4
        </MudButton>
    </FilterTemplate>
</PropertyColumn>
```

`DataTableFilters.ToOData(...)` macht aus solchen Bedingungen selbst OData-Text, etwa für eine `ITableDataSource`.

**Grenzen**: ein Editor pro Spalte (zwei Filter für *zwischen*); der Filter gilt der Eigenschaft der Spalte, nicht dem, was ein `CellTemplate` anzeigt. Datumswerte werden nach ganzen Tagen in der Zeitzone des Browsers gefiltert.

## Erweiterter Filter

*Erweiterter Filter* öffnet den [Query-Builder](query-builder.md) über den Zeilen: verschachtelte Gruppen *alle / eine* aus Bedingungen auf jeder Eigenschaftsspalte, mit Operatoren und Werteeditoren passend zum Typ (Enum-Werte als Auswahl, Datumswerte mit *heute*, *diese Woche* oder *in den letzten n Tagen*, Listen für *ist eines von*). Die Tabelle hängt sein OData an die übrigen Filter, zeigt es als Chip und hält es in Adresse, gespeicherten Ansichten und geteilten Links.

![Erweiterter Filter](../assets/screenshots/advanced-filter.png){ .shot }

Die Felder sind die Eigenschaftsspalten und jede Referenz-Facette, die keine Spalte ist (z. B. *Kunde* als Auswahl seiner Facettenwerte). `QueryFields` ersetzt sie, etwa um eine Suche in einem referenzierten Set hinzuzufügen:

```razor
<CoworkeeDataTable T="SalesOrderDto" EntitySet="SalesOrders" QueryFields="Fields" ...>

@code {
    private IReadOnlyList<QueryField> Fields => [
        new("Number", L["Number"], QueryFieldType.Text),
        new("Total", L["Total"], QueryFieldType.Number),
        new("CustomerId", L["Customer"], QueryFieldType.Guid) { Lookup = SearchCustomersAsync },
    ];
}
```

`Advanced` gibt die Abfrage heraus (eine `QueryGroup`); `options.DataTable.AdvancedFilter = false` blendet die Schaltfläche in allen Tabellen aus.

## Spalten, Gruppierung und Ansichten

Alles, was der Benutzer einrichtet, gehört zum Zustand der Tabelle und lässt sich speichern, teilen und zurücksetzen.

- **Spalten**: das Spalten-Menü blendet Spalten ein und aus (mit *Alle*, *Keine* und Suche) und sortiert sie per Drag & Drop um. Auch die Spaltenköpfe lassen sich an eine andere Stelle ziehen, ihr rechter Rand ändert die Breite.
- **Gruppierung**: einen Spaltenkopf auf die Zone über den Köpfen ziehen, *Gruppieren* im Menü der Spalte wählen oder Spalten im Gruppier-Menü ankreuzen. Mehrere Spalten gruppieren verschachtelt, in der Reihenfolge der Chips; das &times; eines Chips entfernt seine Ebene. Gruppenzeilen zeigen den Wert und die Anzahl der Zeilen, klappen einzeln oder alle auf und zu und zeigen unter jeder Gruppe die Aggregate der Spalten (`AggregateDefinition`, z. B. einen Durchschnitt).
- **Sortierung**: mehrere Spaltenköpfe anklicken sortiert nach mehreren Spalten.
- **Dichte**: die Dichte-Schaltfläche wechselt zwischen kompakten und großzügigen Zeilen; ohne Wahl entscheidet das Theme.
- **Ansichten**: das Lesezeichen-Menü speichert den aktuellen Zustand unter einem Namen: Suche, Facetten (mit den von Benutzern gewählten Ansichten), Spaltenfilter, den erweiterten Filter, Reihenfolge, Sichtbarkeit und Breite der Spalten, Gruppierung, Sortierung, Seitengröße und Dichte. Ein Klick stellt ihn wieder her, die Speichern-Schaltfläche überschreibt ihn mit dem aktuellen Zustand, der Stern macht ihn zum Standard, der mit der Tabelle öffnet. *Zurücksetzen* kehrt zu den deklarierten Spalten ohne Filter zurück.
- **Teilen**: die Link-Schaltfläche kopiert eine Adresse, die die Tabelle genau so öffnet, samt Layout. Die Adresszeile selbst hält Suche, Facetten, Spaltenfilter und den erweiterten Filter (`?products=...`), eine gefilterte Liste lässt sich also neu laden und als Lesezeichen speichern. `UrlState="false"` schaltet das ab, `StateKey` benennt den Parameter, wenn eine Seite zwei Tabellen desselben Sets zeigt. Die Tabelle folgt auch der Adresse: Ein Link oder der Assistent, der `?products=...` auf der offenen Seite ändert, setzt Suche und Filter, das Layout bleibt.

```razor
<CoworkeeDataTable T="ProductDto" EntitySet="Products" Expand="Brand" ...>
    <Columns>
        <PropertyColumn Property="p => p.Name" />
        <PropertyColumn Property="p => p.Brand!.Name" Title="Brand" />
        <PropertyColumn Property="p => p.Rate" Format="0.00" AggregateDefinition="AverageRate" />
    </Columns>
</CoworkeeDataTable>

@code {
    private static readonly AggregateDefinition<ProductDto> AverageRate = new() { Type = AggregateType.Avg, DisplayFormat = "Ø {value}", NumberFormat = "0.00" };
}
```

Spalten heißen nach ihrer Eigenschaft (`Brand.Name`), Template-Spalten nach ihrem `Title`; Spalten ohne beides (Auswahl, Aktionen) bleiben, wo sie sind. Template-Spalten gruppieren nur mit `Groupable="true"` und einem `GroupBy`.

**Spalten über Navigationen** (`p => p.Brand!.Name`, `o => o.OrderStatus.Code`, auch tiefer: `o => o.Supplier!.Organization!.Country!.Code`) brauchen kein Platzhalterobjekt im DTO: Wo eine Navigation auf dem Weg null ist, bleibt die Zelle leer, auch bei einem Werttyp am Ende (`o => o.Customer.Rating` zeigt nichts statt `0`), und das Gruppieren der geladenen Seite legt die Zeile unter *(leer)*. MudBlazor sortiert und gruppiert seine Zeilen über den unveränderten Ausdruck, und seine Null-Prüfungen der Zelle schützen nur den letzten Schritt; ein Pfad über zwei Navigationen warf deshalb in jeder Zelle, in der die erste null war (ein `CellTemplate` oder `Editable="false"` half nicht: das Grid liest den Wert in jedem Fall zum Bearbeiten). Die Tabelle gibt jeder `PropertyColumn` mit einem Pfad mit Punkt eine null-sichere Zell-, Sortier- und Gruppierfunktion, in jeder Tiefe und auch in den Zeilen offener Gruppen, außer die Spalte setzt eigene `SortBy` oder `GroupBy`. Die OData-Pfade, die die Tabelle sendet (`$orderby=Brand/Name`, `$apply=groupby((Brand/Name))`), bleiben gleich, und der Server sortiert und gruppiert leere Navigationen selbst. Ausdrücke, die kein reiner Eigenschaftspfad sind (`p => p.Brand.Name.ToUpper()`), behalten das Verhalten von MudBlazor.

**Gruppen des ganzen Ergebnisses**: Gruppiert listet die Tabelle jede Gruppe des gefilterten Ergebnisses mit ihrer Zeilenzahl auf, zugeklappt, nach Wert sortiert (absteigend, wenn die Gruppierspalte absteigend sortiert ist); Werte lesen sich wie in ihrer Facette (der übersetzte Text eines Enums). Eine Anfrage zählt sie (`$apply=groupby`, oder die Kopie einer [Client-Entity](client-entities.md) im Browser), Zeilen laden erst, wenn eine Gruppe aufgeht. Eine offene Gruppe zeigt die Gruppen der nächsten Gruppierspalte, die letzte Ebene ihre Zeilen: auf die Gruppe gefiltert, sortiert wie die Tabelle ohne die Gruppierspalten, mit einem Pager je Gruppe oder im Endlos-Modus scrollend innerhalb der Gruppe (so hoch wie ihre Zeilen, höchstens `EndlessHeight`). Die Zeilen behalten Spalten, Zeilenaktionen, Zeilenlinks, Detailzeilen, Auswahl, Reihenfolge, ausgeblendete Spalten und Breiten der Tabelle; offene Gruppen bleiben offen, wenn Filter, Suche oder Live-Updates die Zahlen neu laden, und schließen sich, wenn sich die Gruppierspalten ändern. Die Summe unter den Gruppen zählt das ganze Ergebnis.

Eine Tabelle über eine `DataSource` oder ein `IODataClient` ohne `GroupAsync` gruppiert stattdessen die geladene Seite: Die Tabelle sortiert zuerst nach den Gruppierspalten, damit eine Gruppe auf der nächsten Seite weitergeht; Anzahl und Aggregate einer Gruppe beziehen sich auf die geladene Seite. Decorators von `IODataClient` reichen `GroupAsync` an den Client weiter, den sie umhüllen.

**Wo Ansichten liegen**: in der Benutzereinstellung `Table.Views` des [Einstellungsmoduls](../modules/settings.md), sie folgen dem Benutzer also auf jedes Gerät. Ohne angemeldeten Benutzer oder ohne Einstellungsmodul bleiben sie im Local Storage des Browsers. Wer sie woanders ablegen will, ersetzt `ITableViewStore` in DI:

```csharp
builder.Services.AddScoped<ITableViewStore, MyTableViews>();
```

`CurrentState` liefert den Zustand als `DataTableState` (nur, was vom deklarierten Layout abweicht), zum Beispiel für eigene Links; `DataTableState.Encode()` ergibt den Wert für den Query-Parameter.

## Seiten oder endloses Scrollen

Mit `PageMode="FromSettings"` (Standard) folgt eine Tabelle der Einstellung **Tabellenzeilen** (`DataTable.DefaultPageMode`): `Pager` (Standard) oder `EndlessScroll`. Administratoren legen sie unter *Einstellungen → System* für alle fest, jeder Benutzer kann sie unter *Meine Einstellungen* überschreiben; offene Tabellen wechseln, sobald gespeichert ist. `PageMode="Pager"` oder `PageMode="EndlessScroll"` legt es für eine Tabelle fest.

Mit Seiten und gruppiert scrollen die Zeilen innerhalb der Tabelle (`FillHeight`, Standard `true`): Die Tabelle ist höchstens `Height` hoch (Standard `EndlessHeight`, `calc(100vh - 300px)`), Spaltenköpfe und Gruppierzone bleiben oben, die waagrechte Scrollleiste bleibt am unteren Rand der sichtbaren Zeilen und Pager oder Gesamtzahl direkt darunter, eine breite oder gruppierte Liste braucht also keinen Weg ans Seitenende und zurück. Unter 960 px scrollt die Seite die Tabelle wie bisher. `Height` setzt, was die Seite der Tabelle lässt (z. B. `Height="600px"` oder `Height="calc(100vh - 220px)"`), `FillHeight="false"` lässt die Seite die ganze Tabelle scrollen.

Endloses Scrollen zeigt eine Liste mit festem Kopf (`Height`, sonst `EndlessHeight`) und der Gesamtzahl darunter. Gerendert werden nur die sichtbaren Zeilen; die Zeilen kommen beim Scrollen in Blöcken von `PageSize` (mindestens 50) und bleiben, bis sich die Abfrage ändert, Zurückscrollen braucht also keine Anfrage. Die Gesamtzahl kommt für sich (siehe [Die Gesamtzahl](#die-gesamtzahl)); die Facetten kommen wie bei Seiten in einer eigenen Anfrage. Sortieren, Suche, Facetten, Spaltenfilter, Auswahl, Realtime-Neuladen, Export (immer das ganze gefilterte Ergebnis) und Client-Entities funktionieren wie mit Seiten.

Gruppiert scrollt jede offene Gruppe für sich (siehe [Gruppen des ganzen Ergebnisses](#spalten-gruppierung-und-ansichten)). Nur wo die Tabelle die geladene Seite gruppiert (eine `DataSource`), zeigt sie Seiten mit dem Hinweis *Gruppierte Zeilen werden seitenweise angezeigt.* und scrollt wieder, sobald die Gruppierung entfernt ist. Ein Block, der zu laden beginnt, lädt zu Ende, auch wenn die Tabelle weiterscrollt; hin- und herscrollen fragt jeden Block also einmal an.

```razor
<CoworkeeDataTable T="SalesOrderDto" EntitySet="SalesOrders" PageMode="DataTablePageMode.EndlessScroll" EndlessHeight="70vh" ...>
```

### Die Gesamtzahl

Die Zeilen warten nie auf die Gesamtzahl. Eine Seite fragt den Server ohne `$count`: Bei einer großen Menge mit einem selektiven Filter kann das Zählen weit länger dauern als die ersten Zeilen zu finden (gemessen: 0,1 s für 25 Zeilen, 51 s für dieselben Zeilen mit `$count=true`).

- Eine erste Seite mit weniger Zeilen als die Seitengröße ist die Gesamtzahl: Es wird nicht gezählt.
- Sonst zählt eine eigene Anfrage (`$top=0&$count=true`, gleicher Filter) im Hintergrund. Solange zeigt der Pager *1-25 von vielen*, *Weiter* öffnet die nächste Seite und *Letzte Seite* ist deaktiviert; endloses Scrollen wächst um die Blöcke, die gekommen sind, und zeigt *50+ Zeilen* unter den Zeilen. Kommt die Anzahl, zeigen Pager oder Gesamtzahl sie, ohne die Zeilen neu zu laden.
- Eine Seite nach der letzten Zeile (die Zeilen endeten genau mit einer Seite) geht zurück auf die letzte Seite.
- Sortieren und Blättern behalten die Anzahl ihres Filters. Ein neuer Filter, eine Suche oder eine Facettenauswahl beendet eine noch laufende Zählung, ihre eigene Gesamtzahl gewinnt. Neu laden (Speichern, Löschen, eine Realtime-Änderung) zählt neu und zeigt bis zur neuen Anzahl die alte.
- `TotalCount` und `TotalCountChanged` tragen nur echte Gesamtzahlen: Sie ändern sich, wenn die Zählung (oder eine kurze Seite) sie ergeben hat.
- Eine [Client-Entity](client-entities.md), die im Browser antwortet, zählt wie bisher mit den Zeilen; Karten zeigen ihre erste Seite sofort, *Mehr laden* bleibt, bis die Gesamtzahl erreicht ist; Gruppen zählen wie bisher mit ihrer Gruppenanfrage; Exporte fragen nach keiner Anzahl.

Nichts einzustellen: Es ist das Verhalten jeder Tabelle.

## Zeilen-Links

`RowHref` lässt jede Zeile auf eine Adresse führen, `OnRowClick` führt stattdessen Code aus. Ein Klick auf die Zeile öffnet sie, Klicks auf ihre Buttons und ihre Checkbox nicht. Jede solche Zeile bekommt in der Aktionsspalte einen Öffnen-Button, den Tastaturnutzer mit Tab und Enter erreichen; mit `RowHref` ist er ein echter Link (mittlere Maustaste, in neuem Tab öffnen). `RowActions="false"` lässt die Aktionsspalte weg; der Klick auf die Zeile bleibt.

```razor
<CoworkeeDataTable T="EmployeeDto" EntitySet="Employees" RowHref="@(e => $"/people/{e.Id}")">
```

```razor
<CoworkeeDataTable T="EmployeeDto" EntitySet="Employees" OnRowClick="OpenAsync">
```

Hat eine Tabelle beides, gewinnt `RowHref`, wo es einen Link liefert; Zeilen, für die es `null` liefert, rufen `OnRowClick` auf.

## Zeilenklassen

`RowClassFunc` gibt einer Zeile zusätzliche CSS-Klassen; `null` gibt keine. Die Bibliothek bringt `cw-row-error` mit: eine Tönung und einen Balken am Anfang in der Fehlerfarbe des Themes, lesbar in hell und dunkel. Das Request-Log markiert damit abgewiesene Anfragen:

```razor
<CoworkeeDataTable T="RequestLogDto" EntitySet="RequestLog" RowClassFunc="@(e => e.StatusCode == 429 ? "cw-row-error" : null)">
```

Eigene Klassen funktionieren genauso; gestylt werden sie über `tr.eigene-klasse > td`. Klickbare Zeilen behalten daneben ihre Klasse `cw-clickable`.

## Export

Der Export-Button der Werkzeugleiste (`Exportable`, standardmäßig an) bietet Excel, CSV und JSON der aktuellen Ansicht: Filter, Suche, Facetten, Sortierung und die sichtbaren Eigenschaftsspalten der Zeile selbst (Spalten über eine Navigation wie `Brand.Name` bleiben weg) mit den Spaltentiteln als Köpfen, benannt nach `ExportFileName` (auch der Name der Datei, die der Server schreibt). Bei einem OData-Set schreibt der Server die Datei: ein Dialog zeigt Phase, Zeilen und Prozent mit *Abbrechen*, speichert die Datei über einen einmaligen Link und übergibt einen großen Export an den Hintergrund, der mit einem Hinweis zum Herunterladen endet; zu viele Exporte gleichzeitig (`429`), eine ungültige Abfrage, eine Zeitüberschreitung oder eine verlorene Verbindung erscheinen als Fehler. *Export planen* (Berechtigung `DataTransfer.ExportSchedules`) mailt dieselbe Ansicht nach Zeitplan. Siehe [Import und Export](../web/import-export.md#fortschritts-stream-und-einmaliger-download).

`ExportProgressDialog.ShowAsync(dialogs, title, entitySet, query, fileName)` startet denselben Dialog von einem eigenen Button; `ExportQueries.Of(format, odataQuery, columns, fileName)` baut die Abfrage; Spalten sind Feldnamen oder `(Field, Header)`-Paare, maskiert mit `ExportColumns.Format`. CSV-Exporte, vom Server und von einer `DataSource`, entschärfen Werte, die Tabellenkalkulationen sonst als Formel ausführen würden.

## Der Assistent und die Tabelle

Jede Tabelle ist eine Liste, die der [Assistent](../modules/ai.md#den-nutzer-fuhren) für den Benutzer lesen und ändern (`read_page`, `set_table_state`) und zeigen (`highlight`) kann: Suchfeld, *Neu*, Export, Ansichten und Spalten tragen die Anker `table:<key>:search|new|export|views|columns` (`data-guide`), jede Facette `facet:<key>:<gruppe>`, jede Zeile die Klasse `cw-guide-row-<id>` unter `data-guide-table="<key>"` (Anker `row:<key>:<id>`). `<key>` ist `StateKey`, sonst das Entity-Set in Kleinbuchstaben.

`OnCreateWith` nimmt die Werte von `open_create` des Assistenten („zeig mir, wie ich eine Bohrmaschine anlege“ öffnet den Anlegen-Dialog mit vorausgefülltem Namen); der Benutzer speichert selbst. Schlüssel sind Eigenschaften des Zeilentyps (nie `Id`), Werte höchstens 500 Zeichen. Der Knopf *Neu* ruft es ohne Werte auf, wenn `OnCreate` nicht gesetzt ist.

```razor
<CoworkeeDataTable T="ProductDto" EntitySet="Products" OnCreateWith="CreateAsync" CreatePermission="@CatalogPermissions.Manage" ... />

@code {
    private Task CreateAsync(IReadOnlyDictionary<string, string> values) =>
        ProductDialog.ShowAsync(Dialogs, new ProductForm { Name = values.GetValueOrDefault("Name") ?? string.Empty });
}
```

## Bearbeitungsdialoge

Für einfache Modelle reicht ein erzeugter Dialog:

```csharp
if (await Dialogs.ShowEditAsync("Edit brand", model) is { } saved)
{
    await Snackbar.RunAsync(() => Api.SaveBrandAsync(id, saved), "Brand saved");
}
```

Bearbeitungsdialoge sind Seitenblätter in voller Höhe, die von der Seite hereingleiten, auf die der Benutzer geklickt hat, auf breiten Bildschirmen zweispaltig.

![Bearbeitungsdialog](../assets/screenshots/edit-sheet.png){ .shot }

Mit `meta => ...` konfigurierst du das `MudExObjectEditForm` (Beschriftungen, Reihenfolge, Editoren). Mit einer Speicherfunktion bleibt der Dialog offen und zeigt die Meldungen der API, wenn das Speichern scheitert:

```csharp
await Dialogs.ShowEditAsync(L["New product"], model, saved => Api.SaveProductAsync(id, saved), meta =>
{
    meta.Property(p => p.BrandId).WithLabel(L["Brand"])
        .RenderWith<ODataPicker, Guid>(p => p.Value)
        .WithAdditionalAttribute(nameof(ODataPicker.EntitySet), "Brands");
    meta.Property(p => p.ImageDataUrl).WithLabel(L["Image"]).RenderWith<ImageDataUrlEdit, string?>(p => p.Value);
});
```

| Editor | für |
|---|---|
| `ODataPicker` | einen Fremdschlüssel: sucht in einem OData-Entity-Set über eine Texteigenschaft |
| `OptionalODataPicker` | einen optionalen Fremdschlüssel (`Guid?`): wie `ODataPicker`, Leeren ergibt null |
| `ImageDataUrlEdit` | ein Bild, gespeichert als Data-URL |

`TextProperty` beider Picker (Standard `Name`) nimmt mehrere Eigenschaften, durch Kommas getrennt: `.WithAdditionalAttribute(nameof(ODataPicker.TextProperty), "FirstName,LastName")` zeigt *Eva Schulz*, fragt nur diese Spalten ab, sortiert nach ihnen und findet eine Zeile, wenn jedes getippte Wort in einer davon vorkommt (*eva sch*).

### Chip-Listen

In einer `ObjectEdit`-Meta rendert `ChipListMeta.RenderAsChips` eine `IReadOnlyList<string>`-Eigenschaft als Chips über die volle Breite des Formulars, mit MudEx' `MudExTagField<string>`: Enter, Leerzeichen, Komma oder Zeilenumbruch, Einfügen (eine eingefügte Liste wird in Chips zerlegt) oder das Verlassen des Felds fügen sie hinzu; das &times; eines Chips entfernt ihn. Die Aktion konfiguriert das Tag-Feld, z. B. `SearchFunc` (Vorschläge), `ValidateChip` (Fehlertext eines ungültigen Werts, `null` bei einem gültigen) und `IsChipClosable` (Chips, die sich nicht entfernen lassen):

```csharp
meta.Property(f => f.Scopes).RenderAsChips(e =>
{
    e.Label = L["Scopes"];
    e.SearchFunc = (text, _) => Task.FromResult(known.Where(s => s.Contains(text, StringComparison.OrdinalIgnoreCase)));
    e.ValidateChip = s => ScopePattern().IsMatch(s) ? null : L["Letters, digits and . _ : - only"];
    e.IsChipClosable = s => s != "openid";
});
```

Die Eigenschaft muss eine `IReadOnlyList<string>` sein. Die Konfigurationsaktion setzt Komponentenparameter direkt, der Aufruf steht deshalb zwischen `#pragma warning disable BL0005` und `restore`.

`ShowSideSheetAsync<TDialog>` öffnet eine eigene Dialogkomponente genauso, `ConfirmAsync` fragt vor etwas, das sich nicht rückgängig machen lässt.

## Ein eigener Listen-Look

Werkzeugleiste, Menüs und Aktionsspalte sind der Standard-Look der Tabelle. Eine Seite, die einen anderen braucht (eine eigene Filterleiste über den Zeilen, einen Layout-Dialog, Kopfzeilenmenüs zum Sortieren und Filtern, Karten), behält die Tabelle für Zeilen, Seiten, Abfragen und Zustand und ersetzt nur die Teile. Jeder Parameter unten ist optional; ohne sie sieht die Tabelle aus und verhält sich wie bisher.

**Eigene Spaltenauswahl.** `ColumnChooserContent` ersetzt das Spaltenmenü in der Werkzeugleiste; sein Kontext ist die Tabelle. `LayoutColumns` listet die benannten Spalten in ihrer Reihenfolge (`Key`, `Title`, `Visible`), `SetColumnsAsync(keys)` zeigt diese Spalten in dieser Reihenfolge und blendet den Rest aus. Ein Dialog mit Live-Vorschau rendert eine zweite Tabelle desselben Sets (`Toolbar="false"`, `SavedViews="false"`, `UrlState="false"`, kleine `PageSize`) und übergibt deren Spalten bei *Übernehmen*:

```razor
<CoworkeeDataTable T="ShipmentDto" EntitySet="Shipments">
    <ColumnChooserContent>
        <MudButton OnClick="() => ChooseColumnsAsync(context)">@L["Columns"]</MudButton>
    </ColumnChooserContent>
    <Columns>...</Columns>
</CoworkeeDataTable>

@code {
    private async Task ChooseColumnsAsync(CoworkeeDataTable<ShipmentDto> table)
    {
        // der Dialog zeigt table.LayoutColumns als Pillen und liefert die sichtbaren Schlüssel in ihrer Reihenfolge
        if (await LayoutDialog.ShowAsync(Dialogs, table.LayoutColumns) is { } visible)
        {
            await table.SetColumnsAsync(visible);
        }
    }
}
```

**Eigenes Ansichtenmenü.** `ViewMenuContent` ersetzt das Lesezeichenmenü; `CurrentState` liest den ganzen Zustand (Suche, Facetten, Filter, Spalten, Sortierung), `ApplyStateAsync(state)` stellt einen wieder her, auch aus Code (vor dem ersten Rendern wird er angewendet, sobald das Grid existiert). Layouts, die woanders liegen, etwa in den eigenen Einstellungen der App, gehen so; *Standard wiederherstellen* ist `ApplyStateAsync(DataTableState.Empty)`.

```razor
<ViewMenuContent>
    <LayoutSelect Layouts="_layouts" Current="context.CurrentState" OnSelect="layout => context.ApplyStateAsync(layout.State)" />
</ViewMenuContent>
```

**Spalten per Drag and Drop.** `ReorderableColumns` (standardmäßig an) lässt Benutzer einen Spaltenkopf an eine andere Stelle ziehen; die neue Reihenfolge gehört wie jede andere Layoutänderung zu `CurrentState` (`ColumnOrder`), Ansichten und `ApplyStateAsync` behalten sie.

**Eigene Filterleiste.** `Toolbar="false"` entfernt die Werkzeugleiste und die Filterchips über den Zeilen. Die Seite rendert Suche, Sortierung und Facetten selbst und bindet sie: `@bind-SearchText` (die Tabelle meldet auch einen Text, den sie selbst gesetzt hat: ihr Feld, eine Ansicht, die Adresse), `@bind-Sort` (eine Liste von `DataTableSort`; ein Klick in den Kopf meldet zurück), `FacetGroups` mit `Selection` für eine `FacetBar` oder ein `FacetPanel`, `FacetsLoaded`, wenn neue Zahlen da sind, und `TotalCount` / `TotalCountChanged` für „15.258 Sendungen“:

```razor
<MudTextField @bind-Value="_search" Placeholder="@L["Search"]" DebounceInterval="500" />
<MudSelect T="DataTableSort" Value="_sort.FirstOrDefault()" ValueChanged="s => _sort = [s]">...</MudSelect>
@if (_table is not null)
{
    <FacetBar Groups="_table.FacetGroups" Selection="_table.Selection" />
}
<MudText>@L["{0:N0} shipments", _count]</MudText>

<CoworkeeDataTable T="ShipmentDto" EntitySet="Shipments" @ref="_table" Toolbar="false" @bind-SearchText="_search" @bind-Sort="_sort"
                   FacetsLoaded="_ => StateHasChanged()" TotalCountChanged="c => _count = c">
```

**Kopfzeilenmenüs mit Sortierung und Facetten.** `ColumnFilterSort="true"` setzt *Sortierung* (*Aufsteigend*, *Absteigend*) oben in jeden Spaltenfilter. Eine Spalte mit Facette listet in ihrem Filter schon die Werte der Facette mit ihren Zahlen (siehe [Spaltenfilter](#spaltenfilter)), vom Server oder aus der Browser-Kopie einer [Client-Entity](client-entities.md), so sortiert und filtert das Kopfzeilenmenü an einer Stelle.

**Keine Aktionsspalte.** `RowActions="false"` lässt die Spalte mit den Knöpfen Öffnen, Bearbeiten, Löschen und Verlauf weg. Zeilen mit `RowHref` oder `OnRowClick` öffnen weiter per Klick; sie verlieren den Tastatur-Link des Öffnen-Knopfs, also bekommt die Zeile oder ihre erste Zelle einen eigenen Link, wo Tastaturnutzer einen brauchen.

**Karten.** `ItemTemplate` rendert eine Karte je Zeile, `View` schaltet zwischen `Table` (Standard) und `Cards`. Die Karten nutzen die Abfrage der Tabelle (Filter, Suche, Facetten, Sortierung) in Seiten von `PageSize`, die erste Seite sobald die Ansicht wechselt (auch vom endlosen Scrollen); die nächste Seite lädt, sobald das Ende der Karten ins Bild scrollt (oder per *Mehr laden*). Ein Klick auf eine Karte öffnet sie wie eine Zeile. Das Grid bleibt verborgen hinter den Karten, Spalten und Sortierung behalten also ihren Zustand, wenn die Seite zurückschaltet. Die Karten liegen in einem responsiven Raster; `--cw-card-width` (Standard `320px`) setzt die kleinste Breite einer Karte.

```razor
<MudToggleGroup T="DataTableView" @bind-Value="_view">...</MudToggleGroup>
<CoworkeeDataTable T="ShipmentDto" EntitySet="Shipments" View="_view" PageSize="20" RowHref="@(s => $"/shipments/{s.Id}")">
    <ItemTemplate>
        <ShipmentCard Shipment="context" />
    </ItemTemplate>
    <Columns>...</Columns>
</CoworkeeDataTable>
```

## Einträge der Werkzeugleiste

Ein Paket kann eine Komponente in die Werkzeugleiste jeder Tabelle über einem OData-Set legen: `new DataTableToolbarItem(typeof(MyComponent))` in DI registrieren. Die Komponente bekommt die Tabelle als Parameter `Table` (`IDataTable`: `EntitySet`, `Expand`, `CurrentQuery`, `ReloadAsync()`). Der [Client-Entity-Schalter](client-entities.md#der-schalter-in-der-tabelle) kommt so in die Tabelle.

## Andere Datenquellen

Standardmäßig fragt die Tabelle `EntitySet` über OData ab. `DataSource` nimmt stattdessen eine beliebige `ITableDataSource<T>`, zum Beispiel Zeilen, die im Browser liegen:

```csharp
public sealed class LocalProducts(ProductStore store) : ITableDataSource<ProductDto>
{
    public Task<ODataPage<ProductDto>> QueryAsync(ODataQuery query, CancellationToken cancellationToken = default) =>
        Task.FromResult(store.Query(query));
}
```

Die Abfrage trägt den OData-Text, den die Tabelle baut (Filter aus Suche und Facetten, Sortierung, `Top`/`Skip`), die Quelle beantwortet also diese Teilmenge. `EntitySet` benennt weiterhin Ansichten und URL-Parameter. Auch die Facetten kommen aus der Quelle: eine zweite Abfrage mit `Top = 0`, `Count = false`, `Facets = true` und der Auswahl getrennt vom übrigen Filter in `FacetContext` (siehe [Facetten](#facetten)). Eine Quelle, die einen eigenen Endpunkt fragt, schickt den Kontext mit (Header `Coworkee-Facets`, `FacetContextDto.Encode()`), und der Endpunkt reicht ihn an `IODataQueries.QueryAsync<T>(route, set, query, facets: true, facetContext, ct)` weiter, sodass jede Facettengruppe wie auf der OData-Route ohne ihre eigene Auswahl zählt; ohne ihn zählt jede Gruppe mit dem ganzen Filter. Siehe [Abfragen im Code](../web/odata.md#abfragen-im-code).

CSV- und JSON-Export nutzen die Quelle (jede öffentliche Eigenschaft eines einfachen Typs, nicht nur die sichtbaren Spalten); Excel-Export, geplante Exporte und Import bleiben bei OData-Sets.
