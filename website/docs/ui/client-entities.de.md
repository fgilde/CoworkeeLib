# Client-Entities

Eine Client-Entity ist ein [OData-Set](../web/odata.md), von dem der Browser eine Kopie behält. Solange die Kopie lädt, geht jede Abfrage weiter an den Server. Sobald sie vollständig ist, laufen Filter, Suche, Sortierung, Gruppierung, Blättern und Facetten im Browser, ohne Umweg über das Netz. Danach kommen Änderungen auf dem Server als kleine Deltas an.

**Wozu**: Listen, die Benutzer den ganzen Tag filtern (Aufträge, Kunden, Artikel, Tickets), antworten sofort. Der Server sieht einen Download pro Benutzer statt einer Abfrage pro Klick, und die Tabelle bleibt bedienbar, wenn die API langsam ist.

**Wann nicht**: bei Sets mit Millionen Zeilen, bei Zeilen, die ein Benutzer nicht auf dem Gerät haben darf, und bei Daten, die sich jede Sekunde ändern.

Diese Seite führt Schritt für Schritt durch eine Demo-App, die aus dem Template entstanden ist. Ihr Vertriebsmodul hat 100.000 Aufträge (*Vertrieb → Aufträge*); das Modul gehört zur Demo, im Template ist es nicht enthalten. Das Template richtet nur den Client ein: `--client-entities` (`clientEntities`, standardmäßig aus; Entities der Spezifikation mit `clientEntity` schalten es ein) fügt das Paket und `AddCoworkeeClientEntities()` aus Schritt 3 hinzu.

```mermaid
sequenceDiagram
    participant T as Tabelle oder eigene UI
    participant S as ClientEntitySet
    participant API as Server
    T->>S: Abfrage
    S->>API: OData-Abfrage (noch nicht lokal)
    S->>API: changes (Version, Zeilenzahl)
    S->>API: Seiten von /odata/SalesOrders?$orderby=Id&$filter=Id gt (letzte Id)&$top=1000&$select=…
    Note over S: jede Runde in IndexedDB abgelegt, ein Neuladen macht dort weiter
    Note over S: vollständig als Spalten, indiziert, in IndexedDB abgelegt
    T->>S: Abfrage
    S-->>T: lokal beantwortet
    API-->>S: Realtime-Ereignis / eigenes Speichern / Intervall
    S->>API: changes seit Version
    S->>API: /odata/SalesOrders?$filter=Id in (...)
```

## Schritt 1: Entity und OData-Set

Jede Entity mit `Guid`-Schlüssel und OData-Set kann Client-Entity werden. Mit `IAuditable` (aus `AuditedEntity`) kann der Client nur das holen, was sich geändert hat; mit `[Realtime]` bekommt er Änderungen anderer Benutzer sofort.

```csharp title="MyApp.Sales/Domain/SalesOrder.cs"
[Realtime(SalesPermissions.Orders.View)]
[ClientEntity]
public sealed class SalesOrder : AuditedEntity, IMultiTenant
{
    public required string Number { get; set; }

    [ProvideFacet(Label = "Customer", ValuePath = "CustomerId", LabelPath = "Customer.Name", ValueType = typeof(Guid), Order = 3)]
    public Guid CustomerId { get; set; }

    public Customer? Customer { get; set; }

    [ProvideFacet(Label = "Status", Order = 0)]
    public SalesOrderStatus Status { get; set; }

    [ProvideFacet(Label = "Order date", Type = FacetType.DateRange, Order = 4)]
    public DateTimeOffset OrderDate { get; set; }

    public decimal Total { get; set; }

    public Guid TenantId { get; set; }
    // Channel, Region, Items …
}
```

```csharp title="MyApp.Sales/SalesModule.cs"
services.AddODataEntity<SalesOrder>("SalesOrders", SalesPermissions.Orders.View);
services.AddODataEntity<Customer>("Customers", SalesPermissions.Orders.View);
```

Mehr als `[ClientEntity]` braucht der Server nicht. Die Zeilen werden über das OData-Set selbst geladen. Deshalb gilt für die Kopie alles, was auch für eine Abfrage gilt: die Berechtigung des Sets, Mandanten- und Soft-Delete-Filter, Zeilenfilter (`IODataEntityFilter`) und versteckte Eigenschaften.

