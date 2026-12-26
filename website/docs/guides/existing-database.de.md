---
title: "Eine .NET-App auf einer bestehenden Datenbank bauen"
description: "Wie eine Coworkee-App auf einer Datenbank arbeitet, die ihr nicht gehört: externer DbContext, OData-Sets mit Berechtigungen bis auf Felder und Zeilen, Lesen nach Schlüsseln, lokale Kopien im Browser, Realtime-Watches, Alarme und Webhooks auf externen Zeilen und Migrationen nur für die eigene Datenbank der App."
---

# Auf einer bestehenden Datenbank aufbauen

Viele Apps fangen nicht bei null an. Die Daten liegen schon in einer Datenbank, die einem anderen System gehört: einem ERP, einem Lagersystem oder einer Betriebsdatenbank, die seit zwanzig Jahren wächst. Das Schema gehört einem anderen Team, andere Programme schreiben den ganzen Tag hinein, und niemand legt dort deine Tabellen an oder lässt deine Migrationen laufen.

Eine Coworkee-App kann auf einer solchen Datenbank aufsetzen. Für das, was das Framework braucht (Benutzer, Rollen, Gruppen, Einstellungen, Audit, Alarme, Webhooks), hat sie eine kleine eigene Datenbank. Die andere Datenbank liest sie über einen einfachen EF-Core-Context, und wo sie darf, schreibt sie auch hinein. Seiten, OData-Sets, Berechtigungen, lokale Kopien und Live-Aktualisierungen funktionieren mit den externen Zeilen genauso wie mit den eigenen der App.

Diese Seite zeigt Schritt für Schritt, wie das geht, am Beispiel einer Lagerdatenbank. Vorbild ist eine Fracht-App, die auf einer zwanzig Jahre alten Betriebsdatenbank unter SQL Server mit Millionen Sendungen arbeitet. Dort sind auch die Zahlen weiter unten gemessen.

```mermaid
flowchart TB
    B["Browser<br/>lokale Kopien im Speicher oder in SQLite"] -- "OData, Realtime" --> API["API der App<br/>OData-Sets, Zeilenfilter, Watches,<br/>Alarme, Webhooks, Workflows"]
    API -- "Migrationen, lesen, schreiben" --> A[("Datenbank der App<br/>Benutzer, Gruppen, Einstellungen,<br/>Watch-Marken, Alarme, Webhooks")]
    API -- "lesen, schreiben wo erlaubt" --> E[("Externe Datenbank<br/>gehört einem anderen Team")]
    O["Andere Systeme"] -- schreiben --> E
    O -. "Änderungsnachrichten (optional)" .-> API
```

| Liegt in der Datenbank der App | Liegt in der externen Datenbank |
|---|---|
| Benutzer, Rollen, Gruppen mit ihren Codes, Berechtigungen, Einstellungen, Audit, Dateien, Tags, Kommentare | die fachlichen Zeilen (Artikel, Aufträge, Sendungen, Stammdaten) |
| was das Framework über externe Zeilen festhält: Watch-Marken, Alarmregeln und Alarme, Webhook-Endpunkte und Zustellungen, Client-Entity-Touches | nichts vom Framework: keine Tabelle, keine Spalte, keine Migration |

## Schritt 1: Die Datenbank in einem einfachen DbContext abbilden

Bilde die benötigten Tabellen in einem eigenen Context ab, der von `DbContext` erbt, nicht von `CoworkeeDbContext` (der brächte die Tabellen und Konventionen der Bibliothek mit). Die Entities sind einfache Klassen, ohne `AuditedEntity` und `IMultiTenant` und mit den Spaltennamen, die das andere Team gewählt hat.

