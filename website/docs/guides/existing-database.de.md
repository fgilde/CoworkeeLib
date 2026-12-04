---
title: "Eine .NET-App auf einer bestehenden Datenbank bauen"
description: "Wie eine Coworkee-App auf einer Datenbank arbeitet, die ihr nicht gehört: externer DbContext, OData-Sets mit Berechtigungen bis auf Felder und Zeilen, Lesen nach Schlüsseln, lokale Kopien im Browser, Realtime-Watches, Alarme und Webhooks auf externen Zeilen und Migrationen nur für die eigene Datenbank der App."
---

# Auf einer bestehenden Datenbank aufbauen

Viele Apps beginnen nicht auf der grünen Wiese. Die Daten liegen schon in einer Datenbank, die einem anderen System gehört: ein ERP, ein Lagersystem, eine Betriebsdatenbank, die seit zwanzig Jahren wächst. Das Schema gehört einem anderen Team, andere Programme schreiben den ganzen Tag hinein, und niemand legt dort deine Tabellen an oder lässt deine Migrationen laufen.

Eine Coworkee-App kann auf einer solchen Datenbank aufsetzen. Sie hält eine kleine eigene Datenbank für das, was das Framework braucht (Benutzer, Rollen, Gruppen, Einstellungen, Audit, Alarme, Webhooks), und liest die andere Datenbank, und schreibt hinein, wo sie darf, über einen einfachen EF-Core-Context. Seiten, OData-Sets, Berechtigungen, lokale Kopien und Live-Aktualisierungen arbeiten auf den externen Zeilen wie auf den eigenen der App.

Diese Seite geht das Muster Schritt für Schritt durch, am Beispiel einer Lagerdatenbank. Vorbild ist eine Fracht-App auf einer zwanzig Jahre alten Betriebsdatenbank unter SQL Server mit Millionen Sendungen; die Zahlen weiter unten sind dort gemessen.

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
| Benutzer, Rollen, Gruppen und ihre Codes, Berechtigungen, Einstellungen, Audit, Dateien, Tags, Kommentare | die fachlichen Zeilen (Artikel, Aufträge, Sendungen, Stammdaten) |
| was das Framework über externe Zeilen festhält: Watch-Marken, Alarmregeln und Alarme, Webhook-Endpunkte und Zustellungen, Client-Entity-Touches | nichts vom Framework: keine Tabelle, keine Spalte, keine Migration |

## Schritt 1: die Datenbank in einem einfachen DbContext abbilden

Bilde die benötigten Tabellen in einem eigenen Context ab, der von `DbContext` erbt, nicht von `CoworkeeDbContext` (der brächte die Tabellen und Konventionen der Bibliothek mit). Die Entities sind einfache Klassen: kein `AuditedEntity`, kein `IMultiTenant`, die Spaltennamen, die das andere Team gewählt hat.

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

Bilde nur ab, was die App nutzt; eine breite Altzeile kostet bei jedem Lesen. Ein `Guid`-Schlüssel lässt das Set an allem Folgenden teilnehmen (Client-Entities, Webhooks und Alarmregeln brauchen einen); eine Tabelle mit einem Code als Schlüssel, etwa Länder, funktioniert trotzdem als OData-Set mit `o => o.Key(c => c.IsoCode)`.

## Schritt 2: registrieren und nur lesend halten

Registriere den Context wie üblich und mache ihn Coworkee bekannt:

```csharp title="MyApp.Inventory/InventoryModule.cs"
services.AddDbContextPool<ErpDbContext>(options => options.UseSqlServer(
    configuration.GetConnectionString("Erp"),
    sql => sql.EnableRetryOnFailure()));
services.AddCoworkeeExternalDbContext<ErpDbContext>();
```