Manche Entities können das Attribut nicht haben, etwa eine Klasse aus einer anderen Bibliothek oder die Tabelle einer [externen Datenbank](../fundamentals/persistence.md#externe-datenbanken). Sie spiegelst du mit `o.For<TEntity>()` in den Optionen oder über ihren [Anwendungsdienst](#schritt-2-einstellungen-optional). Alle drei Wege führen zur selben Kopie.

## Schritt 2: Einstellungen (optional)

Die Einstellungen eines Sets werden in dieser Reihenfolge angewendet: die Standardwerte, das Attribut, die Optionen, sein Anwendungsdienst und zuletzt die [Überschreibung](#zur-laufzeit-andern-die-seite-lokale-kopien) eines Administrators:

| Einstellung | Standard | |
|---|---|---|
| `BatchSize` | 1000 | Zeilen pro Seite beim Herunterladen, höchstens `Coworkee:OData:MaxTop` |
| `ParallelPages` | 1 | wie viele Seiten des Downloads gleichzeitig laden (auch die Blöcke geänderter Zeilen). Der Download macht jeweils bei der letzten Id weiter; die zweite Seite einer Runde überspringt die erste (`$skip`), die Datenbank liest diese also zweimal. Erhöhe den Wert nur, wo die Abfrage des Sets schnell und das Netz der Engpass ist |
| `MaxRows` | 50 000 | größere Sets bleiben auf dem Server; `[ClientEntity(MaxRows = …)]` setzt den Wert pro Entity |
| `Expand` | keins | die Navigationseigenschaften, die die Kopie enthält, wie in `$expand` (`[ClientEntity(Expand = "Customer")]` oder die Optionen). Ohne Angabe entscheidet die erste Abfrage eines Besuchs; siehe unten |
| `RefreshInterval` | 5 Minuten | wie oft Clients nach Änderungen fragen |
| `Enabled` | `true` | `false` lässt eine markierte Entity auf dem Server |
| `ChangedAt` | keine | Datumseigenschaften, die angeben, wann eine Zeile angelegt oder geändert wurde, für Entities ohne `IAuditable` (Tabellen einer [externen Datenbank](../fundamentals/persistence.md#externe-datenbanken)); ohne sie wird ein solches Set bei jeder Aktualisierung vollständig geladen |
| `Overlap` | 5 Sekunden | wie weit jede Aktualisierung vor die letzte zurückgeht, um späte Commits und abweichende Uhren abzufangen |
| `Copy` | keine | `Memory` oder `Sqlite` gibt den Clients diese Engine vor (fehlt SQLite in der App, wird der Speicher verwendet); ohne Angabe entscheidet die Client-App; `Off` ist `Enabled = false` |
| `DefaultMode` | `Client` | wo Abfragen für Benutzer laufen, die im Schalter der Tabelle nicht gewählt haben (`Client` oder `Server`) |

=== "Optionen"

    ```csharp
    services.AddCoworkeeClientEntities(o =>
    {
        o.Default.MaxRows = 20_000;
        o.For<Product>(s => s.RefreshInterval = TimeSpan.FromMinutes(1));   // gespiegelt ohne Attribut
        o.For<Brand>(s => s.Enabled = false);                               // markierte Entity abgeschaltet
    });
    ```

    Dieses Beispiel hat eine Tabelle ohne `IAuditable`, die Lagerartikel einer externen ERP-Datenbank, die ein Job jede Minute neu schreibt. Es gibt das Datum an, an dem man Änderungen erkennt. Außerdem schaut es weiter zurück, weil eine Zeile bis zu einen Lauf nach ihrem Datum ankommen kann:

    ```csharp
    services.AddCoworkeeClientEntities(o => o.For<StockItem>(s =>
    {
        s.ChangedAt = [nameof(StockItem.UpdatedAtUtc)];
        s.Overlap = TimeSpan.FromMinutes(5);
    }));
    ```

    Die Standardwerte können auch aus der Konfiguration kommen (`Coworkee:ClientEntities:Default`).

!!! tip "Expand angeben"
    Ein Set hat eine Kopie pro Besuch. Ohne `Expand` verwendet sie das Expand der ersten Abfrage, die sie erreicht. Fragt zuerst eine Seite mit einem anderen Expand als die Liste (ein Dashboard-Widget, ein Picker), bleibt die Liste für diesen Besuch auf dem Server. Ihre Kopie liegt dann unter einem anderen Schlüssel, und das kostet beim nächsten Besuch einen Download.

    Mit `Expand` enthält die Kopie diese Eigenschaften, egal wer zuerst fragt, und jede Abfrage, deren Expand darin enthalten ist, wird lokal beantwortet. Abfragen mit `$select` oder `$search` starten nie eine Kopie, weil keine Kopie sie beantworten könnte.

=== "Pro Anwendungsdienst"

    Ein [Anwendungsdienst](../web/application-services.md) kann die Entity angeben, die er schreibt, und die Einstellungen ihres Sets enthalten. Die Demo hebt so die Grenze an, denn 100.000 Aufträge sind mehr als die standardmäßigen 50.000:

    ```csharp title="MyApp.Sales/SalesModule.cs"
    services.Configure<ApplicationServiceOptions>(options => options.Configure<ISalesOrderAppService>(service =>
        service.ClientEntity<SalesOrder>(settings => settings.MaxRows = 250_000)));
    ```

    `ClientEntity<TEntity>()` allein spiegelt das Set wie `o.For<TEntity>()`; seine Einstellungen werden zuletzt angewendet. Ein Attribut am Dienst-Interface gibt es bewusst nicht, weil das Interface in den Contracts liegt, die die Entity nicht kennen.

## Zur Laufzeit ändern: die Seite Lokale Kopien

Alles bisher wird im Code festgelegt. Ein Administrator kann es danach ohne Deployment unter *Administration → System → Datentypen* ändern (`/cw/admin/local-copies`, `Settings.Manage`, nur System-Mandant; die Seite kommt mit `AddCoworkeeClientEntities`). Sie listet **jedes** Set auf, das eine Kopie haben könnte (jedes OData-Set mit einer `Guid`-`Id`), ob im Code markiert oder nicht, mit:

| Spalte | |
|---|---|
| Lokale Kopie | *Nur Server* (keine Kopie), *Speicher* (Spalten im Speicher, in IndexedDB aufbewahrt), *SQLite* (eine Datenbank im Browser) oder *Automatisch* (gespiegelt, die Client-App wählt die Engine wie bisher). Ein Badge zeigt, wodurch das festgelegt ist: *Standard* (der Code markiert das Set nicht), *Attribut*, *Code* (`o.For<T>()`), *Service* (`ClientEntity<T>()`) oder *Überschrieben* |
| Zeilenlimit, Paketgröße, Parallele Seiten, Aktualisierungsintervall | die Werte, die Clients bekommen (die Paketgröße begrenzt durch `Coworkee:OData:MaxTop`); ein Badge, wenn sie nicht aus den Standardwerten kommen |
| Standardmodus | wo Abfragen für Benutzer laufen, die im Schalter der Tabelle nicht selbst eine Seite gewählt haben: *Browser* oder *Server*; die eigene Wahl eines Benutzers hat weiterhin Vorrang |

*Bearbeiten* öffnet ein Sheet mit denselben Feldern. Bleibt ein Feld leer, gilt, was der Code sagt (der Hilfetext zeigt den aktuellen Wert). *Zurück zu dem, was der Code sagt* entfernt die Überschreibung des Sets. Steht ein Set auf SQLite, die App hat aber keine [SQLite-Engine](#sqlite-im-browser-optional) (kein `AddCoworkeeClientEntitiesSqlite` oder ein Client ohne natives SQLite), zeigt die Seite *SQLite ist in dieser App nicht verfügbar*, und die Clients behalten diese Kopie im Speicher.

![Datentypen: Products auf Speicher mit einem Aktualisierungsintervall von einer Minute, beides als Überschrieben markiert](../assets/screenshots/local-copies-dark.webp){ .shot loading=lazy }

*Products* auf *Speicher* umgestellt, mit Aktualisierung jede Minute; die Badges zeigen, dass beide Werte aus einer Überschreibung kommen.

![Das Sheet Lokale Kopie von Products mit lokaler Kopie Speicher und Aktualisierung 60 Sekunden](../assets/screenshots/local-copy-edit-dark.webp){ .shot loading=lazy }

Die Überschreibungen stehen im Abschnitt `Coworkee:ClientEntities:Sets` der App-Konfiguration, mit einem Eintrag je Entity-Set. Wie bei den anderen [Einstellungsseiten](../modules/settings.md) werden sie in `cw.ConfigurationEntries` gespeichert, und nur das, was von appsettings abweicht. Denselben Abschnitt kannst du in `appsettings.json` verwenden:

```json
{
  "Coworkee": {
    "ClientEntities": {
      "Sets": {
        "Products": { "Copy": "Sqlite", "MaxRows": 100000, "RefreshInterval": "00:01:00" },
        "Brands": { "Copy": "Off" },
        "AuditEntries": { "Copy": "Memory", "DefaultMode": "Server", "BatchSize": 500, "ParallelPages": 2 }
      }
    }
  }
}
```

| Schlüssel | Werte |
|---|---|
| `Copy` | `Off` lässt ein markiertes Set auf dem Server; `Memory` oder `Sqlite` spiegelt in dieser Engine auch ein Set, das der Code nicht markiert; ohne Angabe gilt der Code |
| `MaxRows`, `BatchSize`, `ParallelPages` | Zahlen über 0 |
| `RefreshInterval` | ein `TimeSpan` (`"00:00:30"`) |
| `DefaultMode` | `Client` oder `Server` |

Die Überschreibung wirkt nach Attribut, Optionen und Dienst. Sie entscheidet nur, ob und wie Clients kopieren, was ein Benutzer ohnehin lesen darf; Berechtigungen, versteckte Eigenschaften und Zeilenfilter bleiben wie bei jeder Kopie auf dem Server.

Die API liest den Abschnitt live (`IOptionsMonitor`). Eine Änderung wirkt sofort auf dem Server, der sie gespeichert hat, und auf den anderen innerhalb des Neuladeintervalls der Konfiguration (15 Sekunden). Jeder offene Client wird benachrichtigt (Topic `global:client-entities`), lädt das Manifest neu und beginnt nur die Kopien von vorn, deren Einstellungen sich geändert haben. Eine Tabelle, die so ein Set zeigt, fragt erneut, entweder lokal mit den neuen Einstellungen oder auf dem Server.

Engine und Standardmodus kannst du auch im Code festlegen: `o.For<Product>(s => (s.Copy, s.DefaultMode) = (ClientEntityCopy.Sqlite, ClientEntityDefaultMode.Server))`.

Ohne Überschreibungen ändert sich nichts: Das Manifest nennt keine Engine, und die Engine der Client-App entscheidet wie bisher je Zeilentyp.

## Schritt 3: der Client, eine Zeile

Füge dem WebAssembly-Projekt das Paket `Coworkee.Client.Blazor.ClientEntities` hinzu und registriere es nach `AddCoworkeeClient`:

```csharp title="MyApp.Web.Client/Program.cs"
builder.Services.AddCoworkeeClient(baseAddress, ...);
builder.Services.AddCoworkeeClientEntities();
```

Ab jetzt fragt jede `CoworkeeDataTable` und jeder `ODataPicker` bei einem gespiegelten Set die lokale Kopie, sobald sie vollständig ist. Die Seite der Demo ist eine gewöhnliche Datentabelle; von Client-Entities ist darin nirgends die Rede:

```razor title="MyApp.Web.Client/Pages/Sales/SalesOrders.razor"
<CoworkeeDataTable @ref="_table" T="SalesOrderDto" EntitySet="SalesOrders" Expand="Customer" SearchFields="SearchFields" ...>
    <Columns>
        <PropertyColumn Property="o => o.Number" />
        <PropertyColumn Property="o => o.Customer!.Name" />
        ...
    </Columns>
</CoworkeeDataTable>
```

### Der Schalter in der Tabelle

Jede Tabelle über einem gespiegelten Set bekommt ein Bedienelement in ihrer Werkzeugleiste (`ClientEntitySwitch`, von `AddCoworkeeClientEntities` hinzugefügt):

- **Symbol**: ein Computer, solange im Browser gesucht wird, eine Wolke, solange auf dem Server gesucht wird.
- **Ring** darum: der Fortschritt des Downloads. Er dreht sich, während die Kopie sich aktualisiert oder als eine Datei ankommt (SQLite holt die ganze Kopie als einen Snapshot, bis dahin gibt es keine Zeilen zum Zählen). Er ist grün, wenn die Kopie aktuell ist, orange bei einem Set, das zu groß zum Spiegeln ist, und rot, wenn der Abgleich fehlgeschlagen ist. Der Tooltip sagt dasselbe in Worten.
- **Menü**: *Im Browser suchen* (sobald die Kopie vollständig ist), *Auf dem Server suchen* und *Vergleichen und das Schnellere wählen*. Der Vergleich führt die aktuelle Abfrage der Tabelle (Filter, Suche, Facetten, Sortierung, eine Seite) auf jeder Seite dreimal aus. Eine Meldung zeigt die Medianzeiten und ob beide gleich viele Zeilen gefunden haben, danach wird die schnellere Seite gewählt. Eine Abfrage, die die Kopie nicht beantworten kann (eine Eigenschaft, die dem Zeilentyp fehlt, eine Funktion, die sie nicht kennt), wird nicht verglichen. Die Meldung sagt das, und die Tabelle sucht auf dem Server, wohin solche Abfragen ohnehin gingen. Ergänzt du die fehlende Eigenschaft im Zeilentyp, kann der Browser sie beantworten.
- **Häkchen**: zeigt, wohin die Abfragen der Tabelle gerade gehen. Ist der Browser gewählt, die Kopie aber noch nicht lokal (der erste Download, eine wiederhergestellte Kopie bis zu ihrer ersten Aktualisierung), steht es bei *Auf dem Server suchen*, und der andere Eintrag heißt *Im Browser suchen (wird geladen…)*. Die Tabelle sucht auch dann auf dem Server, wenn das Set zu groß zum Spiegeln ist, wenn der Download fehlgeschlagen ist oder wenn der Abgleich pausiert und es keine Kopie gibt.

![Die Produkttabelle mit geöffnetem Menü des Schalters: Searching locally, Search in the browser angehakt](../assets/screenshots/products-local-copy-light.webp){ .shot loading=lazy }

Die Produkte der Template-App mit lokaler Kopie: Der grüne Ring zeigt, dass die Kopie aktuell ist, das Menü zeigt, wo die Tabelle sucht.

Die Wahl wird je Set in der Benutzereinstellung `Table.ClientEntityModes` gespeichert, der Benutzer hat sie also auf jedem Gerät. Die Kopie wird auch dann weiter abgeglichen, wenn die Tabelle auf dem Server sucht, der Wechsel zurück geht deshalb sofort. Ändern sich die lokalen Zeilen, lädt der Schalter seine Tabelle neu. Du kannst auch im Code wählen: `ClientEntities.SetModeAsync("SalesOrders", ClientEntityMode.Server)`.

Der Schalter funktioniert auch außerhalb einer Tabelle, etwa in der eigenen Werkzeugleiste oder im Kopf der Seite: `EntitySet` nennt das Set, `Table` (optional) ist die Tabelle, die er neu lädt und deren Abfrage er vergleicht. Ohne Tabelle vergleicht er die erste Seite des ganzen Sets.

```razor
<ClientEntitySwitch EntitySet="Shipments" Table="_table" />
```

Die Kopie wird aktualisiert

- direkt nachdem dieser Client etwas gespeichert hat (jedes erfolgreiche `POST`, `PUT`, `PATCH` oder `DELETE` über einen `HttpClient` der App, die generierten Proxies der Anwendungsdienste eingeschlossen),
- wenn die Entity `[Realtime]` hat und jemand anderes sie geändert hat,
- alle `RefreshInterval`.

Beim Abmelden werden alle Kopien aus dem Browser-Speicher entfernt. Ein Set, das der Benutzer nicht mehr lesen darf (der Server antwortet 403 oder 404), verliert seine Kopie bei der nächsten Aktualisierung.

### Zwischen Besuchen behalten, und wann die Kopie neu beginnt

Die Kopie soll pro Benutzer und Gruppenauswahl nur einmal heruntergeladen werden; danach werden nur noch Änderungen geladen:

- **Fortsetzen**: Der Download blättert über die letzte Id durch das Set (`$filter=Id gt …&$orderby=Id`) und legt jede Runde im Browser-Speicher ab. Nach einem Neuladen, einem geschlossenen Tab oder einer fehlgeschlagenen Anfrage geht es bei der letzten abgelegten Runde weiter, nicht bei null. Der Fortschrittsring zeigt die Zeilen, die schon da sind.
- **Vollständig bleibt vollständig**: Die fertige Kopie ersetzt die Runden. Der nächste Besuch stellt sie wieder her und fragt nur nach den Änderungen seit ihrer Version.
- **Änderungen statt Downloads**: Der Server schickt die Ids geänderter und gelöschter Zeilen, und der Client holt diese Zeilen per Id (`ParallelPages` Blöcke gleichzeitig). Viele Änderungen auf einmal (eine Massenänderung auf dem Server) kommen in Seiten von Ids; die Kopie bleibt solange lokal. Der Feed meldet Änderungen innerhalb seines `Overlap` erneut. Sind alle Werte einer erneut geholten Zeile dieselben wie in der Kopie, gilt das nicht als Änderung: Die Kopie wird nur dann neu gespeichert und ihre Tabellen werden nur dann neu geladen, wenn eine Zeile hinzukam oder wegfiel oder sich ein Wert geändert hat. Nur ein Set ohne `IAuditable` und ohne `ChangedAt` wird bei jeder Aktualisierung neu geladen.
- **Eine wiederhergestellte Kopie antwortet nach ihrer ersten Aktualisierung**: Die Tabelle fragt den Server, bis die Änderungen seit der Version der Kopie da sind und die Zeilen entfernt sind, die inzwischen gelöscht wurden oder die der Benutzer nicht mehr sehen darf. So zeigt die Kopie nie Zeilen, auf die der Benutzer den Zugriff verloren hat, während der Browser geschlossen war.
- **Anderer Benutzer oder Mandant**: Das Manifest des Servers nennt den Besitzer (Benutzer, Mandant, Client). Ist das nicht der Besitzer der abgelegten Kopien, werden alle vom Gerät gelöscht, bevor etwas gelesen wird, auch wenn sich der vorige Benutzer nicht abgemeldet hat (abgelaufene Sitzung). Kopien einer älteren Version ohne Besitzer gelten als die eines anderen Benutzers.
- **Andere Gruppenauswahl**: Die Partition der Kopie enthält die [Gruppenauswahl](../features/identity.md#gruppenbaum-und-geltungsbereich), eine neue Auswahl zeigt also nie Zeilen der alten. Die Kopien der letzten drei Auswahlen bleiben im Browser-Speicher. Wechselt der Benutzer zurück, wird diese Kopie wiederhergestellt, und nur ihre Änderungen werden geladen. Jede Antwort des Änderungs-Feeds enthält die aktuelle Partition des Aufrufers. Gehört eine Kopie zu einer anderen Partition (Auswahl in einem anderen Tab geändert, inzwischen ein anderer Benutzer angemeldet), wird sie sofort aus dem Arbeitsspeicher entfernt, und die Sets beginnen mit der neuen von vorn.
- **Von null** beginnt die Kopie nur, wenn es sein muss: Der Zeilentyp oder die .NET-Laufzeit hat sich geändert (die abgelegten Spalten passen nicht mehr), das Set ist über `MaxRows` hinausgewachsen, der Server bietet das Set nicht mehr an oder der Benutzer hat die Berechtigung verloren (403, 404), oder die Kopie gehört zu einem anderen Benutzer, einem anderen Mandanten oder einer Auswahl, die älter ist als die letzten drei.

## Schritt 4: Schreiben

Eine Client-Entity ist eine Kopie zum Lesen; geschrieben wird wie bisher auf dem Server. In der Demo geschieht das über `ISalesOrderAppService` (siehe [Anwendungsdienste](../web/application-services.md)), dessen generierten Client die Seite injiziert:

```csharp title="MyApp.Web.Client/Pages/Sales/SalesOrders.razor.cs"
[Inject] private ISalesOrderAppService Orders { get; set; } = null!;

private Task CancelAsync(SalesOrderDto order) => Snackbar.RunAsync(() => Orders.CancelAsync(order.Id));
```

Ist das `POST` gelungen, fragt die Kopie nach den Änderungen seit ihrer Version, holt den geänderten Auftrag per Id, und die Tabelle lädt neu.

### Änderungen, die kein Datum sieht

Der Feed findet geänderte Zeilen an `ModifiedAt` (oder `ChangedAt`). Manche Änderungen berühren keine solche Spalte. Ein Beispiel ist ein Tag, der einem Auftrag über eine Verknüpfungstabelle zugeordnet wird und den die Kopie mit `Expand = "Tags"` zeigt. Die Kopie wäre dann bis zum nächsten vollen Download veraltet. Melde solche Zeilen mit `IClientEntityChangeLog` (`Coworkee.OData.ClientEntities`) in dem Command, der die Änderung macht:

```csharp
internal sealed class TagOrderHandler(AppDbContext db, IClientEntityChangeLog changes) : IHandler<TagOrder, Result>
{
    public async Task<Result> HandleAsync(TagOrder command, CancellationToken ct)
    {
        db.Add(new OrderTag { OrderId = command.OrderId, TagId = command.TagId });
        changes.Touch<SalesOrder>(command.OrderId);   // mit dem Command gespeichert, in cw.ClientEntityTouches
        return Result.Success();
    }
}
```

Bei der nächsten Aktualisierung lädt jede Kopie diese Zeilen neu, aber nur die, die ihr Benutzer sehen darf (Mandant, Zeilenfilter und Gruppenbereich gelten wie für jede Zeile). Typen ohne Client-Entity-Set werden ignoriert. Tags, Bewertungen, Kommentare und Reaktionen der Bibliothek melden die Entity selbst, wenn sie mit ihrem Typ registriert ist (`Tags<SalesOrder>("SalesOrders")`). Meldungen bleiben `Coworkee:ClientEntities:ChangeLogLifetime` lang erhalten (30 Tage, der Job `coworkee-client-entity-touches` löscht ältere). Eine Kopie, die zuletzt davor aktualisiert wurde, wird neu heruntergeladen.

## Schritt 5: eigene Oberflächen

`ClientEntities.SetAsync<T>` liefert die Kopie eines Sets. Sie ist `null`, wenn der Server das Set diesem Benutzer nicht anbietet.

```csharp
[Inject] private ClientEntities Entities { get; set; } = null!;

var orders = await Entities.SetAsync<SalesOrderDto>("SalesOrders", expand: "Customer");
var top = await orders!.QueryAsync(q => q.Where(o => o.Status == SalesOrderStatus.Open).OrderByDescending(o => o.Total).Take(10));
```

| Member | |
|---|---|
| `QueryAsync(ODataQuery)` | eine OData-Abfrage: lokal, sobald die Kopie vollständig ist; bis dahin und für alles, was lokal nicht geht, auf dem Server |
| `QueryAsync(q => q.Where(…))` | LINQ über die lokalen Zeilen; wartet, bis sie da sind |
| `Items`, `Query()` | die lokalen Zeilen als Liste und als `IQueryable` (leer, bis vollständig); als Spalten gehaltene Zeilen werden beim ersten Zugriff in Objekte umgewandelt, nutz bei großen Sets also besser `QueryAsync(ODataQuery)` |
| `Status`, `Changed` | Zustand, Fortschritt (`Loaded` von `Total`), Version und eine `Revision`, die mit jeder Änderung der Zeilen wächst |
| `WhenLocalAsync()` | ist erledigt, wenn die Zeilen lokal sind; schlägt fehl für Sets, die auf dem Server bleiben |
| `RefreshAsync()` | jetzt nach Änderungen fragen |
| `Mode` | `Client` oder `Server`: wo OData-Abfragen laufen, sobald die Kopie vollständig ist (`ClientEntities.SetModeAsync` merkt es sich auch für den Benutzer) |
| `MeasureAsync(query, side)` | führt eine Abfrage unabhängig vom Modus auf einer Seite aus und liefert Zeit und Zeilenzahl |

Der OData-Client, der die Kopien umgeht, ist unter einem Schlüssel registriert, etwa zum Vergleichen:

```csharp
[Inject(Key = ClientEntitiesServiceCollectionExtensions.ServerKey)] private IODataClient Server { get; set; } = null!;
```

Ein [QuickGrid](https://learn.microsoft.com/aspnet/core/blazor/components/quickgrid) arbeitet direkt auf den lokalen Zeilen:

```razor
<QuickGrid Items="_orders?.Query().Where(o => o.Region == "Nord")">
    <PropertyColumn Property="o => o.Number" Sortable="true" />
</QuickGrid>
```

oder über einen Items-Provider, der auch während des Ladens funktioniert:

```csharp
private GridItemsProvider<SalesOrderDto> Provider => async request =>
{
    var page = await _orders!.QueryAsync(new ODataQuery { Filter = _filter, OrderBy = "Number", Skip = request.StartIndex, Top = request.Count }, request.CancellationToken);
    return GridItemsProviderResult.From([.. page.Items], (int)(page.Count ?? 0));
};
```

`ODataLinq.Filter<T>("contains(tolower(Number),'42')")` und `ODataLinq.OrderBy(rows, "Total desc")` machen aus OData-Text LINQ für Zeilen, die du selbst verwaltest.

## Was lokal läuft

Das Suchfeld einer Tabelle über einer lokalen Kopie fragt nie den Server (im Speicher und in SQLite, auch über verschachtelte Objekte und berechnete Eigenschaften) und wartet nach dem letzten Tastendruck 90 ms statt 300 ms. Auch zwei andere Teile nutzen lokale Kopien:

- Die [Befehlspalette](../web/global-search.md#zuerst-die-lokalen-kopien) findet Datensätze einer lokalen Kopie, bevor der Server antwortet, wenn das Set eine globale Suche hat.
- Der [KI-Assistent](../modules/ai.md#antworten-aus-den-lokalen-daten-des-browsers) beantwortet seine `query_data`-Abfragen einer lokalen Kopie im Browser, in Millisekunden statt mit einer Datenbankabfrage. Abfragen, die die Kopie nicht beantworten kann, gehen an den Server.

Die erste Abfrage eines Sets, die seine Kopie nicht beantworten kann, schreibt eine Warnung mit dem Grund ins Log (spätere auf Debug-Ebene). Beantwortet eine Kopie nichts, obwohl ihr Ring grün ist, siehst du das also in der Browser-Konsole.

Im Code nennt `IClientDataCache.LocalSets` die Sets, die gerade lokal antworten. `QueryLocallyAsync(entitySet, query)` beantwortet eine Abfrage aus der Kopie, als Zeilen nach Feldnamen mit der Gesamtzahl. Kann nur der Server antworten, kommt `null` zurück. Das gilt auch, wenn die Antwort weniger Felder hätte als die des Servers (kein Select und ein Zeilentyp, dem Felder aus `Fields` des Manifests fehlen).

Die lokale Kopie versteht, was Tabellen, Facetten und Picker senden: `eq ne gt ge lt le and or not in`, Arithmetik, `contains startswith endswith tolower toupper trim length year month day hour minute second`, Pfade wie `Customer/Name` (null-sicher) und Literale aller einfachen Typen, Enums eingeschlossen. `$search`, Lambda-Operatoren (`any`, `all`), ein `$expand`, mit dem die Kopie nicht geladen wurde, und alle anderen Funktionen gehen an den Server. Bei Facetten kommen Gruppen und Optionen vom Server; nur die Anzahl wird lokal gezählt. Die Kopie speichert die Facetten des Servers mit ihren Zeilen und fragt sie im Hintergrund neu an, höchstens alle 10 Minuten. Optionen für Werte, die seitdem neu sind, erscheinen dann.

## Performance

WebAssembly interpretiert .NET-Code, deshalb ist Arbeit pro Zeile im Browser teuer: 35 MB JSON zu parsen dauert über 15 Sekunden, 100.000 Texte zu sortieren fast eine Sekunde. Die lokale Kopie ist deshalb wie ein kleiner Spaltenspeicher gebaut und nicht als Liste von Objekten:

- **Spalten**: Jeder Eigenschaftspfad (`Number`, `Customer/Name`, …) ist ein Array von Werten. Zu Objekten werden Zeilen erst, wenn sie angezeigt werden, 25 pro Seite.
- **Indizes**: Ist die Kopie da, werden die Spalten im Hintergrund sortiert, eine nach der anderen und mit einer Pause für die Seite dazwischen. Jede Zeile hat dann den Rang ihres Werts, wie bei einem Datenbankindex.
- **Filter** arbeiten mit den Rängen: `Status eq 'Open'`, `(Total ge 5 and Total lt 10)`, `Options has 'Express'` oder `contains(tolower(Number),'123')` werden einmal pro verschiedenem Wert ausgewertet und ergeben eine Maske über die Zeilen. Vergleiche behalten einen Bereich von Rängen; `contains` durchsucht alle verschiedenen Werte einer Spalte in einem Durchgang statt mit einem Aufruf pro Wert. Nur Bedingungen, die keine Eigenschaft mit einem Literal vergleichen (`length(Name) eq 4`), laufen Zeile für Zeile.
- **Sortierung** folgt dem Index der Spalte; bei mehreren Spalten werden ihre Ränge zu einer Zahl pro Zeile zusammengesetzt. Ein Filter behält diese Reihenfolge, Filtern und Sortieren brauchen also nur einen Durchlauf.
- **Facetten** zählen die Ränge der gefundenen Zeilen, in einem Durchlauf pro Facetten-Eigenschaft, egal wie viele Optionen es gibt. Wert-, Bereichs- und Flag-Optionen addieren dann die Anzahlen der Ränge, die sie annehmen (Bereiche über Präfixsummen). Deshalb kosten 35 Monatsbereiche über 100.000 verschiedene Auftragsdaten nicht mehr als eine Werteliste.
- **Ergebnisse** der letzten 16 Kombinationen aus Filter und Sortierung bleiben erhalten: Für die nächste Seite, einen Gruppenwechsel oder die Rückkehr zu einem früheren Filter wird nur ein Ausschnitt daraus genommen.
- **Speicher**: Spalten und ihre Sortierungen werden als Binär-Arrays (gzip) in IndexedDB geschrieben. Beim Neuladen werden sie in einigen hundert Millisekunden zurückgelesen, Spalte für Spalte mit Pausen dazwischen; bis dahin fragt die Tabelle den Server und zeigt sofort Zeilen.
- **Download**: Nur die Eigenschaften des Zeilentyps werden übertragen (`$select`, verschachteltes `$expand`). Jede Seite setzt bei der letzten Id an (`$filter=Id gt …`). Ein wachsendes `$skip` kommt nie vor, weil die Datenbank dann für jede Seite alle früheren Zeilen erneut lesen müsste. Die Zeilen werden in einem Durchgang gelesen. Packen und Entpacken der abgelegten Kopie pausiert zwischen Spalten und Abschnitten, die Seite bleibt also bedienbar.

Gemessen in Chromium mit den 100.000 Aufträgen der Demo (Release-Build, lokaler Rechner; der Server antwortet aus Postgres auf derselben Maschine):

| | vorher | jetzt |
|---|---|---|
| erster Download, bis lokal | 36 s | 14,5 s |
| Neuladen: erste Zeilen sichtbar | 20,6 s | 2,9 s |
| Neuladen: Abfragen lokal | (nach den 20 s) | 0,3 s nach den ersten Zeilen |

Die folgende Tabelle zeigt nur die Abfragezeit, gemessen mit *Vergleichen und das Schnellere wählen* des [Schalters](#der-schalter-in-der-tabelle). Es ist der Median aus drei Läufen der Tabellenabfrage mit ihren Facetten und 25 Zeilen, jeweils mit einer Bedingung, die verhindert, dass eine Seite ein Ergebnis wiederverwendet. Gemessen am 15.10.2026 mit den Facetten der Demo (Status, Kanal, Flags, Region, Kunde, 35 Monate Auftragsdatum, 16 Summenbereiche, Positionen, bezahlt):

| aktueller Filter | Server | Browser vorher | Browser jetzt |
|---|---|---|---|
| keiner | 216–236 ms | 1.035 ms | 39–56 ms |
| Suche "Hamburg" (3 Textspalten) | 638–661 ms | 516 ms | 152 ms |

"Vorher" ist der Stand vor dem 15.10.2026. Optionsfilter, die kein einfacher Wert sind (`Options has 'Express'`, Bereiche), liefen Zeile für Zeile auf Objekten, und ihre Masken passten nicht in den Zwischenspeicher von 64. Jeder neue Filter musste sie deshalb alle neu berechnen.

Vom Klick auf eine Option im Spaltenfilter, bis die Tabelle das Ergebnis zeigt (Chromium, 15.10.2026):

| Spalte | Browser | Server |
|---|---|---|
| Status, Kanal, Region, Optionen, Bezahlt, Summe | 240–310 ms | 500–600 ms |
| Auftragsdatum (Monat) | 369 ms | 527 ms |
| Nummer (enthält) | 500–680 ms | 835–897 ms |

Vom Klick bis zur gezeichneten Tabelle, lokale Kopie mit Indizes (die Tabelle braucht etwa 130 ms, um eine Seite zu zeichnen, egal welche Seite antwortet):

| | während des Downloads (Server) | lokal |
|---|---|---|
| nach Summe sortieren | 600 ms | 165 ms |
| nach Kunde sortieren | 584 ms | 135–163 ms |
| nächste Seite | 292 ms | 131–136 ms |
| Suche (nach 300 ms Eingabeverzögerung) | 808 ms | 435–458 ms |
| Suche leeren | 938 ms | 286 ms |

Die erste Sortierung nach einer Spalte direkt nach dem allerersten Download kann bis zu 1,5 s dauern, solange diese Spalte noch indiziert wird; nach einem Neuladen kommen die Indizes aus dem Speicher. Die Server-Zahlen während des Downloads enthalten die Arbeit, die der Browser gleichzeitig für den Download leistet.

Die Tests der Bibliothek (`LargeSetTests`, `LocalTableTests`) prüfen dasselbe mit 100.000 Zeilen in .NET.

## SQLite im Browser (optional)

Standardmäßig liegt die Kopie als Spalten im Speicher und gzip-komprimiert in IndexedDB. Das passt für Zeilentypen mit einfachen Eigenschaften. Hat ein Zeilentyp eine Liste unter seinen Eigenschaften (zum Beispiel Tags), wird die Kopie als JSON gehalten. Eine JSON-Kopie von zehntausenden Zeilen braucht nach jedem Neuladen 20 bis 30 Sekunden zum Parsen, und so lange ist der Browser beschäftigt.

Mit dem Paket `Coworkee.Client.Blazor.ClientEntities.Sqlite` bekommt stattdessen jede Kopie eine eigene SQLite-Datenbank im Browser, und EF Core beantwortet die Abfragen der Tabelle mit SQL:

```csharp title="MyApp.Web.Client/Program.cs"
builder.Services.AddCoworkeeClientEntities();
builder.Services.AddCoworkeeClientEntitiesSqlite();
```

Am Server, an den Seiten und an den Einstellungen der Sets änderst du nichts. Schalter, Modi, Deltas und Partitionen funktionieren wie oben beschrieben.

### Welche Kopien

Standardmäßig kommen nur Zeilentypen in SQLite, die die Kopie im Speicher als JSON halten würde. Das sind die mit einer Liste oder einem anderen Typ unter ihren Eigenschaften, der sich nicht in Spalten zerlegen lässt. Bei ihnen ist SQLite in allem schneller. Zeilentypen mit einfachen Eigenschaften (und verschachtelten Objekten daraus) bleiben als Spalten im Speicher, weil deren Indizes Facetten etwa zehnmal schneller beantworten als SQL.

`AllRowTypes` legt jede Kopie in SQLite ab. Der erste Download und das Neuladen sind dann um ein Mehrfaches schneller, die Facetten langsamer. Die Demo macht das für ihre Aufträge:

```csharp title="MyApp.Web.Client/Program.cs"
builder.Services.AddCoworkeeClientEntitiesSqlite(o => o.AllRowTypes = true);
```

### Was du brauchst

- **Den `wasm-tools`-Workload dort, wo der Client gebaut wird** (Entwicklerrechner, CI): `dotnet workload install wasm-tools`, einmal pro Rechner. SQLite ist nativer Code, der Build linkt ihn in `dotnet.native.wasm`. Das Paket schaltet `<WasmBuildNative>true</WasmBuildNative>` im WebAssembly-Projekt selbst ein; ohne den Workload bricht der Build mit `NETSDK1147` ab und nennt den Befehl.
- **Nichts im Browser**: Benutzer bekommen die gelinkte Datei mit den übrigen Dateien der App, auf jedem Rechner.
- Der Preis dafür: Benutzer laden einmalig etwa 1,7 MB mehr herunter (Brotli: EF Core und SQLite 1,4 MB, das größere `dotnet.native.wasm` 0,3 MB), und der Client-Build dauert etwa eine Minute länger.
- Wurde der Client ohne natives SQLite gebaut, schreibt er eine Warnung in die Browser-Konsole und behält seine Kopien wie bisher im Speicher. Das passiert, wenn `WasmBuildNative` auf `false` steht oder wenn eine App die Projekte der Bibliothek statt des Pakets referenziert und es nicht setzt.

Installiere den Workload in der CI vor dem Build:

```yaml
- run: dotnet workload install wasm-tools
```

### Wie die Kopie arbeitet

- **Erster Download als eine Datei**: Statt JSON-Seiten zu laden, ruft der Client `POST /api/v1/client-entities/{set}/snapshot` mit den Spalten seiner Tabelle auf. Der Server liest die Zeilen über denselben OData-Weg wie die Seiten (Berechtigung, Mandant, Soft Delete, `IODataEntityFilter`-Zeilenfilter, versteckte Eigenschaften, Gruppenauswahl), schreibt sie in eine SQLite-Datei und schickt sie gzip-komprimiert. Der Browser speichert und öffnet sie nur. Klappt das nicht (ein älterer Server, eine Eigenschaft, die das Set versteckt, mehr Zeilen als `MaxRows`), lädt der Client wie bisher Seiten.
- **Zwischen Besuchen behalten**: Die Datenbankdatei wird unverändert in IndexedDB gespeichert. Nach einem Neuladen muss sie nur geöffnet werden, ohne Zeilen zu parsen; das dauert etwa eine Sekunde für 23.000 Sendungen.
- **Änderungen**: Die Deltas des Änderungs-Feeds werden in die Datenbank geschrieben (Löschen und Einfügen per Id, in Abschnitten, damit die Seite dazwischen rendern kann). Haben sich mehr als 500 Zeilen auf einmal geändert (mehr als zehn Blöcke zu 50), wird stattdessen ein neuer Snapshot geladen. Für jeden Block muss der Server die sichtbaren Schlüssel des Sets lesen, bei mehr als zehn Blöcken ist deshalb ein Snapshot des ganzen Sets schneller. Die Tabelle sucht in der alten Datei, bis die neue sie ersetzt. Ein Server ohne Snapshots, oder einer, dessen Snapshot fehlschlug, schickt wie bisher die Blöcke.
- **Abfragen**: Filter, Sortierung, Seite und Anzahl sind SQL über EF Core auf indizierten Spalten. Listen-Facetten werden mit einem `GROUP BY` pro Spalte gezählt, egal wie viele Optionen es gibt. Bereichs-Facetten (Datum, Beträge) werden mit einer Abfrage gezählt, die jede Zeile dem Intervall zwischen den Grenzen der Optionen zuordnet (`CASE`). Die Werte eines Filters sind Parameter, ein anderer Suchtext oder eine andere Auswahl nutzt also die Abfragen, die EF Core schon übersetzt hat. Die Facetten einer Kopie werden nach dem Öffnen einmal im Hintergrund gezählt, damit der erste Klick nicht auf das Übersetzen der Abfragen warten muss.
- **Filter, die SQL nicht lesen kann**: Das sind Pfade in ein verschachteltes Objekt (als JSON-Spalte gehalten, z. B. `contains(tolower(Customer/Name),'x')` der Suche einer Tabelle) und Eigenschaften, die der Zeilentyp berechnet. Solche Filter laufen auf den Zeilen im Speicher, nicht auf dem Server: Der Store liest die Zeilen einmal und behält sie, bis sich die Kopie ändert. `tolower`/`toupper` sind `lower()`/`upper()` von SQL, die nur A–Z umwandeln (ein `Ü` in einem Wert passt nicht zu einem getippten `ü`).
- **Was beim Server bleibt**: `$search`, `any`/`all` über Listen und Gruppieren in der Tabelle gehen an den Server. Das gilt auch für Facettenoptionen von Listen; ihre Anzahl kommt vom Server.
- **Ein geänderter Zeilentyp** öffnet eine neue Datenbank: Der Schlüssel der gespeicherten Kopie enthält die Spalten und ihre Formate, eine neue Eigenschaft liest also nie eine alte Datei.

So werden Spalten gespeichert; der Server schreibt den Snapshot in denselben Formaten:

| Typ der Eigenschaft | Spalte |
|---|---|
| Text, `char`, Enums (als Name) | `TEXT` |
| `Guid` | `TEXT`, Großbuchstaben |
| Ganzzahlen, `bool` | `INTEGER` |
| `decimal`, `double`, `float` | `REAL` (`decimal` wird als `double` verglichen) |
| `DateTimeOffset` | `INTEGER`: der UTC-Zeitpunkt in 0,1 ms, dann der Offset, damit Werte mit verschiedenen Offsets nach dem Zeitpunkt sortiert werden |
| `DateTime` | `TEXT` `yyyy-MM-dd HH:mm:ss.FFFFFFF` |
| `DateOnly` | `TEXT` `yyyy-MM-dd` |
| `TimeOnly`, `TimeSpan` | `INTEGER`, ihre Ticks |
| Listen, verschachtelte Objekte, expandierte Navigationen | `TEXT`, JSON |

Eine JSON-Spalte ohne Wert ist `NULL`. Der Snapshot des Servers wählt keine Navigation außerhalb des `Expand` der Kopie, eine Liste wie `List<OrderLineDto> Lines` des Zeilentyps kommt also leer an. Ist die Eigenschaft nicht nullable, bekommst du eine leere Sammlung (`[]`, bei einem Dictionary `{}`). Ist sie nullable (`List<OrderLineDto>? Lines`) oder ein verschachteltes Objekt, bekommst du `null`. Die Kopie antwortet in beiden Fällen lokal.

```csharp
public sealed class OrderRowDto
{
    public Guid Id { get; set; }
    public string Number { get; set; } = "";
    public List<OrderLineDto> Lines { get; set; } = [];   // nicht im Expand: [] in jeder Zeile der Kopie
    public CustomerDto? Customer { get; set; }            // nicht im Expand: null
}
```

Die Tests der Bibliothek (`CopyRoundTripTests`, `ClientEntitySnapshotTests`) schreiben jeden Typ im Browser und als Server-Snapshot, lesen ihn zurück und vergleichen Filter und Sortierungen mit den Zeilen selbst.

### Gemessen

23.177 Sendungen einer externen Datenbank mit Tags (JSON im Speicher), Chromium, lokaler Rechner, SQL Server in Azure:

| | im Speicher | SQLite |
|---|---|---|
| erste Kopie lokal nach dem Öffnen der Seite | 59-80 s | 12-16 s |
| Neuladen, bis die Kopie antwortet | 20-29 s, Seite blockiert | etwa 1 s |
| gefilterte Anzahl / Seite | (Server, 2-7 s) | 6-40 ms |
| Facetten aller Zeilen / gefiltert | (Server, 2-5 s) | 1,3 s / 0,25 s |
| längste Blockade der Seite | 10-29 s | unter 0,7 s |

Die 100.000 Aufträge der Demo, ein Zeilentyp mit einfachen Eigenschaften, mit `AllRowTypes` (Release-Build, Chromium, lokales Postgres):

| | im Speicher | SQLite |
|---|---|---|
| erste Kopie lokal nach dem Öffnen der Seite | 33,7 s | 9,4 s |
| Neuladen, bis die Kopie antwortet | 11,5 s | 4,4 s |
| die Abfrage der Tabelle mit ihren 10 Facettengruppen | 37 ms | etwa 370 ms |

Der Server beantwortete dieselbe Abfrage in 210 ms. Deshalb bleiben solche Zeilentypen ohne `AllRowTypes` im Speicher: Mit SQLite sind sie früher lokal, aber die Spalten im Speicher beantworten Klicks schneller.

## Speicher und Grenzen

- Die Zeilen liegen als Spalten im Speicher und, mit gzip komprimiert, in IndexedDB (`coworkee-client-entities`). Ihr Schlüssel besteht aus der Partition des Servers (Benutzer, Mandant, Gruppenauswahl), dem Set und seinem Expand. Der nächste Besuch fragt nur nach Änderungen (siehe [oben](#zwischen-besuchen-behalten-und-wann-die-kopie-neu-beginnt)). Ändert sich der Zeilentyp, wird die gespeicherte Kopie verworfen.
- Ersetze `IClientEntityStorage`, um die Kopien anderswo abzulegen, oder registriere `NoClientEntityStorage`, um zwischen Besuchen nichts zu behalten. Ein Ersatz sollte auch `DeleteAsync(prefix)` implementieren, das die Runden eines fertigen Downloads und die Kopien alter Gruppenauswahlen entfernt (der Standard entfernt nichts).
- Zeilentypen mit Eigenschaften einfacher Typen (Text, Zahlen, Datumswerte, `Guid`, Enums, jeweils auch nullable) und verschachtelten Objekten aus solchen Eigenschaften werden als Spalten gehalten. Andere Zeilentypen (etwa mit Listen) funktionieren auch, werden aber als JSON abgelegt. Sie werden langsamer wiederhergestellt und Zeile für Zeile gefiltert.
- Die Standard-Kopie ist reines .NET: kein natives SQLite, kein `wasm-tools`-Workload, keine zusätzlichen Dateien. [SQLite im Browser](#sqlite-im-browser-optional) ist die Option für große Kopien und Zeilentypen mit Listen.
- Arbeitsspeicher: 100.000 Aufträge belegen einige zehn MB im Browser-Tab; halte `MaxRows` im Rahmen und expandiere nur, was du anzeigst.
- Der erste Download eines großen Sets dauert (14,5 s für 100.000 Zeilen) und beschäftigt den Browser. Die Tabelle bekommt ihre Antworten solange vom Server, langsamer als sonst. Antwortkomprimierung in der API (oder im BFF) hilft bei langsamen Netzen.
- Änderungen erkennt der Server an `IAuditable` (`CreatedAt`, `ModifiedAt`), Löschungen an `ISoftDelete` (`DeletedAt`). Stimmt die Zeilenzahl nach einem Delta nicht mit der des Servers überein, vergleicht der Client die Ids; so verschwinden auch hart gelöschte Zeilen und solche, die nicht mehr sichtbar sind. Entities ohne `IAuditable` und ohne `ChangedAt` werden bei jeder Aktualisierung neu geladen. Änderungen, die kein Datum zeigt, meldest du mit [`IClientEntityChangeLog`](#anderungen-die-kein-datum-sieht).
- Text wird ohne Groß-/Kleinschreibung nach der Kultur des Browsers sortiert. Der Server sortiert nach der Collation seiner Datenbank, Sonderzeichen können also anders einsortiert sein.
- Clients spiegeln nur die Zeilen, die ein Benutzer sehen darf; eine Kopie enthält also nichts, was eine OData-Abfrage nicht auch liefern würde. Auf dem Gerät ist sie nicht verschlüsselt; Sets mit sensiblen Daten lässt du auf dem Server.

## Endpunkte

| Anfrage | Antwort |
|---|---|
| `GET /api/v1/client-entities` | die Sets, die dieser Benutzer spiegeln darf, mit ihren Einstellungen und `Fields` (was `query_data` vom Set für diesen Benutzer liefert), ein Partitionsschlüssel pro Benutzer, Mandant und Gruppenauswahl und ein Besitzerschlüssel pro Benutzer und Mandant |
| `GET /api/v1/client-entities/{set}/changes?since=…&skip=…` | neue Version, Zahl der sichtbaren Zeilen, geänderte und gelöschte Ids und die Partition des Aufrufers; mit `skip` kommen die geänderten Ids in Seiten von `BatchSize × 10` (`more`), ohne `skip` ergeben mehr Änderungen als das `reset`; auch `reset`, wenn `since` älter als `ChangeLogLifetime` ist |
| `GET /api/v1/client-entities/{set}/ids` | alle sichtbaren Ids, um unbemerkt verschwundene Zeilen zu finden |
| `GET /api/v1/client-entities/admin` | `Settings.Manage`: jedes Set, das gespiegelt werden könnte, mit seinen wirksamen Einstellungen, der Quelle jedes Werts und seiner Überschreibung (die Seite [Lokale Kopien](#zur-laufzeit-andern-die-seite-lokale-kopien)) |
| `POST /api/v1/client-entities/{set}/snapshot` | mit [SQLite im Browser](#sqlite-im-browser-optional): die sichtbaren Zeilen als SQLite-Datei (gzip) mit den Spalten, die der Body angibt, die Version in `X-Coworkee-Version`; 400 für eine versteckte Eigenschaft, 403 ohne Berechtigung, 413 über `MaxRows` |

## Dateien der Demo

| Datei | |
|---|---|
| `MyApp.Sales/Domain/SalesOrder.cs` | Entity mit `[ClientEntity]`, `[Realtime]` und Facetten |
| `MyApp.Sales/SalesModule.cs` | OData-Sets und die Client-Entity-Einstellungen des Dienstes |
| `MyApp.Contracts/Sales/ISalesOrderAppService.cs` | das Schreiben, siehe [Anwendungsdienste](../web/application-services.md) |
| `MyApp.Migrations/DemoSales.cs` | 100.000 Aufträge, von Postgres in einer Anweisung erzeugt |
| `MyApp.Web.Client/Program.cs` | `AddCoworkeeClientEntities()` und `AddCoworkeeClientEntitiesSqlite(o => o.AllRowTypes = true)`: die Aufträge in [SQLite](#sqlite-im-browser-optional) |
| `MyApp.Web.Client/Pages/Sales/SalesOrders.razor(.cs)` | die Tabelle; der Schalter kommt mit ihr |