```csharp title="MyApp.Inventory/Persistence/ErpDbContext.cs"
public sealed class StockItem
{
    public Guid Id { get; set; }
    public required string Sku { get; set; }
    public required string Name { get; set; }
    public required string WarehouseCode { get; set; }
    public decimal Quantity { get; set; }
    public decimal PurchasePrice { get; set; }
    public DateTime? UpdatedUtc { get; set; }
}

public sealed class ErpDbContext(DbContextOptions<ErpDbContext> options) : DbContext(options)
{
    protected override void OnModelCreating(ModelBuilder modelBuilder) =>
        modelBuilder.Entity<StockItem>(item =>
        {
            item.ToTable("STOCK_ITEM", "inv");
            item.Property(i => i.Id).HasColumnName("ITEM_GUID");
            item.Property(i => i.WarehouseCode).HasColumnName("WH_CODE");
            item.Property(i => i.UpdatedUtc).HasColumnName("LAST_CHANGE_UTC");
            item.Property(i => i.PurchasePrice).HasPrecision(18, 4);
        });
}
```

Bilde nur ab, was die App nutzt, denn jede überflüssige Spalte macht das Lesen teurer. Client-Entities, Webhooks und Alarmregeln brauchen einen `Guid`-Schlüssel; eine Tabelle mit einem Code als Schlüssel, etwa Länder, funktioniert trotzdem als OData-Set mit `o => o.Key(c => c.IsoCode)`.

## Schritt 2: Registrieren und nur Lesezugriff geben

Registriere den Context wie üblich und mache ihn Coworkee bekannt:

```csharp title="MyApp.Inventory/InventoryModule.cs"
services.AddDbContextPool<ErpDbContext>(options => options.UseSqlServer(
    configuration.GetConnectionString("Erp"),
    sql => sql.EnableRetryOnFailure()));
services.AddCoworkeeExternalDbContext<ErpDbContext>();
```