Von da an lesen OData-Sets, Zeilenfilter, globale Suche, Export, Berichte, Client-Entities, Alarmregeln und Webhooks jede Entity aus dem Context, der sie abbildet. Die Einzelheiten stehen unter [Persistenz](../fundamentals/persistence.md#externe-datenbanken).

Nur lesend ist eine Frage des Datenbank-Logins, nicht des Codes: Gib der App einen eigenen Login, der nur lesen darf (unter SQL Server die Rolle `db_datareader` oder `SELECT` auf den abgebildeten Schemas). Ein Fehler oder eine präparierte Anfrage kann dann keine Zeile ändern, egal, was der Code tut. Schreibrechte gibt es nur auf den Tabellen, die die App wirklich schreibt (siehe [Schreiben](#schreiben-wo-die-app-darf)).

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

Ein Benutzer ohne `InventoryPermissions.StockItems.View` bekommt `403` für das Set und für jedes `$expand` hinein. Ein Benutzer ohne `InventoryPermissions.Prices` bekommt die Artikel ohne Preis: Listen, Einzelabrufe, `$filter`, `$orderby`, Facetten, Export, Berichte, globale Suche, der Assistent und Webhooks lassen ihn weg oder lehnen ihn ab, auch über Navigationen ([Eigenschaften hinter einer Berechtigung](../web/odata.md#eigenschaften-hinter-einer-berechtigung)). Die Berechtigungen definierst du wie alle anderen ([Berechtigungen](../security/permissions.md)).

`MaxFacetRows` hält die Facettenzähler bezahlbar auf einem Set, das Hunderttausende Zeilen erreichen kann: Über der Grenze werden sie auf den ersten Zeilen gezählt, und die Tabelle sagt das.

## Schritt 4: Wer welche Zeilen sieht

Die Zeilen einer externen Datenbank haben keinen Mandanten, der Mandantenfilter des Frameworks grenzt sie also nicht ein. Ein Zeilenfilter entscheidet, wer was sieht. Die meisten Altdatenbanken tragen pro Zeile einen Code (ein Lager, eine Niederlassung, eine Kundennummer); gib den Gruppen der App dieselben Codes (jede Gruppe hat einen `Code`) und filtere nach den Codes der Gruppen, in denen der Benutzer arbeitet:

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

- Eine Abfrage kann nicht zwei Datenbanken lesen: Der Filter liest zuerst, was er aus der App braucht, und übergibt es als Liste. `EF.Parameter` schickt diese Liste als einen Parameter (SQL Server lehnt mehr als 2.100 ab).
- Keine Gruppen heißt keine Codes heißt keine Zeilen: Der Filter schlägt geschlossen fehl.
- `ActiveAsync` folgt der Gruppenauswahl in der App-Leiste, Listen zeigen also die gewählten Lager; ein Link auf einen einzelnen Artikel öffnet trotzdem über jede Gruppe des Benutzers ([welche Gruppen ein Benutzer sieht](../features/identity.md#welche-gruppen-ein-benutzer-sieht)).
- Der Filter gilt überall, wo das Framework das Set liest: Listen, `$count`, `$expand`-Ziele, Facetten, globale Suche, Export, Berichte, die lokalen Kopien im Browser, `query_data` des Assistenten und von MCP sowie Alarmregeln und Webhook-Endpunkte, die als ihr Besitzer lesen.

Zusätzlich zum Code grenzen Administratoren Sets ohne Code mit [gestaffelten Datenfiltern](../features/data-filters.md) ein: System-, Mandanten-, Gruppen- und Rollenfilter, gespeichert als Regeln des Query-Builders und als `$filter` angewendet. Sie wirken auf externen Sets wie auf den eigenen der App. Für die Gruppenebene muss das Framework wissen, welche Zeilen über eine Gruppe kommen; dieselben Codes beantworten das:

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

Ein gespeicherter Filter, der sich nicht mehr übersetzen lässt (das andere Team hat eine Spalte umbenannt), wird für seine Ebene zu „keine Zeilen“, nie zu „alle Zeilen“. Verknüpfte Sets und Kind-Filter (`AddODataChildFilter`) brauchen beide Sets im selben Context, was zutrifft, wenn beide Tabellen in der externen Datenbank liegen.

## Schritt 5: schnelle Listen: Lesen nach Schlüsseln und lokale Kopien

Zeilenfilter auf einem gewachsenen Schema können teuer sein: ein `EXISTS` über eine Verknüpfungstabelle mit Millionen Zeilen, Bedingungen auf Spalten ohne Index. Zwei Dinge halten Listen schnell.

**Lesen nach Schlüsseln** ist von Haus aus an. Sieht ein Benutzer höchstens `Coworkee:OData:KeyedRowLimit` Zeilen eines Sets (50.000), liest die Liste zuerst die Schlüssel seiner sichtbaren Zeilen und dann Seite, Zähler und Facetten unter diesen Schlüsseln, mit allen Filtern. Der teure Filter läuft einmal, für die Schlüssel. Auf der Vorbild-Datenbank brauchte ein gefilterter Zähler 39 s und eine Seite mit 25 Zeilen 66 s; mit den Schlüsseln zuerst dauert die ganze Anfrage etwa 2,5 s ([Listen nach Schlüssel](../web/odata.md#listen-nach-schlussel)). Nichts einzustellen.

**Lokale Kopien** gehen den nächsten Schritt: Der Browser hält eine Kopie der Zeilen, die ein Benutzer sehen darf, und beantwortet Filter, Sortierung, Paging und Facetten selbst. Externe Tabellen haben kein `IAuditable`, also nenne das Datum, das das andere System beim Ändern einer Zeile setzt:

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

Mit SQLite im Browser schickt der Server die erste Kopie als eine SQLite-Datei, und der Browser öffnet sie bei jedem weiteren Besuch, statt Zeilen zu parsen. Auf der Vorbild-Datenbank (23.000 sichtbare Sendungen mit Tags):

| | nur Server / Kopie im Speicher | Kopie in SQLite |
|---|---|---|
| erste Kopie lokal nach dem Öffnen der Seite | 59–80 s (Speicher) | 12–16 s |
| Neuladen, bis die Kopie antwortet | 20–29 s, Seite blockiert (Speicher) | etwa 1 s |
| gefilterter Zähler und Seite | 2–7 s (Server) | 6–40 ms |

Die Kopie kommt über dasselbe OData-Lesen wie jede Liste, also gelten Berechtigung, Zeilenfilter, Datenfilter und versteckte Felder für sie. Sie wird pro Benutzer, Mandant, Gruppenauswahl und Filterstand gehalten; ein anderer Benutzer auf demselben Gerät, ein geänderter Filter oder eine entzogene Berechtigung verwirft sie. Abmelden löscht sie. Verschlüsselt ist sie auf dem Gerät nicht: Sets mit sensiblen Daten bleiben auf dem Server (`s.Enabled = false` oder gar kein `For<T>()`). Einzelheiten unter [Client-Entities](../ui/client-entities.md#sqlite-im-browser-optional).

Indizes sind Sache des anderen Teams, aber frag danach: Das Datum in `ChangedAt` und die Codes, die dein Zeilenfilter vergleicht, brauchen je einen. Das Framework kann sie nicht anlegen, du hast dort keine Migration.

## Schritt 6: Live-Aktualisierung für Änderungen anderer Systeme

Zeilen, die das andere System schreibt, laufen nie durch das `SaveChanges` der App, `[Realtime]` sieht sie also nicht. Ein Realtime-Watch liest stattdessen ihre Datumsspalten, solange jemand das Set verfolgt:

```csharp title="MyApp.Inventory/InventoryModule.cs"
services.AddRealtimeWatch<StockItem>(InventoryPermissions.StockItems.View, watch => watch
    .ChangedAt(i => i.UpdatedUtc)          // eine indizierte Spalte, auch beim Einfügen gesetzt
    .Every(TimeSpan.FromSeconds(30))      // der Standard
    .LookBack(TimeSpan.FromMinutes(5)));  // Zeilen, die später als ihr Datum ankommen
```

In jedem Intervall liest eine Abfrage für alle Verfolger die Zeilen, die neuer sind als der letzte Blick, und schickt jede als `EntityChanged`; offene Tabellen, Detailseiten und lokale Kopien ziehen nach. Verfolgt niemand das Set, wird nichts gelesen. Nenne nur indizierte Spalten: Eine Spalte ohne Index lässt jeden Blick die Tabelle durchsuchen (auf der Vorbild-Datenbank eine Minute statt Millisekunden). `.Read((rows, services) => ...)` grenzt ein, was der Watch liest, etwa `rows.IgnoreQueryFilters([...])`, wenn die eigenen Query-Filter des Contexts einen angemeldeten Benutzer brauchen, denn der Watch liest als das System.

`AddRealtimeWatch` bringt die Tabelle `cw.RealtimeWatchMarks` in die Datenbank der App (Migration anlegen): Solange Webhooks oder Workflows das Set wollen, hält der Watch dort seine Stelle und macht nach einem Neustart dort weiter. Benutzer mit `Realtime.Watches.Manage` schalten einen Watch zur Laufzeit mit `<RealtimeWatchSwitch EntityType="StockItem" />` aus und an, etwa um zu sehen, was Live-Aktualisierung kostet. Mehr unter [Realtime](../modules/realtime.md#anderungen-an-entities).

Eine gelöschte Zeile sieht ein Watch nicht. Lokale Kopien bemerken sie trotzdem (sie vergleichen die Zeilenzahl mit der des Servers und verwerfen, was fehlt); meldet das andere System Löschungen, veröffentliche sie selbst mit `IRealtimePublisher` und `EntityChangedPayload.Deleted`.

## Schritt 7: Alarme, Webhooks und Workflows auf externen Zeilen

Sobald ein Set überwacht wird, behandeln die Automatisierungsmodule seine Zeilen wie die eigenen der App:

```csharp title="MyApp.Infrastructure/MyAppDatabaseModule.cs"
services.AddCoworkeeWebhooks(webhooks => webhooks.AddAllEntities());   // auch jedes mit AddRealtimeWatch überwachte Set
services.AddCoworkeeAlerts(alerts => alerts.AddAllEntities());         // auch die Sets externer DbContexts
services.AddCoworkeeElsa(elsa => elsa.Watch<StockItem>("StockItems"));
```

- [Webhooks](../modules/webhooks.md#alle-entitaten-und-uberwachte-sets) senden `stock_items.created` und `stock_items.updated` aus dem, was der Watch ohnehin liest, ohne zweites Abfragen; ein überwachtes Set bietet kein `deleted`. Finden mehrere Instanzen dieselbe Änderung, wird sie einmal zugestellt. Jeder Endpunkt bekommt nur Zeilen und Felder, die sein Besitzer lesen darf.
- [Regelalarme](../modules/alerts.md) prüfen Regeln *Überfällig*, *Keine Aktualisierung* und *Jede passende Zeile* nach Zeitplan und lesen das externe Set als Besitzer der Regel: *Artikel, deren `UpdatedUtc` älter als 7 Tage ist*, *Aufträge, einen Tag überfällig, solange kein Lieferdatum gesetzt ist*. Regeln *Geändert* müssen von Änderungen erfahren; für Zeilen, die die App nicht speichert, meldest du sie mit `IAlertSignals` (unten).
- [Elsa-Workflows](../modules/workflows-elsa.md#aktivitaten-und-trigger) starten *Entity changed* für jede Zeile, die der Watch geändert findet.

Kündigt das andere System seine Änderungen an (ein Message Broker, eine Änderungstabelle, eine Queue), macht ein eigener Consumer aus seinen Nachrichten, was die App braucht, in einem eigenen DI-Scope:

```csharp
// der Consumer der Änderungsnachrichten des anderen Systems
await alerts.ChangedAsync("StockItems", message.ItemId, nameof(StockItem.Quantity), message.OldQuantity, message.NewQuantity, cancellationToken);
```

`IAlertSignals` prüft die Regeln *Geändert* des Sets (aller aktiven Mandanten, da die Nachricht keinen hat), `INotifier` benachrichtigt Benutzer, `IRealtimePublisher` aktualisiert Seiten sofort statt beim nächsten Blick des Watches. Der Event-Bus von Coworkee spricht RabbitMQ; für einen anderen Broker ist der Consumer ein Hosted Service mit dem Client dieses Brokers. Mach ihn idempotent (merke dir die verarbeiteten Nachrichten-IDs in der Datenbank der App) und lass fehlgeschlagene Nachrichten für einen weiteren Versuch zurück oder in eine Dead-Letter-Queue gehen.

## Schreiben, wo die App darf

Manche Apps lesen nur; andere schreiben ein paar Dinge zurück (einen Status, eine Notiz, eine Buchung). Handler lassen sich den externen Context geben und ändern ihn wie jeden anderen; die Unit of Work speichert zuerst die externen Contexts, dann den der App:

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
- Audit, Entity-Verlauf, Soft Delete, `[Realtime]` und die Outbox gehören zum Context der App; externe Zeilen bekommen nichts davon. Das geänderte Datum wie oben zu setzen lässt den Watch die Änderung zu Seiten, Kopien, Webhooks und Workflows tragen.
- Prüfe den Zeilenzugriff auch im Handler (`FindAsync` wendet den OData-Zeilenfilter nicht an) oder lies über die sichtbaren Zeilen: `ODataEntityAccess.VisibleAsync<StockItem>` liefert sie.
- Gib dem Login Schreibrechte auf genau diese Tabellen.

## Migrationen: nur für die Datenbank der App

- `coworkee migrations add` und `dotnet ef migrations add` mit dem Infrastrukturprojekt der App zielen nur auf den Context der App (lass den externen Context in seinem Modul, wie oben, nicht im Infrastrukturprojekt), und der Migrationsdienst migriert nur den Context aus `AddCoworkeeMigrations<T>`. Rufe nie `EnsureCreated` oder `Migrate` auf dem externen Context auf und lege für ihn keine Migrationen an.
- Was das Framework über externe Zeilen festhält, liegt in der Datenbank der App und kommt mit den üblichen Migrationen: `cw.RealtimeWatchMarks` (Watches), `cw.ClientEntityTouches` (lokale Kopien), die Tabellen der Alarme und Webhooks, Tags und Kommentare an externen Datensätzen.
- Ändert das andere Team sein Schema, ändert sich die Abbildung mit. Ein Test, der gegen eine Entwicklungskopie der externen Datenbank je eine Zeile jedes abgebildeten Sets liest, findet eine umbenannte Spalte vor den Benutzern.

## Das Sicherheitsmodell in Kürze

| Ebene | Was sie schützt |
|---|---|
| Verbindung | ein eigener Login der App, nur lesend, wo sie nicht schreibt; der Connection-String als Geheimnis, nur an die API übergeben |
| Set | die Berechtigung des OData-Sets (`403`), auch für `$expand` hinein |
| Feld | `HideUnless`: beim Lesen weggelassen, in Filtern, Sortierung, Facetten, Export, Berichten, Suche, Assistent und Webhooks abgelehnt |
| Zeile | dein `IODataEntityFilter<T>` (Code), gestaffelte Datenfilter (Administratoren), die Gruppenauswahl für Listen; ungültige Filter und fehlende Geltungsbereiche schlagen geschlossen fehl |
| Überall | Listen, Einzelabrufe, `$expand`, Facetten, Suche, Export, Berichte, lokale Kopien, `query_data` von Assistent und MCP, Alarmregeln und Webhook-Endpunkte (als ihr Besitzer) lesen über dieselben Filter |
| Live-Aktualisierung | ein Set zu verfolgen braucht seine Berechtigung; ein Watch teilt Verfolgern Typ und ID einer geänderten Zeile mit (keine Werte), und jede Seite lädt über ihre eigene gefilterte Abfrage neu. Wo schon die IDs von Zeilen vertraulich sind, überwache das Set nicht |
| Gerät | lokale Kopien enthalten nur, was der Benutzer lesen darf, werden pro Benutzer und Auswahl gehalten und beim Abmelden gelöscht, sind aber nicht verschlüsselt: sensible Sets bleiben auf dem Server |

## Checkliste

- [ ] Einfacher `DbContext` für die externe Datenbank, `AddCoworkeeExternalDbContext<T>()`, ein eigener Login (wo möglich nur lesend), der Connection-String als Geheimnis für die API.
- [ ] Ein OData-Set pro Tabelle, die die Oberfläche zeigt, jedes hinter einer Berechtigung; `HideUnless` für Felder, die manche Benutzer nicht sehen dürfen.
- [ ] Ein Zeilenfilter pro Set (`IODataEntityFilter<T>`) und eine `IGroupRowSource<T>`, wo Administratoren nach Gruppe filtern sollen.
- [ ] `ChangedAt` und `Overlap` für lokale Kopien externer Sets, SQLite im Browser für große; Indizes auf diesen Datumsspalten.
- [ ] `AddRealtimeWatch<T>` für Sets, die andere Systeme schreiben, dann Webhooks, Alarme und Workflows mit `AddAllEntities()` und `Watch<T>`.
- [ ] Migrationen nur für die Datenbank der App (Watch-Marken, Alarme, Webhooks), keine für die externe.
