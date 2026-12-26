# OData und Facetten

Jede Entity wird mit einer Zeile zu einem OData-Set. Tabellen, Exporte und externe Tools lesen darüber, du schreibst also keine Listenabfragen.

```csharp
[DependsOn(typeof(CoworkeeODataModule))]
public sealed class MyAppCatalogModule : CoworkeeModule
{
    public override void ConfigureServices(ModuleServiceContext context)
    {
        context.Services.AddODataEntity<Brand>("Brands", CatalogPermissions.Brands.View);
        context.Services.AddODataEntity<Product>("Products", CatalogPermissions.Products.View);
    }
}
```

| Anfrage | Ergebnis |
|---|---|
| `GET /odata/Products?$filter=Rate gt 20&$orderby=Name&$top=25&$skip=50&$count=true` | eine Seite, Gesamtzahl |
| `GET /odata/Products?$expand=Brand` | Produkte mit ihrer Marke |
| `GET /odata/Products({id})` | ein Produkt |
| `GET /odata/Products?$select=Name,Rate` | nur diese Spalten |

Die Berechtigung des Sets wird bei jedem Aufruf geprüft, und Mandanten- und Soft-Delete-Filter gelten wie überall. `$top` ist auf 1000 begrenzt, dazu gelten weitere [Abfragegrenzen](#abfragegrenzen). Ungültige Abfragen bekommen ein `400` mit Problem Details.

Das Service-Dokument (`GET /odata`) und `GET /odata/$metadata` führen jedes Set und jeden Eigenschaftsnamen des Modells auf. Sie verlangen deshalb auf jeder Route eine Anmeldung (sonst `401`), unabhängig von den Berechtigungen des Benutzers. `Coworkee:OData:AnonymousMetadata` (`CoworkeeODataOptions.AnonymousMetadata`, Standard `false`) öffnet beide wieder für Clients, die das Modell anonym lesen. Die Sets behalten ihre Prüfungen.

- **Namen** in der URI gelten unabhängig von Groß- und Kleinschreibung, ein camelCase-Client darf also `$filter=name eq 'x'`, `$orderby=price` oder `$expand=brand` senden. `Coworkee:OData:CaseInsensitive` (Standard `true`) schaltet das ab. Antworten auf `/odata` behalten die Namen der C#-Eigenschaften (`Name`); eine [Route mit anderen Namen](#routen-mit-anderen-namen) antwortet in camelCase.
- **Enum-Eigenschaften** kannst du mit Namen (`Status eq 'Shipped'`) und mit der Zahl des Members (`Status ne 16`) vergleichen; `in` braucht Namen.
- **Abfrageoptionen** brauchen ihr `$`: `filter=` wird nicht gelesen.
- **Fehler:** Eine Antwort `400` erklärt ODatas eigene Fehler in `detail`. Andere Fehler einer Abfrage (etwa wenn EF sie nicht übersetzen kann) haben kein Detail und werden protokolliert, weil ihre Meldungen Zeilenfilter zitieren können.

### Schlüssel außer `Id`

Ist eine andere Eigenschaft der Schlüssel eines Sets, gibst du sie mit `Key` an. Sie kann jeden primitiven Typ haben:

```csharp
services.AddODataEntity<Country>("Countries", MasterDataPermissions.View, o => o.Key(c => c.IsoAlpha2Code));
```

`GET /odata/Countries('DE')` liest eine Zeile (`/odata/Ranks(2)` bei einem Zahlenschlüssel). Listen, `$count`, Facetten, die globale Suche (die Id des Treffers ist der Schlüssel), Exporte, Berichte und `query_data` funktionieren wie bei jedem Set.

Manche Funktionen sprechen Zeilen über eine Guid-`Id` an und lehnen eine Entity ohne sie schon bei der Registrierung ab: Anhänge an Datensätzen, Social (Kommentare, Tags, Bewertungen, Reaktionen), Workflows, Entity-Historie, Webhook-Events für Entities und `AddExtendedAttributes`. Client-Entities lassen solche Sets auf dem Server. Eine Entity, die neben einem anderen OData-Schlüssel eine Guid-`Id` hat, kann sie alle weiterhin nutzen.

Importe, die vorhandene Zeilen aktualisieren (Update oder Upsert, `AddODataImport` mit Id), finden Zeilen über den Schlüssel des Sets, der eine Guid sein muss. Bei anderen Schlüsseln registrierst du den Import ohne Id (nur Anlegen), sonst wirft die Registrierung eine Exception.

### Routen mit anderen Namen

Erwartet ein Client andere Eigenschaftsnamen (camelCase-JSON, Namen einer älteren API), gibst du ihm eine zweite Route über dieselben Sets:

```csharp
services.AddCoworkeeODataRoute("rt/odata", route => route
    .CamelCase()                                                       // name, isoAlpha2Code, eta
    .Alias<IAuditable>(e => e.CreatedAt, "creationTime")              // eine Basisklasse oder ein Interface: jeder Typ damit
    .Alias<IAuditable>(e => e.ModifiedAt, "lastModificationTime")
    .FacetsOnWildcardPrefer());                                        // der Standard; false baut Facetten nur für "cn.facets"
```

`/rt/odata/Shipments?$filter=creationTime gt 2026-01-01T00:00:00Z&$orderby=creationTime&$select=name,creationTime&$expand=customer` funktioniert und antwortet mit diesen Namen. Den C#-Namen einer Eigenschaft mit Alias kennt diese Route nicht.

Die Route hat ein eigenes Modell aus denselben Registrierungen und durchläuft genau dieselben Schritte wie `/odata`: die Berechtigung des Sets, Zeilenfilter, `Hide` und `HideUnless`, berechnete Eigenschaften und ihre Berechtigungen, den Navigations-Scope, die Abfrageprüfungen, `$search` und Facetten. Die Regeln gelten für den C#-Member, egal wie er auf der Route heißt. Eine `HideUnless`-Eigenschaft mit Alias wird also genauso abgewiesen und weggelassen wie unter ihrem eigenen Namen.

Facetten auf der Route verwenden für Feld, Wertpfad und Optionsfilter die Namen der Route, ihre Filter funktionieren dort also als `$filter`. Auch der Header mit dem Facetten-Kontext wird mit diesen Namen gelesen. `ODataRoutes.Find("rt/odata").AliasOf(type, "CreatedAt")` liefert den Alias, für eigenes JSON, das zur Route passen soll. Bekämen zwei Member eines Typs denselben Namen (Groß- und Kleinschreibung zählt nicht), schlägt der Start der App fehl.

`/odata` bleibt, wie es ist: Der Blazor-Client, Berichte, `query_data` und Client-Entities nutzen es.

`query_data`, Berichte und die globale Suche akzeptieren nur C#-Namen, egal über welche Route der Client liest. Ein Alias oder ein Name in lower camel case, der vom C#-Namen abweicht, bekommt dort ein `400` (eine unbekannte Eigenschaft). Ein Client einer Route mit anderen Namen muss sie also zurückübersetzen, bevor er diese Funktionen aufruft. Exporte lesen die Namen einer Route mit `route=` (`/api/v1/data/Shipments/export?route=rt/odata&$filter=creationTime gt 2026-01-01T00:00:00Z`, siehe [Import und Export](import-export.md#export)); ohne diese Angabe verwenden auch sie die C#-Namen.

### Abfragen im Code

`IODataQueries` führt eine Listenabfrage einer Route im Prozess aus, für den aktuellen Benutzer und mit denselben Schritten wie die HTTP-Route. Nutze es für REST-Endpunkte, die aus einem Entity-Set antworten:

```csharp
var page = await odata.QueryAsync<Shipment>("rt/odata", "Shipments", "$filter=state ne 16&$orderby=etd&$top=20&$count=true", facets: true, ct);
if (!page.IsSuccess) return page.Error.ToHttpResult();
var (rows, shaped, count, facets) = page.Value;
```

**Rows.** `Rows` enthält die Entities, wenn die Abfrage sie nicht umformt. Was die Route nicht schreiben würde (ausgeblendete oder geschützte Eigenschaften, Member außerhalb des Modells), wird auf seinen Standardwert gesetzt. Das geschieht über den Setter, das Feld, aus dem EF den Member liest, oder das Feld einer Auto-Property.

**Shaped.** Mit `$select`, `$expand`, `$apply` oder einer `[AutoExpand]`-Navigation stehen die Zeilen stattdessen in `Shaped`: als Dictionaries mit den Namen der Route, mit verschachtelten Navigationen und ohne die Member, die der Benutzer nicht lesen darf. Die ganze Seite landet auch dann in `Shaped`, wenn sich ein ausgeblendeter oder geschützter Member, oder einer, den EF abbildet, auf keinem dieser Wege leeren lässt (ein Getter über ein Feld, das EF nicht kennt). Eine Entity mit so einem Member wird nie herausgegeben.

**Count und Facetten.** `Count` ist mit `$count=true` gesetzt, `Facets`, wenn du sie anforderst, mit den Namen der Route. Eine Seitengröße des Modells (`[Page(PageSize = 50)]`) kürzt die Zeilen wie auf der Route.

**Fehler.** Eine Abfrage, die die Route abweist, kommt als Fehler `Forbidden` oder `Validation` zurück, ein nicht angemeldeter Benutzer bekommt `Unauthorized`. Eine Abfrage, die die Datenbank nicht ausführen kann, wird protokolliert und kommt als Fehler `Validation` ohne ihre Meldung zurück, denn die könnte Zeilenfilter zitieren.

`GetByKeyAsync` liest einen Datensatz über seinen Schlüssel, wie `GET /{route}/{set}({key})`. Der Datensatz öffnet sich wie auf der Route: Die Gruppenauswahl schränkt ihn nicht ein, und [Datenfilter](../features/data-filters.md), die nicht für Details gelten, entfallen. Jedes Set, das er per `$expand` mitbringt, ist weiterhin eine Liste und behält seine Listenfilter.

Die Antwort hat dieselbe Form wie bei `QueryAsync` mit denselben Optionen, aber mit einer Zeile: typisiert in `Rows`, oder in `Shaped` mit den Namen der Route, wenn `$select` oder `$expand` sie umformen. `Count` und `Facets` sind null. `$select` und `$expand` sind die einzigen Optionen:

```csharp
var read = await odata.GetByKeyAsync<Shipment>("rt/odata", "Shipments", id.ToString(), "$expand=containers($select=number),customer", ct);
if (!read.IsSuccess) return read.Error.ToHttpResult(); // NotFound: keine solche Zeile, oder für den Benutzer verborgen
var shipment = read.Value.Shaped!.Single(); // shipment["containers"]: die Container, die die Listenfilter des Benutzers durchlassen
```

Übergib den Wert des Schlüssels als Text (eine Guid, `2`, `DE`; ohne OData-Anführungszeichen). Zeilen werden nach denselben Regeln geleert und umgeformt wie bei `QueryAsync`, und eine Entity mit einem Member, der sich nicht leeren lässt, kommt auch hier in `Shaped` zurück.

- `NotFound` bedeutet, dass es die Zeile nicht gibt oder der Benutzer sie nicht sehen darf.
- Ein Schlüssel, der sich nicht lesen lässt, ergibt einen Fehler `Validation` von `key`.
- Eine andere Option als `$select`/`$expand` ergibt einen Fehler `Validation` von `query`.
- Ein `$expand`, das die Route abweist, kommt als `Validation` oder `Forbidden` zurück.

Beantwortet dein Endpunkt eine `CoworkeeDataTable` (ihre `DataSource`), gib die Facettenauswahl der Tabelle weiter, damit jede Facettengruppe wie auf der Route ohne ihre eigene Auswahl zählt. Dafür nutzt du `ODataQuery.FacetContext` auf dem Client, den Header `Coworkee-Facets` an der Anfrage sowie `FacetContextDto.Decode(header)` und `odata.QueryAsync<T>(route, set, query, facets: true, facetContext, ct)` auf dem Server. Ohne die Auswahl zählt jede Gruppe mit dem ganzen Filter.

Die Tabelle fragt ihre Facetten in einer eigenen Anfrage ab (`Top = 0`, `Facets = true`, ohne Zählung) und ihre Zeilen ohne Facetten. Der Endpunkt muss beides beantworten.

### Das Modell aus EF

Nach Konvention enthält das OData-Modell jede öffentliche Eigenschaft mit öffentlichem Setter und einen Schlüssel namens `Id` oder `{Type}Id`. Setzt du `Coworkee:OData:ModelFromEntityFramework` auf `true` (`CoworkeeODataOptions.ModelFromEntityFramework`), kommen Schlüssel und Eigenschaften aus dem EF-Modell des DbContexts jedes Sets, auch bei externen:

- Jeder Entity-Typ, den die Sets über EF-Navigationen erreichen, bekommt seinen EF-Primärschlüssel. Eine Spalte `PackLineId` neben einer geerbten `Id` ist dann eine normale Eigenschaft, und `$expand=PackLines` funktioniert. (Nach Konvention sind beide Schlüsselkandidaten, der Typ bekommt deshalb keinen Schlüssel und wird ein komplexer Typ.)
- Eigenschaften, die EF ohne öffentlichen Setter abbildet (`public int State { get; private set; }`, eine berechnete Spalte), sind im Modell und lassen sich filtern, sortieren und auswählen.

Solche Eigenschaften kommen nur zu den Typen registrierter Sets hinzu, wo `Hide` und `HideUnless` sie erreichen. Ein Typ, der nur über Navigationen erreichbar ist, behält seine Member nach Konvention (und bekommt seinen EF-Schlüssel). Die App protokolliert beim Start für jede hinzugefügte Eigenschaft eine Warnung.

Die Option ist standardmäßig aus, weil sie Eigenschaften hinzufügt, die vorher nicht im Modell waren. Bevor du sie einschaltest, blende mit `Hide` oder `HideUnless` alles aus, was Benutzer nicht sehen dürfen. Eigenschaften, die ein Set ausblendet, bleiben draußen.

## Facetten

Markiere die Eigenschaften, nach denen Benutzer filtern sollen:

```csharp
using Nextended.Core.Facets;

public sealed class Product : AuditedEntity, IMultiTenant
{
    [ProvideFacet(Label = "Brand", ValuePath = "BrandId", LabelPath = "Brand.Name", ValueType = typeof(Guid))]
    public Guid BrandId { get; set; }

    public Brand? Brand { get; set; }
}
```

### Facetten ohne Attribute

Sollen Entities kein `[ProvideFacet]` haben (ein Modell, das aus einem anderen Repository kopiert wird), deklarierst du ihre Facetten im Code. Mit `Coworkee.CodeGen` machst du das in einer `CodeGenConfig`-Klasse in der Assembly der Entity ([Im Code konfigurieren](../fundamentals/dtos.md#im-code-konfigurieren-fluent)):

```csharp
Facets<Product>(f => f.Facet(x => x.BrandId, o => o.Label("Marke").ValuePath("BrandId").LabelPath("Brand.Name").ValueType<Guid>()));
```

Ohne den Generator macht `FacetRegistry.Register(typeof(Product), nameof(Product.BrandId), f => { f.Label = "Marke"; })` (Nextended.Core) dasselbe beim Start. Registrierungen und Attribute werden zusammen gelesen (`FacetRegistry.GetFacets`): Eine Registrierung an einer Eigenschaft mit `[ProvideFacet]` ändert nur die Werte, die sie setzt, und eine Registrierung an einem Basistyp gilt auch für die abgeleiteten Typen. Entities, die nur Attribute haben, funktionieren wie bisher.

Auch wie eine Facette aussieht, wie ihre Werte verknüpft und wie sie dargestellt werden, kannst du ohne Attribute festlegen. `ConfigureFacet` setzt das, was `[FacetBehavior]`, `[FacetDisplay]` und `[CountryCode]` setzen:

```csharp
services.ConfigureFacet<Shipment>(x => x.LoadingPort, f => f.Display = "port");
services.ConfigureFacet<Shipment>(x => x.OriginCountry, f => { f.Display = FacetDisplayAttribute.Country; f.View = FacetView.Buttons; });
```

`LabelPath` ist ein Dynamic-LINQ-Ausdruck. Heißt eine Navigation wie eines seiner Schlüsselwörter (`Parent`, `It`, `Root`, `New`, ...), braucht sie das Präfix `it.`: `LabelPath = "it.Parent.Name"`. Ohne das Präfix schlägt die Facettenabfrage fehl. `coworkee entity add` schreibt immer `it.`.

Fordert die Anfrage mit `Prefer: odata.include-annotations="cn.facets"` Facetten an (oder mit `"*"`, außer die Route schaltet das ab), enthält die Seite die Facettengruppen unter `@cn.facets`: jede Option mit ihrer Beschriftung, ihrer Anzahl und dem OData-Filterfragment, das sie setzt. Die Zahlen folgen dem aktuellen Filter, wie man es von Filtern in einem Shop kennt.

- Enum-Optionen haben den Membernamen als Wert und Filter (`Status eq 'Shipped'`) und ihren `[Display]`-Namen als Beschriftung. `[Flags]`-Enums führen jedes Flag einzeln auf (`Options has 'Express'`).
- Zahlenbereiche und Datumswerte kommen mit kleinstem und größtem Wert und einem Histogramm.
- `[FacetBehavior]` neben `[ProvideFacet]` oder `services.ConfigureFacet<T>(...)` legt fest, wie die Facette angezeigt wird und wie Werte verknüpft werden (*eines von*, *alle von*, einzeln, mit Ausschluss).
- Mit dem Header `Coworkee-Facets` zählt eine Gruppe ohne ihre eigene Auswahl.

[`CoworkeeDataTable`](../ui/data-table.md#facetten) zeigt die Facetten in Ansichten, die zu ihren Werten passen.

### Wie Facetten gezählt werden

Ein gefiltertes Set mit höchstens `Coworkee:OData:FacetRowLimit` Zeilen (Standard 50.000) wird einmal gelesen, nur mit den Membern, die seine Facetten brauchen, und im Speicher gezählt. `0` schaltet das ab. Das gilt für:

- Listengruppen auf eigenen Eigenschaften der Zeile (Text, Enum, ja/nein, ganze Zahlen)
- Zahlen- und Datumsbereiche mit ihrem Histogramm
- die Optionen [berechneter Eigenschaften](#berechnete-eigenschaften) (ihre Filter laufen beim selben Lesen mit)

Der Rest bleibt eine Datenbankabfrage, eine für alle Listengruppen zusammen:

- Gruppen, deren Wert oder Beschriftung über eine Navigation gelesen wird (`LabelPath = "it.Customer.Name"`)
- `Guid`-, Datums- oder Dezimalwerte in Listengruppen
- `double`- und `float`-Bereiche
- eine Gruppe, die der Benutzer im Header `Coworkee-Facets` gewählt hat (sie zählt ohne ihre eigene Auswahl)
- jede Gruppe eines Sets mit mehr Zeilen als dem Limit, dort dazu drei Abfragen je Bereich

Eine Liste mit einigen tausend Zeilen braucht für ihre Facetten dann drei oder vier Statements statt einem je Gruppe, oder zwei oder drei, wenn die Liste nach Schlüsseln liest.

**Die Zählung am Anfang.** Ist eines der beiden Limits an, beginnt eine Facettenanfrage mit einer Zählung des gefilterten Sets, die über beide Limits entscheidet. Das Lesen braucht danach kein `TOP`. Mit einem `TOP` könnte SQL Server auf früh gefundene Zeilen planen und die ganze Tabelle lesen.

**Zuerst die Schlüssel.** Gelesen werden erst die Schlüssel der passenden Zeilen und dann deren Member per Schlüssel. Bei einem einzigen Lesen unter einem teuren Zeilenfilter (ein Mandanten-Scope mit `EXISTS` über Millionen Zeilen) prüfte SQL Server den Filter für jede Zeile: über fünf Minuten für 11.772 Zeilen statt etwa 3 s. Beide Abfragen gehen durch dieselben Zeilenfilter, denselben Navigations-Scope und dieselben Prüfungen wie die Datenbankabfragen. Eine Liste, die ohnehin [nach Schlüsseln liest](#listen-nach-schlussel), liest die Member gleich unter ihren Schlüsseln.

Im Speicher werden Werte exakt gruppiert. Eine Collation ohne Groß-/Kleinschreibung wie die Standard-Collation von SQL Server würde `Red` und `red` zusammenfassen.

```json
{ "Coworkee": { "OData": { "FacetRowLimit": 50000 } } }
```

Eine Liste, die die ganze Datenbank umfassen kann, kann ihre Facetten ab einer bestimmten Größe weglassen. Mit `Coworkee:OData:MaxFacetRows` bekommt ein gefiltertes Set mit mehr Zeilen keine Facetten (eine leere Liste); das prüft eine Zählung vor jeder Facettenabfrage. Die Zeilen kommen trotzdem, und der Client kann sagen, warum die Facetten fehlen (etwa „Filter enger wählen“). `0` (Standard) zählt die Facetten jedes Sets.

```json
{ "Coworkee": { "OData": { "MaxFacetRows": 20000 } } }
```

Ein Set kann auch eine eigene Grenze haben und seine Filter darüber behalten. `AddODataEntity<Shipment>("Shipments", permission, o => o.MaxFacetRows(20_000))` zählt die Facetten eines größeren gefilterten Sets über seine ersten 20.000 Zeilen (nach Schlüssel) und markiert jede Gruppe mit `SampleRows` und `TotalRows`. `CoworkeeDataTable` zeigt dann „Filterzahlen aus den ersten 20.000 von 210.000 Zeilen“. Eine lokale Kopie des Sets (Client-Entities) zählt über alle ihre Zeilen und fordert deshalb die Facetten aller Zeilen an. Der Server erlaubt das innerhalb von `FacetRowLimit`.

![Marken-Facette mit Anzahlen](../assets/screenshots/products.png){ .shot }

## Regeln pro Zeile

Manche Zeilen sind nicht für alle. Administratoren können ohne Code Filter pro System, Mandant, Gruppe und Rolle ergänzen; siehe [gestaffelte Datenfilter](../features/data-filters.de.md).

Im Code schränkt ein Entity-Filter Listen, Zähler, Facetten und Einzelabfragen gleichermaßen ein:

```csharp
internal sealed class DocumentODataFilter(DocumentVisibility visibility) : IODataEntityFilter<Document>
{
    public Task<IQueryable<Document>> ApplyAsync(IQueryable<Document> query, CancellationToken cancellationToken) =>
        visibility.VisibleAsync(query, cancellationToken);
}

services.AddScoped<IODataEntityFilter<Document>, DocumentODataFilter>();
```

### Kind-Zeilen folgen ihrem Elternteil

Zeilen, die zu einem Elternteil gehören (Punkte eines Gesprächs, Positionen eines Auftrags), sollen genau dann sichtbar sein, wenn das Elternteil es ist. Den Filter des Elternteils musst du dafür nicht wiederholen:

```csharp
services.AddODataChildFilter<TalkItem, Talk>(i => i.Talk);
```

Ein Punkt wird gezeigt, wenn sein Gespräch unter den sichtbaren Gesprächen ist (alle `IODataEntityFilter<Talk>`, Mandant und Soft Delete, so wie `ODataEntityAccess.VisibleAsync<Talk>` sie liefert). Die Abfrage nutzt eine Unterabfrage auf den Fremdschlüssel, keinen Join. Punkte ohne Gespräch sind ausgeblendet. Andere Filter des Kinds gelten zusätzlich.

### Navigationen folgen ihrem Ziel

Über Navigationen erreicht eine Abfrage andere Zeilen: `$expand` (auch `[AutoExpand]`-Navigationen, die auch ohne `$expand` mitgelesen werden), `$filter=Invoices/any(...)`, `$orderby=Customer/Name`, verschachteltes `$count`, `$compute`, `/$count`, Facetten und ihre Beschriftungen, Filter von Export und `query_data`, Felder der globalen Suche, Berichtsfelder. Sie zeigen genau das, was das eigene Set des Ziels dem Benutzer auflistet:

- Eine Sammlung enthält nur die Zeilen, die die `IODataEntityFilter<T>` des Ziels durchlassen, und `any`, `all` und `$count` sehen nur diese.
- Eine einzelne Navigation (`Customer`) ist `null`, wenn ihre Zeile ausgeblendet ist, auf jeder Ebene (`Invoice/Shipment/Customer`), und eine Sammlung unter einer ausgeblendeten Referenz ist leer.
- `$expand` in ein Set, dessen Berechtigung dem Benutzer fehlt, bekommt ein `403`, das die Navigation nennt. In einem `$filter` und hinter einer `[AutoExpand]`-Navigation hat dieses Set keine Zeilen.
- Geschützte Eigenschaften des Ziels (`HideUnless`), ausgeblendete Member einer gemeinsamen Basis und berechnete Eigenschaften mit `Permission` bleiben auch über die Navigation ausgeblendet. Eine Abfrage, die sie nennt, bekommt ein `403`; per `$expand` gelesene Zeilen lassen sie weg.
- Ein Typ mit Zeilenfiltern, aber ohne eigenes Set, bekommt seine Filter ebenfalls.
- Eine Navigation zu einem Basistyp (`Invoice.Shipment` vom Typ `ShipmentBase`) wendet die Filter und Berechtigungen jedes abgeleiteten Sets auf ihre Zeilen an.
- Facetten zählen die eingeschränkten Zeilen. Eine Facettenbeschriftung über eine Navigation (`[ProvideFacet(LabelPath = "it.Customer.Name")]`) zeigt den Schlüssel statt des Namens, wenn der Benutzer die Zeile nicht sehen darf.
- Eine Facette, deren Wert über eine Navigation zu gefilterten Zeilen gelesen wird (`ValuePath = "Buyer.OrganizationId"`, `"it.Customer.Region"`), gruppiert und zählt nur die Ziele, die der Benutzer sehen darf. Eine Zeile mit ausgeblendetem Ziel hat dort keinen Wert, so wie `$expand` `null` zeigt. Sie fällt aus dieser Gruppe heraus wie eine Zeile ohne Ziel, und weder ihr Schlüssel noch ihre Beschriftung erscheinen. Auswahlen in der Gruppe werden wie gewohnt verknüpft (*eines von* behält seine Alternativen).

Die Filter wirken innerhalb der Abfrage, deshalb müssen sie einfache `Where`-Aufrufe auf der übergebenen Abfrage sein. Closures mit Ids, `EF.Parameter`, Unterabfragen und `AddODataChildFilter` sind in Ordnung. Zwei Arten von Filtern lassen sich nicht auf eine Navigation anwenden: einer, der mehr tut (`OrderBy`, `Take`, `Join`, eine neue Abfrage), und einer, der auf der leeren In-Memory-Abfrage scheitert, aus der er gelesen wird, etwa weil er zuerst die Datenbank fragt. `$expand` in so einen Typ bekommt ein `400`, und in einem `$filter` hat der Typ keine Zeilen.

Andere Abfragen sind nicht betroffen, denn geprüft werden nur die Ziele, die eine Abfrage wirklich erreicht, einmal pro Anfrage. Die eigene Liste des Sets nutzt den Filter weiter so, wie er ist. EF-Abfragefilter des DbContext (Mandant, Soft Delete) gelten für Navigationen wie immer.

**Was geprüft wird.** Die Prüfungen laufen auf der Abfrage, die OData bindet, nicht auf ihrem Text. Jede Eigenschaft und Navigation, die `$filter`, `$orderby`, `$compute`, `$apply`, `$select` und `$expand` (auch verschachtelte Optionen) lesen, wird gegen die gesperrten Member des Typs geprüft, von dem sie gelesen wird, und seiner Basistypen. Wird sie über einen Basistyp gelesen, wird auch jedes abgeleitete Set geprüft. `?+$filter=`, `%20$expand=` und `Featured/ Size` werden also wie jede andere Schreibweise geprüft, und ein Literal wie `'a/Note'` gilt nicht als Eigenschaft. Es ist egal, welcher Knoten den Member liest: Aggregate über Entity-Sets (`aggregate(Employees(Salary with max as M))`) und in `$expand` verschachtelte Optionen gehören dazu. Eine Abfrage, die die Prüfung nicht parsen kann, bekommt ein `400`, statt zu laufen.

**`$search`.** Gesucht wird in den Feldern, die eine `ISearchable`-Entity nennt, sonst in den Feldern der [globalen Suche](global-search.md) des Sets (`AddGlobalSearch<T>(s => s.Fields(...))`), sonst in jeder Text-Eigenschaft. In Listen und Exporten findet die Suche nur, was der Benutzer lesen darf (kein `Hide`, kein `HideUnless` ohne die Berechtigung). Ein Suchfeld einer `ISearchable`-Entity (`x => x.FirstName + " " + x.LastName`, `x => x.Note.ToLower()`) fällt weg, wenn ein Member, den es liest, ausgeblendet oder gesperrt ist oder über eine Navigation erreicht wird, deren Ziel Zeilenfilter hat oder eine Berechtigung, die dem Benutzer fehlt.

**Abgewiesen mit `400`.** Parameter-Aliase (`$filter=@a gt 5&@a=Size`) werden abgewiesen, ebenso `$apply` über eine Navigation zu Zeilen mit Zeilenfiltern oder Berechtigungen, weil ein ausgeblendetes Ziel eine Gruppe leerer Werte ergäbe. `$apply` über die eigenen Eigenschaften des Sets oder über Navigationen ohne solche Regeln funktioniert.

**Facetten.** Eine Facette fällt in diesen Fällen weg:

- Ihr Wert- oder Beschriftungspfad liest einen Member, der für den Benutzer gesperrt ist. Das kann eine andere Eigenschaft der Zeile sein als die mit `[ProvideFacet]` (`ValuePath = "ManagerId"`) oder eine hinter einer Navigation (`LabelPath = "it.Customer.Rating"`).
- Ihr Beschriftungspfad ist ein Ausdruck statt eines Pfads und lässt sich deshalb nicht prüfen.
- Ihr Wert wird über eine Navigation gelesen (`ValuePath = "it.Customer.Name"`), auch über einen Owned Type, und der Benutzer darf das Set des Ziels nicht lesen (keine Berechtigung), oder die Zeilenfilter des Ziels tun mehr als `Where` und lassen sich nicht in der Facettenabfrage anwenden.
- Ihre Pfade wurden nicht auf diese Weise geprüft. Die Gruppe fehlt dann, die Anfrage schlägt aber nicht fehl.

Ziele mit einfachen Zeilenfiltern zählen nur ihre sichtbaren Zeilen (siehe oben). Das gilt auch für Schlüssel sowie Zahlen- und Datumsbereiche (`Customer/Id`, kleinster und größter Wert der sichtbaren Ziele). Facettengruppen kommen aus `[ProvideFacet]` an öffentlichen Eigenschaften der Entity. Eine Facette über eine Sammlung (`it.Lines.Id`) wird beim Aufbau des Modells abgewiesen.

**Expand mit Platzhalter.** `$expand=*($levels=2)` in ein Set, das der Benutzer nicht lesen darf, kommt leer zurück statt mit `403`, wie eine `[AutoExpand]`-Navigation.

Zwei Dinge sind nicht abgedeckt: eigener Code, der ohne den Scope Navigationen auf `ODataEntityAccess.VisibleAsync` setzt, und die Funktionen `Title`, `Subtitle`, `Url` und `Thumbnail` der globalen Suche (sie sehen nur die eigenen Spalten der Zeile). `ODataNavigationScope.For(services, typeof(T))` gibt deinen eigenen Abfragen dieselben Regeln: `await scope.ApplyAsync(query, ct)` schränkt jede Navigation in der Abfrage ein, außerhalb der Zeilen, die `VisibleAsync` geliefert hat.

### Listen nach Schlüssel

Eine Liste liest zuerst die Schlüssel ihrer sichtbaren Zeilen. Sieht der Benutzer höchstens `Coworkee:OData:KeyedRowLimit` Zeilen des Sets (Standard 50.000), kommen eine Zählung und ein Lesen ihrer Schlüssel vor allem anderen. Seite, `$count`, `$apply`-Gruppen, Facetten und die Seiten einer lokalen Kopie werden dann unter diesen Schlüsseln gelesen, weiterhin mit allen Filtern (Mandant, Soft Delete, Zeilenfilter, Navigations-Scope, `$filter`). `0` schaltet das ab.

Ein teurer Zeilenfilter (ein Mandanten-Scope mit `EXISTS` über Millionen Zeilen) läuft dann nur einmal, für die Schlüssel. Bedingungen ohne passenden Index prüfen die gelisteten Zeilen statt der ganzen Tabelle. Ein Beispiel auf SQL Server: 282 von 19.007 sichtbaren Sendungen, gefiltert nach Abholdatum, brauchten 39 s für die Zählung und 66 s für eine Seite mit 25. Mit den Schlüsseln zuerst dauert die Anfrage etwa 2,5 s, und eine Seite mit 1.000 Zeilen für eine lokale Kopie 2 s statt 40 s.

Ohne diesen Schritt gelesen werden: ein einzelner Datensatz (`/odata/Shipments(id)`), ein Set ohne eigenen einzelnen Schlüssel und ein Set, von dem der Benutzer mehr Zeilen sieht als das Limit.

Die Zählung wird je Set und Partition (Benutzer, Mandant, Client, Gruppenauswahl) zwei Minuten gemerkt, und jedes Lesen der Schlüssel frischt sie auf. Eine Listenanfrage kostet deshalb nur das Lesen der Schlüssel (etwa 0,8 s für diese 19.007 Sendungen). Die Schlüssel selbst werden bei jeder Anfrage gelesen, eine neue Zeile erscheint also sofort. `query_data` des Assistenten liest nach Schlüsseln ohne die Zählung, weil seine Schlüssel die Gesamtzahl ergeben ([die Tools des Assistenten](../modules/ai.md#werkzeuge)).

```json
{ "Coworkee": { "OData": { "KeyedRowLimit": 50000 } } }
```

## Berechnete Eigenschaften

Ein Wert, der aus anderen Spalten oder anderen Tabellen berechnet wird, ist eine `ODataComputedProperty` des Sets. Die Datenbank wertet sie aus, deshalb funktionieren `$filter`, `$orderby` und `$select` damit. Zurückgegeben wird sie nur, wenn `$select` sie nennt:

```csharp
internal sealed class ShipmentProperties : IODataComputedPropertySource
{
    private static readonly Expression<Func<Shipment, string>> Display = s => s.Number + " / " + s.HouseBill;

    public IEnumerable<ODataComputedProperty> Properties(ODataEntityRegistry registry) =>
        [new(typeof(Shipment), "Reference", typeof(string), row => ODataComputedProperty.Inline(Display, row))];
}

services.AddSingleton<IODataComputedPropertySource, ShipmentProperties>();
```

```http
GET /odata/Shipments?$select=Id,Reference&$orderby=Reference&$filter=contains(Reference, 'HB-1')
```

Ein Ausdruck über die eigenen Spalten der Zeile funktioniert auf jedem Set, auch auf einem Set einer [externen Datenbank](../fundamentals/persistence.md#externe-datenbanken). Für eine Unterabfrage auf eine andere Tabelle nimmst du `ComputedQueryRoot.Of<T>()` als Quelle; das braucht den eigenen DbContext der App.

`Permission` blendet die Eigenschaft für Benutzer ohne die Berechtigung aus, `Exported` macht sie zur Exportspalte, und `Facet` gibt ihr eine Facettengruppe. Eine C#-Eigenschaft nur mit Getter (`public string Display => ...`) ist keine Spalte, und das OData-Modell lässt sie weg. Für so einen Wert nimmst du eine berechnete Eigenschaft.

## Eigenschaften ausblenden

Halte interne Felder aus dem Modell heraus, dann werden sie weder ausgeliefert, noch kann jemand danach filtern:

```csharp
services.AddODataEntity<Document>("Documents", DocumentPermissions.Documents.View, d => d.BlobKey);
```

`Hide` und `HideUnless` akzeptieren auch Member, die eine Basisklasse deklariert (`o => o.Hide(s => s.Tags)` mit `Tags` auf `ShipmentBase`). Meist gibt das EDM jedem Set eine eigene Kopie der Member der Basis, sie verschwinden also nur aus diesem Set.

Anders ist es, wenn eine Navigation auf die Basisklasse zeigt (`Invoice.Shipment` vom Typ `ShipmentBase`). Dann hat das EDM die Basis als eigenen Typ, den alle abgeleiteten Sets teilen, und ein ausgeblendeter Member lässt sich nicht für ein Set allein entfernen. Er bleibt im Modell, wird aber auf dem Set, das ihn ausblendet, für alle abgewiesen, wie eine `HideUnless`-Eigenschaft, deren Berechtigung niemand hat. Er wird nicht serialisiert, `$filter`, `$orderby`, `$select` und `$expand` mit seinem Namen bekommen ein `403`, und Exporte, Berichte und Suche lassen ihn weg. Andere Sets der Basis behalten ihn. Die App protokolliert beim Start eine Warnung.

Zeilen, die über eine Navigation zur Basis erreicht werden, lassen die ausgeblendeten Eigenschaften und Navigationen ihres eigenen Sets weg (`Stickers?$expand=Owner($expand=Stickers)` hat keine Sticker an Besitzern, deren Set sie ausblendet).

### Eigenschaften hinter einer Berechtigung

Manche Felder sind nur für bestimmte Benutzer gedacht, Gehälter etwa für die Personalabteilung. `HideUnless` behält eine Eigenschaft im Modell, hält sie aber von Benutzern ohne die Berechtigung fern:

```csharp
services.AddODataEntity<Employee>("Employees", HrPermissions.Employees.View, o => o
    .Hide(e => e.PasswordResetToken)
    .HideUnless(e => e.Salary, HrPermissions.Salaries)
    .HideUnless(e => e.BirthDate, HrPermissions.PersonalData));
```

Für einen Benutzer ohne die Berechtigung:

- Listen und Einzelabrufe lassen die Eigenschaft weg (mach sie im DTO des Clients nullable, damit sie leer ankommt und nicht als `0`);
- `$filter`, `$orderby`, `$select`, `$expand`, `$apply`, `$compute` und Facettenfilter, die sie nennen, bekommen ein `403`, auch über eine Navigation (`Manager/Salary`);
- ihre Facettengruppe fehlt;
- Exporte lassen die Spalte weg und lehnen Filter darauf ab;
- Berichte bieten das Feld nicht an und gruppieren, aggregieren und filtern nicht danach;
- die globale Suche findet nichts über diese Eigenschaft (eigene `Title`- oder `Subtitle`-Funktionen dürfen sie auch nicht zeigen);
- `list_data_sets` und `query_data` des Assistenten führen sie nicht auf, liefern sie nicht und filtern nicht danach;
- die Entity-Historie lässt ihre Änderungen weg, und eine Wiederherstellung fasst sie nicht an;
- Webhooks eines Endpunkts, dessen Besitzer die Berechtigung fehlt, lassen sie weg.

Geprüft wird pro Berechtigung, nicht pro Zeile. Das Audit-Log für Admins (`Audit.View`) zeigt weiterhin jede Änderung.

## Abfragegrenzen

`$top` ist auf `Coworkee:OData:MaxTop` begrenzt (Standard 1000). Die übrigen Abfragegrenzen von OData sind ebenfalls Optionen von `Coworkee:OData`. Sie gelten überall, wo die Bibliothek eine Abfrage eines Aufrufers liest:

- die Entity-Sets auf jeder Route, `IODataQueries` und Exporte
- `query_data` (MCP und der Assistent)
- Facettenfilter (`FacetResponse.FilterAsync`) und Zeilenfilter aus Code (`ODataEntityAccess.FilteredAsync`, etwa Mail-Empfänger)
- Berichte, auch mit berechneten Quellen

Parst dein eigener Code Optionen, prüfst du sie mit `ODataLimits.Check(options, services)`.

| Option | Standard | Begrenzt |
|---|---|---|
| `MaxTop` | 1000 | Zeilen einer Seite (`$top`) |
| `MaxNodeCount` | 100 | Knoten von `$filter` und `$orderby` (jeder Operator, jede Eigenschaft, jedes Literal und jeder Funktionsaufruf); eine Suche, die `contains` über 20 Felder mit `or` verknüpft, überschreitet 100 |
| `MaxAnyAllExpressionDepth` | 1 | verschachtelte `any`/`all` |
| `MaxExpansionDepth` | 2 | verschachtelte `$expand`; 0 erlaubt jede Tiefe |
| `MaxOrderByNodeCount` | 5 | Eigenschaften in `$orderby` |

```json
{ "Coworkee": { "OData": { "MaxNodeCount": 200, "MaxExpansionDepth": 3 } } }
```

Mit Werten unter 1 (unter 0 bei `MaxExpansionDepth`) startet die App nicht. Erhöhe die Grenzen nur so weit, wie ein Client es braucht, denn größere Grenzen erlauben jedem Benutzer teurere Abfragen. Senden die Clients eines Sets lange Filter (ein Dashboard, das viele gewählte Werte mit `or` verknüpft), gib diesem Set eine eigene Knotengrenze, statt sie für alle Sets zu erhöhen:

```csharp
services.AddODataEntity<Shipment>("Shipments", ShippingPermissions.Shipments.View, o => o.MaxNodeCount(1000));
```

Sie gilt überall, wo die Abfragen dieses Sets geprüft werden: auf seinen Routen (`/odata` und jeder [Route mit anderen Namen](#routen-mit-anderen-namen)), in `IODataQueries`, Exporten, Facettenfiltern, Zeilenfiltern aus Code und `query_data`. Für eigene Prüfungen liefert `ODataLimits.Settings(services, entityType)` die Grenzen für die Zeilen eines Sets, samt seiner eigenen Knotengrenze. Ein Wert unter 1 wirft bei der Registrierung eine Exception.

## Aus dem Blazor-Client

`IODataClient` baut die URL und liest Werte, Anzahl und Facetten:

```csharp
var page = await odata.QueryAsync<BrandDto>("Brands", new ODataQuery { OrderBy = "Name", Top = 1000, Count = false });
```

Der BFF leitet `/odata` mit dem Token des Benutzers an die API weiter.

OData schreibt Enums mit Namen (`"Status":"Shipped"`, `[Flags]` als `"Red, Blue"`). `IODataClient`, `ApiClientBase`, die Proxys der [Anwendungsdienste](application-services.md), [Client-Entities](../ui/client-entities.md) und `Coworkee.Client` lesen und schreiben JSON mit `CoworkeeJson.Web` (Namespace `Coworkee.Contracts`). Das sind die Web-Standards plus `JsonStringEnumConverter`, damit lassen sich Namen und Zahlen in normale und `[Flags]`-Enums lesen. Eigene Optionen leitest du davon ab (`new JsonSerializerOptions(CoworkeeJson.Web) { WriteIndented = true }`); die gemeinsame Instanz ist schreibgeschützt.

## Client-Entities

Markierst du eine Entity mit `[ClientEntity]`, halten Blazor-Clients eine Kopie ihres Sets und fragen sie lokal ab; siehe [Client-Entities](../ui/client-entities.md).

## Export und Import

Du kannst jedes Entity-Set mit `$filter`, `$search` und `$orderby` der Liste als Excel, CSV oder JSON exportieren. `AddODataImport` macht ein Set über einen Assistenten importierbar, mit Spaltenzuordnung, Vorschau, Upsert, Probelauf, Hintergrundjobs und Rückgängig:

```http
GET /api/v1/data/Products/export?format=csv&$filter=Rate gt 10&$orderby=Name
```

```csharp
services.AddODataImport("Brands", (Guid? id, AddEditBrandRequest row) => new AddEditBrandCommand(id, row));
```

![Import-Ergebnis](../assets/screenshots/import.png){ .shot }

Mehr dazu steht unter [Import und Export](import-export.md).