Von da an lesen OData-Sets, Zeilenfilter, globale Suche, Export, Berichte, Client-Entities, Alarmregeln und Webhooks jede Entity aus dem Context, der sie abbildet. Die Einzelheiten stehen unter [Persistenz](../fundamentals/persistence.md#externe-datenbanken).

Ob die App nur lesen kann, entscheidet der Datenbank-Login, nicht der Code. Gib der App einen eigenen Login, der nur lesen darf (unter SQL Server die Rolle `db_datareader` oder `SELECT` auf den abgebildeten Schemas). Ein Fehler oder eine präparierte Anfrage kann dann keine Zeile ändern, egal, was der Code tut. Schreibrechte vergibst du nur auf den Tabellen, in die die App wirklich schreibt (siehe [In die externe Datenbank schreiben](#in-die-externe-datenbank-schreiben)).

Der Connection-String ist ein Geheimnis. Im AppHost kommt er aus den User Secrets (`ConnectionStrings:Erp`) und geht nur an die API; Web-App, Auth-Server und Browser sehen ihn nie:

```csharp title="MyApp.AppHost/AppHost.cs"
var api = app.AddApi<Projects.MyApp_Api>();
api.WithReference(builder.AddConnectionString("Erp"));
```

## Schritt 3: OData-Sets mit Berechtigungen bis auf Felder

Jede Tabelle, die die Oberfläche zeigt, wird ein OData-Set hinter einer Berechtigung. Felder, die nur manche Benutzer sehen dürfen, bleiben im Modell, für die anderen aber unerreichbar:

```csharp title="MyApp.Inventory/InventoryModule.cs"
services.AddODataEntity<StockItem>("StockItems", InventoryPermissions.StockItems.View, o => o
    .HideUnless(i => i.PurchasePrice, InventoryPermissions.Prices)
    .SearchFields(i => i.Sku, i => i.Name)
    .MaxFacetRows(20_000));
```

Ein Benutzer ohne `InventoryPermissions.StockItems.View` bekommt `403` für das Set und für jedes `$expand` hinein. Ein Benutzer ohne `InventoryPermissions.Prices` bekommt die Artikel ohne Preis. Listen, Einzelabrufe, `$filter`, `$orderby`, Facetten, Export, Berichte, globale Suche, der Assistent und Webhooks lassen ihn weg oder lehnen ihn ab, auch wenn er über eine Navigation erreicht wird ([Eigenschaften hinter einer Berechtigung](../web/odata.md#eigenschaften-hinter-einer-berechtigung)). Die Berechtigungen definierst du wie alle anderen ([Berechtigungen](../security/permissions.md)).

`MaxFacetRows` sorgt dafür, dass die Facettenzähler auch bei einem Set mit Hunderttausenden Zeilen wenig kosten. Über der Grenze werden nur die ersten Zeilen gezählt, und die Tabelle weist darauf hin.

## Schritt 4: Wer welche Zeilen sieht

Die Zeilen einer externen Datenbank haben keinen Mandanten, der Mandantenfilter des Frameworks grenzt sie also nicht ein. Du brauchst einen Zeilenfilter, der entscheidet, wer was sieht. In den meisten Altdatenbanken hat jede Zeile irgendeinen Code (ein Lager, eine Niederlassung, eine Kundennummer). Gib den Gruppen der App dieselben Codes (jede Gruppe hat einen `Code`) und filtere nach den Codes der Gruppen, in denen der Benutzer arbeitet:

```csharp title="MyApp.Inventory/Scope/StockItemsOfMyWarehouses.cs"
internal sealed class StockItemsOfMyWarehouses(IGroupScope groups, IPermissionChecker permissions) : IODataEntityFilter<StockItem>
{
    public async Task<IQueryable<StockItem>> ApplyAsync(IQueryable<StockItem> query, CancellationToken cancellationToken)
    {
        if (await permissions.IsGrantedAsync(InventoryPermissions.StockItems.ViewAll, cancellationToken))
        {
            return query;
        }

        var nodes = await groups.NodesAsync(await groups.ActiveAsync(cancellationToken), cancellationToken);
        var codes = nodes.Select(g => g.Code).ToList();
        return query.Where(i => EF.Parameter(codes).Contains(i.WarehouseCode));
    }
}

services.AddScoped<IODataEntityFilter<StockItem>, StockItemsOfMyWarehouses>();
```

- Eine Abfrage kann nicht zwei Datenbanken lesen. Deshalb liest der Filter zuerst aus der Datenbank der App, was er braucht, und übergibt es als Liste. `EF.Parameter` schickt diese Liste als einen Parameter (SQL Server lehnt mehr als 2.100 ab).
- Wer in keiner Gruppe ist, hat keine Codes und sieht deshalb keine Zeilen. Im Zweifel zeigt der Filter nichts.
- `ActiveAsync` folgt der Gruppenauswahl in der App-Leiste, Listen zeigen also die gewählten Lager; ein Link auf einen einzelnen Artikel öffnet trotzdem über jede Gruppe des Benutzers ([welche Gruppen ein Benutzer sieht](../features/identity.md#welche-gruppen-ein-benutzer-sieht)).
- Der Filter gilt überall, wo das Framework das Set liest. Das sind Listen, `$count`, `$expand`-Ziele, Facetten, globale Suche, Export, Berichte, die lokalen Kopien im Browser, `query_data` im Assistenten und über MCP sowie Alarmregeln und Webhook-Endpunkte, die mit den Berechtigungen ihres Besitzers lesen.

Administratoren können Sets auch ganz ohne Code weiter eingrenzen, mit [gestaffelten Datenfiltern](../features/data-filters.md): System-, Mandanten-, Gruppen- und Rollenfilter, gespeichert als Regeln des Query-Builders und als `$filter` angewendet. Sie gelten für externe Sets genauso wie für die eigenen der App. Für die Gruppenebene muss das Framework wissen, welche Zeilen zu einer Gruppe gehören; auch das ergibt sich aus den Codes:

```csharp
internal sealed class StockItemRowsOfGroups(IGroupScope groups, IPermissionChecker permissions) : IGroupRowSource<StockItem>
{
    public async Task<Expression<Func<StockItem, bool>>> RowsOfAsync(IReadOnlyCollection<Guid> groupIds, CancellationToken ct)
    {
        var codes = (await groups.NodesAsync(groupIds, ct)).Select(g => g.Code).ToList();
        return i => codes.Contains(i.WarehouseCode);
    }

    public Task<bool> SeesAllAsync(CancellationToken ct) => permissions.IsGrantedAsync(InventoryPermissions.StockItems.ViewAll, ct);
}

services.AddScoped<IGroupRowSource<StockItem>, StockItemRowsOfGroups>();
```

Lässt sich ein gespeicherter Filter nicht mehr übersetzen (etwa weil das andere Team eine Spalte umbenannt hat), liefert seine Ebene keine Zeilen, nie alle. Verknüpfte Sets und Kind-Filter (`AddODataChildFilter`) brauchen beide Sets im selben Context. Das ist der Fall, wenn beide Tabellen in der externen Datenbank liegen.

## Schritt 5: Schnelle Listen durch Lesen nach Schlüsseln und lokale Kopien

Zeilenfilter auf einem gewachsenen Schema können teuer sein, etwa ein `EXISTS` über eine Verknüpfungstabelle mit Millionen Zeilen oder Bedingungen auf Spalten ohne Index. Zwei Dinge halten Listen trotzdem schnell.

**Lesen nach Schlüsseln** ist standardmäßig an. Sieht ein Benutzer höchstens `Coworkee:OData:KeyedRowLimit` Zeilen eines Sets (50.000), liest die Liste zuerst die Schlüssel der Zeilen, die er sehen darf. Seite, Anzahl und Facetten liest sie dann nur noch unter diesen Schlüsseln, weiterhin mit allen Filtern. So läuft der teure Filter nur einmal, für die Schlüssel. Auf der Fracht-Datenbank brauchte eine gefilterte Anzahl 39 s und eine Seite mit 25 Zeilen 66 s; seit die Schlüssel zuerst gelesen werden, dauert die ganze Anfrage etwa 2,5 s ([Listen nach Schlüssel](../web/odata.md#listen-nach-schlussel)). Einstellen musst du dafür nichts.

**Lokale Kopien** gehen einen Schritt weiter: Der Browser hält eine Kopie der Zeilen, die ein Benutzer sehen darf, und beantwortet Filter, Sortierung, Paging und Facetten selbst. Externe Tabellen haben kein `IAuditable`. Gib deshalb die Datumsspalte an, die das andere System beim Ändern einer Zeile setzt:

```csharp title="MyApp.Inventory/InventoryModule.cs"
services.AddCoworkeeClientEntities(o => o.For<StockItem>(s =>
{
    s.ChangedAt = [nameof(StockItem.UpdatedUtc)];
    s.Overlap = TimeSpan.FromMinutes(5);   // Zeilen, die später als ihr Datum ankommen (ein Job, der sie alle paar Minuten kopiert)
    s.MaxRows = 200_000;                   // größere sichtbare Mengen bleiben auf dem Server
}));
```

```csharp title="MyApp.Web.Client/Program.cs"
builder.Services.AddCoworkeeClientEntities();
builder.Services.AddCoworkeeClientEntitiesSqlite();   // optional: jede Kopie in SQLite im Browser
```

Mit SQLite im Browser schickt der Server die erste Kopie als eine SQLite-Datei. Bei jedem weiteren Besuch öffnet der Browser einfach diese Datei, statt Zeilen zu parsen. Gemessen auf der Fracht-Datenbank (23.000 sichtbare Sendungen mit Tags):

| | nur Server / Kopie im Speicher | Kopie in SQLite |
|---|---|---|
| erste Kopie lokal nach dem Öffnen der Seite | 59–80 s (Speicher) | 12–16 s |
| Neuladen, bis die Kopie antwortet | 20–29 s, Seite blockiert (Speicher) | etwa 1 s |
| gefilterte Anzahl und Seite | 2–7 s (Server) | 6–40 ms |

Die Kopie wird wie jede Liste über OData geladen, deshalb gelten Berechtigung, Zeilenfilter, Datenfilter und versteckte Felder auch für sie. Sie gilt für einen Benutzer, einen Mandanten, eine Gruppenauswahl und einen Filterstand. Sie wird verworfen, wenn sich auf dem Gerät ein anderer Benutzer anmeldet, ein Filter sich ändert oder eine Berechtigung entzogen wird. Beim Abmelden wird sie gelöscht. Auf dem Gerät ist sie nicht verschlüsselt, lass Sets mit sensiblen Daten also auf dem Server (`s.Enabled = false` oder gar kein `For<T>()`). Einzelheiten unter [Client-Entities](../ui/client-entities.md#sqlite-im-browser-optional).

Indizes sind Sache des anderen Teams, aber bitte darum: Das Datum in `ChangedAt` und die Codes, die dein Zeilenfilter vergleicht, brauchen je einen. Das Framework kann sie nicht anlegen, denn du hast dort keine Migrationen.

## Schritt 6: Live-Aktualisierung für Änderungen anderer Systeme

Zeilen, die das andere System schreibt, gehen nie durch das `SaveChanges` der App, `[Realtime]` bemerkt sie also nicht. Ein Realtime-Watch schaut stattdessen auf ihre Datumsspalten, solange jemand das Set beobachtet:

```csharp title="MyApp.Inventory/InventoryModule.cs"
services.AddRealtimeWatch<StockItem>(InventoryPermissions.StockItems.View, watch => watch
    .ChangedAt(i => i.UpdatedUtc)          // eine indizierte Spalte, auch beim Einfügen gesetzt
    .Every(TimeSpan.FromSeconds(30))      // der Standard
    .LookBack(TimeSpan.FromMinutes(5)));  // Zeilen, die später als ihr Datum ankommen
```

In jedem Intervall liest eine einzige Abfrage für alle Beobachter die Zeilen, die seit dem letzten Durchgang dazugekommen oder geändert worden sind, und schickt jede als `EntityChanged`. Offene Tabellen, Detailseiten und lokale Kopien aktualisieren sich dann selbst. Beobachtet niemand das Set, wird nichts gelesen.

Nenne nur indizierte Spalten. Schon eine Spalte ohne Index führt dazu, dass jeder Durchgang die ganze Tabelle durchsucht (auf der Fracht-Datenbank dauerte das eine Minute statt Millisekunden). Mit `.Read((rows, services) => ...)` änderst du, was der Watch liest. Das brauchst du zum Beispiel, wenn die eigenen Query-Filter des Contexts einen angemeldeten Benutzer erwarten, denn der Watch liest als System: `rows.IgnoreQueryFilters([...])`.

`AddRealtimeWatch` fügt der Datenbank der App die Tabelle `cw.RealtimeWatchMarks` hinzu (leg eine Migration an). Solange Webhooks oder Workflows das Set nutzen, merkt sich der Watch dort seine Position und macht nach einem Neustart an dieser Stelle weiter. Benutzer mit `Realtime.Watches.Manage` können einen Watch mit `<RealtimeWatchSwitch EntityType="StockItem" />` zur Laufzeit aus- und einschalten, etwa um zu sehen, was Live-Aktualisierungen kosten. Mehr unter [Realtime](../modules/realtime.md#anderungen-an-entities).

Gelöschte Zeilen bemerkt ein Watch nicht. Lokale Kopien bemerken sie trotzdem (sie vergleichen ihre Zeilenzahl mit der des Servers und verwerfen, was fehlt). Meldet das andere System Löschungen, veröffentliche sie selbst mit `IRealtimePublisher` und `EntityChangedPayload.Deleted`.

## Schritt 7: Alarme, Webhooks und Workflows für externe Zeilen

Sobald ein Set überwacht wird, behandeln die Automatisierungsmodule seine Zeilen wie die eigenen der App:

```csharp title="MyApp.Infrastructure/MyAppDatabaseModule.cs"
services.AddCoworkeeWebhooks(webhooks => webhooks.AddAllEntities());   // auch jedes mit AddRealtimeWatch überwachte Set
services.AddCoworkeeAlerts(alerts => alerts.AddAllEntities());         // auch die Sets externer DbContexts
services.AddCoworkeeElsa(elsa => elsa.Watch<StockItem>("StockItems"));
```

- [Webhooks](../modules/webhooks.md#alle-entitaten-und-uberwachte-sets) senden `stock_items.created` und `stock_items.updated` aus dem, was der Watch ohnehin liest, ohne ein zweites Mal abzufragen. Ein `deleted` gibt es bei überwachten Sets nicht. Finden mehrere Instanzen dieselbe Änderung, wird sie trotzdem nur einmal zugestellt. Jeder Endpunkt bekommt nur Zeilen und Felder, die sein Besitzer lesen darf.
- [Regelalarme](../modules/alerts.md) prüfen Regeln vom Typ *Überfällig*, *Keine Aktualisierung* und *Jede passende Zeile* nach Zeitplan und lesen das externe Set als Besitzer der Regel, zum Beispiel *Artikel, deren `UpdatedUtc` älter als 7 Tage ist*, *Aufträge, einen Tag überfällig, solange kein Lieferdatum gesetzt ist*. Regeln vom Typ *Geändert* müssen von Änderungen erfahren; bei Zeilen, die die App nicht selbst speichert, meldest du sie mit `IAlertSignals` (siehe unten).
- [Elsa-Workflows](../modules/workflows-elsa.md#aktivitaten-und-trigger) starten mit *Entity changed* für jede Zeile, bei der der Watch eine Änderung findet.

Meldet das andere System seine Änderungen selbst (über einen Message Broker, eine Änderungstabelle oder eine Queue), schreibst du einen Consumer, der diese Nachrichten in einem eigenen DI-Scope an die App weitergibt:

```csharp
// der Consumer der Änderungsnachrichten des anderen Systems
await alerts.ChangedAsync("StockItems", message.ItemId, nameof(StockItem.Quantity), message.OldQuantity, message.NewQuantity, cancellationToken);
```

`IAlertSignals` prüft die Regeln vom Typ *Geändert* für das Set (in allen aktiven Mandanten, da die Nachricht keinen hat), `INotifier` benachrichtigt Benutzer, und `IRealtimePublisher` aktualisiert Seiten sofort statt erst beim nächsten Durchgang des Watches. Der Event-Bus von Coworkee nutzt RabbitMQ; für einen anderen Broker schreibst du den Consumer als Hosted Service mit dem Client dieses Brokers. Mach ihn idempotent (merke dir die verarbeiteten Nachrichten-IDs in der Datenbank der App) und gib fehlgeschlagene Nachrichten für einen weiteren Versuch zurück oder leite sie in eine Dead-Letter-Queue.

## In die externe Datenbank schreiben

Manche Apps lesen nur, andere schreiben ein paar Dinge zurück (einen Status, eine Notiz, eine Buchung). Dein Handler bekommt den externen Context injiziert und ändert ihn wie jeden anderen. Die Unit of Work speichert zuerst die externen Contexts und danach den der App:

```csharp
[RequiresPermission(InventoryPermissions.StockItems.Adjust)]
public sealed record AdjustStock(Guid ItemId, decimal Quantity) : ICommand<Result>;

internal sealed class AdjustStockHandler(ErpDbContext erp) : IHandler<AdjustStock, Result>
{
    public async Task<Result> HandleAsync(AdjustStock command, CancellationToken cancellationToken)
    {
        if (await erp.Set<StockItem>().FindAsync([command.ItemId], cancellationToken) is not { } item)
        {
            return Error.NotFound("stock_items.not_found", "There is no such item.");
        }

        item.Quantity = command.Quantity;
        item.UpdatedUtc = DateTime.UtcNow;   // damit Watches, lokale Kopien und Webhooks die Änderung sehen
        return Result.Success();             // kein SaveChangesAsync: die Pipeline speichert
    }
}
```

- Eine Transaktion über beide Datenbanken gibt es nicht: Scheitert das Speichern der App nach dem externen, bleibt die externe Änderung bestehen. Halte Schreibvorgänge über beide Seiten idempotent oder schreibe nur auf eine Seite.
- Audit, Entity-Verlauf, Soft Delete, `[Realtime]` und die Outbox gehören zum Context der App, für externe Zeilen gibt es das alles nicht. Wenn du das Änderungsdatum wie oben setzt, gibt der Watch die Änderung an Seiten, Kopien, Webhooks und Workflows weiter.
- Prüfe den Zeilenzugriff auch im Handler (`FindAsync` wendet den OData-Zeilenfilter nicht an) oder lies über die sichtbaren Zeilen: `ODataEntityAccess.VisibleAsync<StockItem>` liefert sie.
- Gib dem Login Schreibrechte auf genau diese Tabellen.

## Migrationen: nur für die Datenbank der App

- Mit dem Infrastrukturprojekt der App arbeiten `coworkee migrations add` und `dotnet ef migrations add` nur auf dem Context der App. Lass den externen Context wie oben in seinem Modul, nicht im Infrastrukturprojekt. Der Migrationsdienst migriert nur den Context aus `AddCoworkeeMigrations<T>`. Rufe nie `EnsureCreated` oder `Migrate` auf dem externen Context auf und lege für ihn keine Migrationen an.
- Was das Framework über externe Zeilen festhält, liegt in der Datenbank der App und kommt mit den üblichen Migrationen: `cw.RealtimeWatchMarks` (Watches), `cw.ClientEntityTouches` (lokale Kopien), die Tabellen der Alarme und Webhooks, Tags und Kommentare an externen Datensätzen.
- Ändert das andere Team sein Schema, musst du die Abbildung anpassen. Ein Test, der aus einer Entwicklungskopie der externen Datenbank je eine Zeile jedes abgebildeten Sets liest, bemerkt eine umbenannte Spalte früher als die Benutzer.

## Das Sicherheitsmodell im Überblick

| Ebene | Was sie schützt |
|---|---|
| Verbindung | ein eigener Login der App, nur lesend, wo sie nicht schreibt; der Connection-String als Geheimnis, nur an die API übergeben |
| Set | die Berechtigung des OData-Sets (`403`), auch bei einem `$expand` in das Set |
| Feld | `HideUnless`: beim Lesen weggelassen, in Filtern, Sortierung, Facetten, Export, Berichten, Suche, Assistent und Webhooks abgelehnt |
| Zeile | dein `IODataEntityFilter<T>` (Code), gestaffelte Datenfilter (Administratoren), die Gruppenauswahl für Listen; bei einem ungültigen Filter oder fehlendem Geltungsbereich werden keine Zeilen gezeigt |
| Überall | Listen, Einzelabrufe, `$expand`, Facetten, Suche, Export, Berichte, lokale Kopien, `query_data` von Assistent und MCP, Alarmregeln und Webhook-Endpunkte (als ihr Besitzer) lesen über dieselben Filter |
| Live-Aktualisierung | wer ein Set beobachtet, braucht dessen Berechtigung; ein Watch teilt den Beobachtern Typ und ID einer geänderten Zeile mit (keine Werte), und jede Seite lädt über ihre eigene gefilterte Abfrage neu. Sind schon die IDs der Zeilen vertraulich, überwache das Set nicht |
| Gerät | lokale Kopien enthalten nur, was der Benutzer lesen darf, werden pro Benutzer und Auswahl gehalten und beim Abmelden gelöscht, sind aber nicht verschlüsselt: sensible Sets bleiben auf dem Server |

## Checkliste

- [ ] Einfacher `DbContext` für die externe Datenbank, `AddCoworkeeExternalDbContext<T>()`, ein eigener Login (wo möglich nur lesend), der Connection-String als Geheimnis für die API.
- [ ] Ein OData-Set pro Tabelle, die die Oberfläche zeigt, jedes hinter einer Berechtigung; `HideUnless` für Felder, die manche Benutzer nicht sehen dürfen.
- [ ] Ein Zeilenfilter pro Set (`IODataEntityFilter<T>`) und eine `IGroupRowSource<T>`, wo Administratoren nach Gruppe filtern sollen.
- [ ] `ChangedAt` und `Overlap` für lokale Kopien externer Sets, SQLite im Browser für große; Indizes auf diesen Datumsspalten.
- [ ] `AddRealtimeWatch<T>` für Sets, die andere Systeme schreiben, dann Webhooks, Alarme und Workflows mit `AddAllEntities()` und `Watch<T>`.
- [ ] Migrationen nur für die Datenbank der App (Watch-Marken, Alarme, Webhooks), keine für die externe.
