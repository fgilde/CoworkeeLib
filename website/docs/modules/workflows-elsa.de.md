# Elsa-Workflows

`Coworkee.Workflows.Elsa` hostet [Elsa Workflows 3](https://elsa-workflows.github.io/elsa-documentation/) (MIT, 3.9 mit Builds für .NET 10) in der API einer Coworkee-App. Verwende es, wenn Administratoren lang laufende Abläufe selbst bauen sollen, über die Zustände und Genehmigungen hinaus, die du mit [Workflows und Genehmigungen](workflows.md) im Code deklarierst. Ein Beispiel: „Wenn ein Produkt genehmigt ist, zwei Tage warten, die offenen Bestellungen abfragen und den Vertrieb benachrichtigen.“

```csharp
[DependsOn(typeof(MyAppDatabaseModule), typeof(CoworkeeWorkflowsElsaModule))]
public sealed class MyAppApiModule : CoworkeeModule, IWebModule { ... }
```

Nimm es nur in den API-Host auf: Elsa startet dort seine eigenen Hintergrunddienste. Das Modul hängt von `CoworkeeWorkflowsModule` ab.

## Was es einrichtet

- **Datenbank**: Elsas Workflow-Definitionen und Laufzeittabellen liegen in der Datenbank der App (Postgres, SQL Server oder SQLite, dieselbe Verbindung wie die App). Elsas eigene Migrationen legen sie beim Start der API an. Mit `Coworkee:Workflows:Elsa:ConnectionString` verwendest du eine andere Datenbank.
- **API**: Elsas REST-API liegt unter `/api/elsa`, erreichbar über den BFF wie der Rest der API.
    - Zugriff haben nur angemeldete Benutzer des System-Mandanten mit der Berechtigung `Workflows.Elsa.Manage`. Definitionen und Instanzen sind global, ein Administrator eines anderen Mandanten würde also ändern oder ausführen, wovon alle Mandanten abhängen. Elsas eigene Benutzer und Rollen werden nicht verwendet.
    - Elsas Endpunkte fehlen im OpenAPI-Dokument und in den SDKs der App, und die Validierungsfehler der App behalten ihre Eigenschaftsnamen (`Brand.Name`).
- **Workflows im Code**: `services.AddWorkflow<MyWorkflow>()` registriert einen in C# geschriebenen Workflow.
- **Timer**: Elsas *Delay*, *Timer*, *Cron* und *Start at* laufen als Hangfire-Jobs der App. Jeder läuft nur einmal, egal wie viele API-Instanzen es gibt (siehe [Timer](#timer)).
- **Schalter**: Du kannst jeden Workflow aus- und einschalten, auf der Seite *Automatisierte Workflows* und in Elsa Studio. Ein ausgeschalteter Workflow bleibt nach einem Neustart aus (siehe [Workflows ein- und ausschalten](#workflows-ein-und-ausschalten)).

## Aktivitäten und Trigger

| Aktivität | Kategorie *Coworkee* |
|---|---|
| **Workflow state reached** (Trigger) | startet oder setzt fort, wenn der Workflow einer Entity einen Zustand erreicht, z. B. `Products` erreicht `Approved`; liefert die Id der Entity und den Benutzer |
| **Entity changed** (Trigger) | startet, wenn eine Entity eines beobachteten Typs angelegt, geändert oder gelöscht wird, auch bei Zeilen beobachteter externer Sets |
| **Signal received** (Trigger) | startet, wenn die App ein Signal sendet (`booking.created`); weiter hinten im Workflow wartet es auf das Signal, mit gesetzter *Entity id* nur auf das einer Entity (siehe [Signale](#signale)) |
| **Wait for approval** | wartet auf die Entscheidung über die Genehmigung der Entity und geht mit *Approved*, *Rejected* oder *Expired* weiter |
| **Run transition** | führt einen Übergang des Workflows einer Entity als Benutzer aus; die Bedingungen gelten |
| **Send command** | schickt einen beliebigen Command oder eine Query der App über den Dispatcher als Benutzer (`RunTransitionCommand`, ein eigenes `CreateOrderCommand`, ...), mit dessen Berechtigungen, Validierung und Unit of Work; das Ergebnis kommt als JSON zurück |
| **Notify** | benachrichtigt Benutzer und die Mitglieder einer Rolle, in der App und per Mail, wie jeder es für den Benachrichtigungstyp gewählt hat (*Notification type*, Standard `workflow`) |
| **Query OData** | liest ein OData-Set der App, z. B. `Products` mit `$filter=Rate gt 100` |

Elsas Kategorie *Scheduling* ergänzt **Delay** (eine Zeitspanne warten), **Timer** (in jedem Intervall starten oder weitergehen), **Cron** (nach einem Cron-Ausdruck) und **Start at** (zu einem Zeitpunkt).

*Run as* ist der Benutzer, als der eine Aktivität handelt. Lässt du es leer, ist es der Benutzer, dessen Aktion den Workflow gestartet hat oder dessen Signal, Entscheidung oder Änderung ihn zuletzt weitergebracht hat. Bei jedem Start und jedem Fortsetzen werden an der Instanz Benutzer, Mandant und imitierender Benutzer festgehalten, so wie die App sie authentifiziert hat (ein Timer behält die festgehaltenen Werte). Die Eingabe des Workflows bestimmt nie, als wer eine Aktivität handelt, egal was an Elsas Execute-API geschickt wird.

- *Run as* akzeptiert nur aktive Benutzer des Mandanten der Instanz. Eine Instanz ohne Mandant (ein Timer hat sie gestartet) darf als jeder aktive Benutzer laufen, deshalb entwerfen nur die Administratoren des System-Mandanten Workflows.
- Wurde der Benutzer, der die Instanz weitergebracht hat, inzwischen deaktiviert, benachrichtigt *Notify* als System im Mandanten der Instanz (mit einer Warnung im Log), und *Run transition* und *Send command* lehnen ab.
- Ein Workflow, den ein Timer gestartet hat, hat keinen Benutzer: Setze dort *Run as*.

Entity-Typen, deren Änderungen Workflows starten, schaltest du ausdrücklich frei:

```csharp
services.AddCoworkeeElsa(elsa => elsa.Watch<Product>("Products"));
```

Du kannst `Watch<T>` auch für Sets verwenden, die ein anderes System schreibt, etwa die Lagerartikel eines ERP. Beobachte das Set dafür zusätzlich mit [`AddRealtimeWatch<T>`](realtime.md#anderungen-an-entities). *Entity changed* startet dann mit *Created* oder *Updated* für jede Zeile, die dabei als geändert erkannt wird. Das Set wird auch gelesen, wenn es keine Seite geöffnet hat, und der Trigger startet nur einmal, egal wie viele Instanzen die Änderung finden. Die Zeilen brauchen einen Guid-Schlüssel. Bei einem Typ aus der eigenen Datenbank der App startet der Trigger nur, wenn die App speichert, und ein `AddRealtimeWatch` darauf ändert nichts.

```csharp
services.AddRealtimeWatch<StockItem>(ErpPermissions.StockItems.View, watch => watch.ChangedAt(s => s.UpdatedAtUtc));
services.AddCoworkeeElsa(elsa => elsa.Watch<StockItem>("StockItems"));
```

Als Trigger starten *Workflow state reached* und *Entity changed* bei einem Übergang oder einer Änderung jedes Mandanten, und der Workflow läuft in diesem Mandanten. Weiter hinten im Workflow warten sie nur auf einen Übergang oder eine Änderung des eigenen Mandanten der Instanz.

Wartepunkte, die vor dem Update einer App auf diese Version entstanden, werden beim Start der API dem Mandanten ihrer Instanz zugeordnet (in Portionen, jeder Wartepunkt nur einmal, egal wie viele Instanzen starten). Lässt sich der Mandant nicht bestimmen, bleibt der Wartepunkt, wie er war, und eine Warnung wird protokolliert: Er geht bei einem Übergang oder einer Änderung jedes Mandanten weiter, bis er endet.

Die Trigger werden nach dem Commit über die Outbox ausgelöst. Sie reagieren auf Übergänge und Entscheidungen (die Domain-Events des Workflow-Moduls) und auf Änderungen beobachteter Entities, die in derselben Transaktion in die Outbox geschrieben werden. Nichts geht verloren, wenn Elsa beschäftigt ist, und ein fehlschlagender Workflow rollt die Änderung des Benutzers nicht zurück.

Eine Instanz, die mit *Workflow state reached*, *Entity changed*, *Wait for approval* oder *Signal received* wartet, geht nur mit dem weiter, was geschieht, während sie wartet. Ein Übergang, eine Änderung, eine Entscheidung oder ein Signal, auf das kein Workflow gewartet hat, setzt keine Instanz fort, die erst danach zu warten beginnt. (Elsas Bookmark-Queue würde es zehn Minuten aufheben und eine solche Instanz sofort fortsetzen.) Es bleibt nur eine Minute in der Queue, für eine Instanz, die schon wartet, deren Warten aber noch nicht gespeichert ist. Das kommt zum Beispiel vor, wenn die App ein Signal sendet, während der Workflow, der gleich darauf warten wird, noch läuft.

**Query OData** ruft den eigenen OData-Endpunkt der App über HTTP mit einem persönlichen API-Schlüssel eines Dienstbenutzers auf, deshalb gelten dessen Berechtigungen:

| Einstellung | |
|---|---|
| `Coworkee:Workflows:Elsa:ApiUrl` | die Basisadresse der API, z. B. `https://api.example.com` |
| `Coworkee:Workflows:Elsa:ApiKey` | ein persönlicher API-Schlüssel (in User Secrets oder einem Vault ablegen) |

## Trigger im Designer

Ein in Elsa Studio gezeichneter Workflow startet mit den Coworkee-Triggern wie einer in C#. Drei Dinge entscheiden, ob er startet:

- **Der Start**: Der erste Trigger, den du auf ein Flowchart ziehst, ist sein Start (Studio setzt den Haken *Trigger workflow* auf dem Reiter *Common* der Aktivität). Ein Trigger ohne den Haken startet den Workflow nicht; er wartet nur, wenn der Workflow ihn erreicht. In JSON an die API ist das `"customProperties": { "canStartWorkflow": true }` an der Aktivität.
- **Die Namen**: Groß- und Kleinschreibung zählen.
    - *Entity type* von *Entity changed* ist genau der Name aus `Watch<T>("Products")`.
    - *Entity type* von *Workflow state reached* ist der Name aus `AddCoworkeeWorkflows` (`workflows.Entity<Product>("Products", ...)`), und *State* ist der Name des Zustands.
    - Ein leeres *Action* bedeutet *Created*.
- **Die Beobachtung**: *Entity changed* startet nur für Typen, die die App mit `AddCoworkeeElsa(e => e.Watch<T>(...))` beobachtet. Für jeden anderen Typ erfährt Elsa nichts von Änderungen. Veröffentlichst du einen solchen Workflow, steht im Log die Warnung *Entity changed in the workflow ... names the entity type '...', which no AddCoworkeeElsa(e => e.Watch&lt;T&gt;(...)) watches*.

Der Workflow muss veröffentlicht sein (sein Schalter auf *Automatisierte Workflows* ist an). Diese Seite zeigt auch seine laufenden Instanzen und die mit einem Fehler beendeten. Ein über die API gespeicherter Workflow sieht so aus (ein Flowchart mit *Entity changed* und *Notify*, Eingaben als Literale):

```json
{
  "model": {
    "definitionId": "new-products", "name": "New products", "version": 1,
    "root": {
      "id": "Flowchart1", "type": "Elsa.Flowchart", "version": 1,
      "activities": [
        {
          "id": "Trigger1", "type": "Coworkee.EntityChangedTrigger", "version": 1,
          "customProperties": { "canStartWorkflow": true },
          "entityType": { "typeName": "String", "expression": { "type": "Literal", "value": "Products" } },
          "action": { "typeName": "String", "expression": { "type": "Literal", "value": "Created" } }
        },
        {
          "id": "Notify1", "type": "Coworkee.Notify", "version": 1,
          "role": { "typeName": "String", "expression": { "type": "Literal", "value": "Product Manager" } },
          "title": { "typeName": "String", "expression": { "type": "Literal", "value": "A new product" } }
        }
      ],
      "connections": [ { "source": { "activity": "Trigger1", "port": "Done" }, "target": { "activity": "Notify1", "port": "In" } } ]
    }
  },
  "publish": true
}
```

`POST /api/elsa/workflow-definitions` speichert ihn (und veröffentlicht ihn mit `"publish": true`), wie Studio es tut.

## Mehrere Instanzen

Elsa verwendet Sperren für seine Migrationen, für das Indizieren der Trigger und für das Fortsetzen und Verteilen von Instanzen. Coworkee nutzt dafür die [verteilte Sperre](background-jobs.md#nur-eine-instanz-gleichzeitig) der App (`IDistributedLock`), deshalb gelten sie über alle Replikate der API:

- Postgres: ein Advisory Lock
- SQL Server: ein Application Lock
- SQLite: eine Dateisperre im Temp-Ordner
- Redis, mit `Coworkee:DistributedLock:Provider` = `Redis`

Du musst dafür nichts konfigurieren. Elsa schreibt außerdem nichts unterhalb des Ordners der App. Elsas eigener Standard ist eine Dateisperre in `App_Data/locks` des Arbeitsverzeichnisses. Sie schlug in einem Container fehl, der als Benutzer ohne Root-Rechte läuft (`/app` ist nicht beschreibbar; die .NET-Images laufen als `app`), und dann legte Elsa keine seiner Tabellen an und speicherte keinen C#-Workflow.

Elsas Migrationen laufen unter dieser Sperre einmal je Start einer Instanz. Ein zweites Replikat wartet auf das erste und findet nichts mehr zu migrieren (EF Core verwendet zusätzlich eine eigene Migrationssperre).

## Timer

*Delay*, *Timer*, *Cron* und *Start at* sind Hangfire-Jobs der App ([Hintergrundjobs](background-jobs.md)) in ihrem gemeinsamen Job-Speicher. Ein Timer ist ein Job, egal welche API-Instanz ihn geplant hat, und läuft auf den Instanzen, die Jobs abarbeiten. Im Hangfire-Dashboard heißen die Jobs `ElsaScheduleJob`. *Cron* ist ein wiederkehrender Hangfire-Job. *Timer* plant bei jedem Lauf den nächsten; nach einer Pause ist das der erste fällige Zeitpunkt nach jetzt, verpasste Läufe werden also nicht nachgeholt.

Neustarts und mehrere Replikate führen einen Timer nicht doppelt aus. Jede Instanz plant beim Start alle Timer neu (so stellt Elsa sie wieder her), unter der [verteilten Sperre](background-jobs.md#nur-eine-instanz-gleichzeitig). Ein Timer, dessen Job noch wartet, bleibt unberührt, und ein einmaliger Timer, der für seinen Zeitpunkt schon lief, wird nicht neu geplant.

Es läuft nur der Job, auf den ein Timer zeigt. Diese Jobs tun nichts:

- ein Job, den Hangfire wiederholt, nachdem sein Nachfolger geplant ist
- ein im Dashboard erneut eingereihter Job
- der Job eines inzwischen abgemeldeten Timers

Einen fehlgeschlagenen Lauf wiederholt Hangfire wie bei jedem Job. Der Timer eines Triggers startet seinen Workflow nur, solange diese Version noch veröffentlicht ist. Der Job bekommt Elsas Anfragen vollständig (Eingabe, Eigenschaften, Variablen, Eltern-Instanz, Aktivität).

Elsa verwendet den `TimeProvider` der App als Uhr, eine simulierte Zeit in Tests bewegt also auch Verzögerungen und Timer. Mit SQLite speichert Hangfire die Jobs nur im Arbeitsspeicher, und wartende Timer gehen bei einem Neustart verloren (nur für die Entwicklung).

```csharp
public sealed class RemindReviewerWorkflow : WorkflowBase
{
    protected override void Build(IWorkflowBuilder builder) => builder.Root = new Sequence
    {
        Activities =
        {
            new SignalReceived { Signal = new("document.uploaded"), CanStartWorkflow = true },
            new Delay(TimeSpan.FromHours(4)),
            new Notify { Role = new("Reviewer"), Title = new("Ein Dokument wartet seit vier Stunden auf Prüfung") },
        },
    };
}
```

## Signale

Mit `IWorkflowSignals` starten Apps Workflows aus ihren eigenen Ereignissen und setzen sie fort, zum Beispiel wenn eine Buchung angelegt, ein Dokument hochgeladen oder ein Alarm ausgelöst wurde. Das Signal geht wie die anderen Trigger mit dem Speichern der Unit of Work über die Outbox, wird also nur gesendet, wenn die Änderung festgeschrieben ist.

```csharp
internal sealed class CreateBookingHandler(AppDbContext db, IWorkflowSignals signals) : IHandler<CreateBookingCommand, Result<Guid>>
{
    public async Task<Result<Guid>> HandleAsync(CreateBookingCommand request, CancellationToken cancellationToken)
    {
        var booking = new Booking { Number = request.Number };
        db.Add(booking);
        await signals.SendAsync("booking.created", "Bookings", booking.Id, new { booking.Number }, cancellationToken);
        return booking.Id;   // die Pipeline speichert: Buchung und Signal in einer Transaktion
    }
}
```

Als Trigger startet *Signal received* einen Workflow nur nach dem Namen des Signals. Es liefert Entity-Typ, Entity-Id, die mitgeschickten Daten als JSON und wer gesendet hat. Der Workflow startet im Mandanten des Senders. Weiter hinten im Workflow wartet *Signal received* nur auf Signale des eigenen Mandanten der Instanz. Ist *Entity id* gesetzt (zum Beispiel auf eine Variable aus dem Trigger), wartet es nur auf das Signal dieser Entity:

```csharp
var bookingId = builder.WithVariable<Guid?>("BookingId", null);
builder.Root = new Sequence
{
    Activities =
    {
        new SignalReceived { Signal = new("booking.created"), SignalEntityId = new(bookingId), CanStartWorkflow = true },
        new SignalReceived { Signal = new("booking.confirmed"), EntityId = new(bookingId) },
        new Notify { Role = new("Operations"), Title = new("Eine Buchung wurde bestätigt") },
    },
};
```

Außerhalb eines Commands (in einem Hintergrunddienst oder einem Domain-Event-Handler) rufst du nach `SendAsync` noch `SaveChangesAsync` auf. Mit wenigen Zeilen machst du Domain-Events zu Signalen, die der App ebenso wie die anderer Module (zum Beispiel die Alarme von Coworkee.Alerts):

```csharp
internal sealed class DelaySignals(IWorkflowSignals signals, CoworkeeDbContext db) : IDomainEventHandler<ShipmentDelayed>
{
    public async Task HandleAsync(ShipmentDelayed e, CancellationToken cancellationToken)
    {
        await signals.SendAsync("shipment.delayed", "Shipments", e.ShipmentId, new { e.Days }, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
    }
}
```

## Workflows ein- und ausschalten

*Administration > System > Automatisierte Workflows* (`/cw/admin/workflows`, Berechtigung `Workflows.Elsa.Manage`, nur im System-Mandanten) listet alle Elsa-Workflows auf. Für jeden zeigt die Seite:

- Name und Beschreibung und ob er in C# geschrieben oder im Designer gezeichnet ist
- seine neueste Version (und die veröffentlichte, wenn sie abweicht)
- die laufenden oder wartenden Instanzen und die mit einem Fehler beendeten
- wer ihn zuletzt geschaltet hat und wann
- einen Schalter und einen Link zu Elsa Studio

![Die Seite Automatisierte Workflows auf Deutsch: vier Workflows, drei eingeschaltet, mit ihren Instanzen und wer sie zuletzt geschaltet hat](../assets/screenshots/elsa-workflows-light-de.webp){ .shot loading=lazy }

Ein ausgeschalteter Workflow startet keine neuen Instanzen; laufende laufen zu Ende. Der Schalter tut dasselbe wie Elsas eigenes *Veröffentlichen* und *Zurückziehen*, und auch *Publish* und *Retract* in Elsa Studio schalten den Workflow:

- Ausschalten zieht die veröffentlichte Version zurück.
- Einschalten veröffentlicht wieder die Version, die vorher lief. Ein neuerer Entwurf bleibt Entwurf. Gibt es keine solche Version, wird die neueste veröffentlicht.
- Hat ein fehlgeschlagener Versuch eine Zeile zurückgelassen, repariert erneutes Schalten sie.

Der Zustand wird in der Datenbank der App gespeichert (`cw.WorkflowSwitches`) und auditiert, das Audit-Log zeigt also, wer was geschaltet hat. Das ist nötig, weil Elsa C#-Workflows bei jedem Start neu speichert und sie wieder veröffentlichen würde. Ein C#-Workflow, den du ausgeschaltet hast, bleibt deshalb nach einem Neustart oder Deployment aus, auf jeder Instanz.

Die Seite aktualisiert sich live für alle, die sie offen haben, nach jedem Veröffentlichen und Zurückziehen, auch aus Studio. Ohne die Tabelle (die Migration fehlt) zeigt die Seite eine Warnung, und das Schalten wirkt nur bis zum nächsten Neustart. Veröffentlichen und Zurückziehen in Studio funktionieren weiter.

![Die Rückfrage, bevor ein Workflow ausgeschaltet wird, dunkel](../assets/screenshots/elsa-workflows-switch-off-dark.webp){ .shot loading=lazy }

| API | |
|---|---|
| `GET /api/v1/workflows/elsa/definitions` | die Liste mit der Adresse von Elsa Studio (`GetElsaWorkflowsQuery`) |
| `PUT /api/v1/workflows/elsa/definitions/{definitionId}/enabled` | `{ "enabled": false }` schaltet ihn aus (`SwitchElsaWorkflowCommand`) |

Beides sind Requests des Dispatchers mit `[RequiresPermission(Workflows.Elsa.Manage)]`, deshalb können auch der [Assistent und MCP-Clients](ai.md) Workflows schalten. In der Blazor-App rufst du sie mit `IElsaWorkflowsApi` auf.

![Drei im Designer gezeichnete Workflows neben einem in C#, einer vom Administrator ausgeschaltet, dunkel (Forest)](../assets/screenshots/elsa-workflows-forest-dark.webp){ .shot loading=lazy }

## Elsa Studio

Elsa Studio, der visuelle Designer, läuft als **eigene App** neben der Blazor-App: `Coworkee.Workflows.Elsa.Studio` macht aus einem kleinen ASP.NET-Projekt einen Host für Elsa Studio (Blazor Server). Er ist bewusst nicht in die Blazor-App eingebettet. Studio ist eine vollständige Blazor-Anwendung mit eigenem Router, Layout, MudBlazor-Providern, Radzen, einer Diagramm-Bibliothek und Monaco, und jeder Benutzer der App würde es herunterladen, mit oder ohne Berechtigung.

```csharp
// MyApp.ElsaStudio/Program.cs
var builder = WebApplication.CreateBuilder(args);
builder.AddServiceDefaults();
builder.AddCoworkeeElsaStudio();

var app = builder.Build();
app.MapDefaultEndpoints();
app.MapCoworkeeElsaStudio();
app.Run();
```

Das Projekt verwendet `Microsoft.NET.Sdk.Web` mit `<RequiresAspNetWebAssets>true</RequiresAspNetWebAssets>` und das Paket `Coworkee.Workflows.Elsa.Studio`. Die Eigenschaft ist nötig, weil das Projekt keine eigenen `.razor`-Dateien hat und die Skripte des Frameworks deshalb anfordern muss.

- **Anmeldung**: Der Host meldet sich wie die Web-App am Auth-Server der App an, als eigener OIDC-Client (`Coworkee:Bff`, dieselben Einstellungen wie die Web-App, siehe [Clients und Scopes](../security/authentication.md#clients-und-scopes)). Benutzer und Anmeldeseite sind dieselben, auch mit Keycloak. Die Tokens bleiben auf dem Server, der Browser speichert nur ein Sitzungs-Cookie.
- **Berechtigung**: Studio ruft die Elsa-API der App-API (`Coworkee:Workflows:Elsa:Studio:BackendUrl`, z. B. `https://api.example.com/api/elsa`) serverseitig mit dem Access Token des Benutzers auf, die API entscheidet also. Wer `Workflows.Elsa.Manage` nicht hat oder nicht zum System-Mandanten gehört, sieht statt des Designers eine Seite, die das sagt.
- **Aktivitäten**: Die Palette zeigt die Kategorie *Coworkee* mit den Aktivitäten und Triggern von oben; ihre Ein- und Ausgaben kommen von der API.
- **Link**: Der Navigationseintrag *Workflow-Designer* der App (Gruppe System, für `Workflows.Elsa.Manage` im System-Mandanten) führt zu `/api/v1/workflows/elsa/studio`, das auf `Coworkee:Workflows:Elsa:StudioUrl` weiterleitet.

![Elsa Studio: die Workflow-Definitionen mit neuester und veröffentlichter Version](../assets/screenshots/elsa-studio-definitions-light.webp){ .shot loading=lazy }

![Der Designer von Elsa Studio, dunkel: Entity Changed Trigger, Query OData und Notify aus der Kategorie Coworkee](../assets/screenshots/elsa-studio-designer-dark.webp){ .shot loading=lazy }

### Im Aspire-AppHost

```csharp
app.AddElsaStudio<Projects.MyApp_ElsaStudio>();   // oder AddProjects(), das *_ElsaStudio findet
```

`AddElsaStudio` erledigt Folgendes. Rufe es auf, nachdem du die API hinzugefügt hast.

- Es registriert den Client `{app}-elsastudio` am Auth-Server (Redirect `/signin-oidc`, API-Scope).
- Es gibt dem Host ein eigenes Sitzungs-Cookie und die Adresse der Elsa-API der ersten API.
- Es setzt `Coworkee:Workflows:Elsa:StudioUrl` der APIs auf die Adresse des Designers.

In einem Deployment ist der Designer ein Tool wie Grafana: `coworkee deploy --without elsastudio` lässt ihn weg, und seine öffentliche Adresse ist der Parameter `<app>-elsastudio-url` (siehe [Deployment](../hosting/deployment.md#tools)).

Ohne laufenden Designer antwortet der Link mit 404. Du kannst Workflows weiterhin in C# (`WorkflowBase`) schreiben oder als JSON an die API schicken. In C# geschriebene Workflows erscheinen im Designer, wo du sie ändern und veröffentlichen kannst. Die veröffentlichte Version bleibt nach einem Neustart erhalten, und ein dort zurückgezogener Workflow bleibt zurückgezogen. Die Seite *Automatisierte Workflows* verlinkt jeden Workflow in den Designer.

## In einer neuen App

`coworkee new MyApp --workflows --elsa` (oder die Karte *Elsa-Workflows* im Studio) fügt das Paket der API hinzu. `--elsa-studio` (Karte *Workflow-Designer*) fügt das Projekt `MyApp.ElsaStudio` und seine Zeile im AppHost hinzu.

Mit den Beispielen benachrichtigt `MyApp.Api/Workflows/ProductApprovedWorkflow.cs` die Produktmanager, wenn ein Produkt genehmigt ist. Die API beobachtet außerdem Produkte und Marken (`Watch<Product>("Products").Watch<Brand>("Brands")`), sodass *Entity changed* auf `Products` oder `Brands` im Designer gezeichnete Workflows startet.
