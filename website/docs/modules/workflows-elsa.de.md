# Elsa-Workflows

`Coworkee.Workflows.Elsa` hostet [Elsa Workflows 3](https://elsa-workflows.github.io/elsa-documentation/) (MIT, 3.9 mit Builds für .NET 10) in der API einer Coworkee-App. Nimm es, wenn Administratoren lang laufende Abläufe selbst bauen sollen, über die im Code deklarierten Zustände und Genehmigungen von [Workflows und Genehmigungen](workflows.md) hinaus: „Wenn ein Produkt genehmigt ist, zwei Tage warten, die offenen Bestellungen abfragen und den Vertrieb benachrichtigen."

```csharp
[DependsOn(typeof(MyAppDatabaseModule), typeof(CoworkeeWorkflowsElsaModule))]
public sealed class MyAppApiModule : CoworkeeModule, IWebModule { ... }
```

Nimm es nur in den API-Host auf: Elsa startet dort seine eigenen Hintergrunddienste. Das Modul hängt von `CoworkeeWorkflowsModule` ab.

## Was es einrichtet

- **Datenbank**: Elsas Workflow-Definitionen und Laufzeittabellen liegen in der Datenbank der App (Postgres, SQL Server oder SQLite, dieselbe Verbindung wie die App) mit Elsas eigenen Migrationen, die beim Start der API laufen. `Coworkee:Workflows:Elsa:ConnectionString` legt sie woanders ab.
- **API**: Elsas REST-API unter `/api/elsa`, erreichbar über den BFF wie der Rest der API. Nur angemeldete Benutzer mit der Berechtigung `Workflows.Elsa.Manage` kommen durch; Elsas eigene Benutzer und Rollen werden nicht verwendet. Elsas Endpunkte fehlen im OpenAPI-Dokument und in den SDKs der App, und die Validierungsfehler der App behalten ihre Eigenschaftsnamen (`Brand.Name`).
- **Workflows im Code**: `services.AddWorkflow<MyWorkflow>()` registriert einen in C# geschriebenen Workflow.
- **Timer**: Elsas *Delay*, *Timer*, *Cron* und *Start at* laufen als Jobs des Hangfire der App, einmal, wie viele API-Instanzen auch laufen (siehe [Timer](#timer)).
- **Schalter**: Jeder Workflow lässt sich ab- und einschalten, auf der Seite *Automatisierte Workflows* und in Elsa Studio; ein abgeschalteter Workflow bleibt nach einem Neustart aus (siehe [Workflows ein- und ausschalten](#workflows-ein-und-ausschalten)).

## Aktivitäten und Trigger

| Aktivität | Kategorie *Coworkee* |
|---|---|
| **Workflow state reached** (Trigger) | startet oder setzt fort, wenn der Workflow einer Entität einen Zustand erreicht, z. B. `Products` erreicht `Approved`; liefert die Id der Entität und den Benutzer |
| **Entity changed** (Trigger) | startet, wenn eine Entität eines beobachteten Typs angelegt, geändert oder gelöscht wird, auch Zeilen überwachter fremder Sets |
| **Signal received** (Trigger) | startet, wenn die App ein Signal sendet (`booking.created`); weiter hinten im Workflow wartet es auf das Signal, mit gesetzter *Entity id* nur auf das einer Entität (siehe [Signale](#signale)) |
| **Wait for approval** | wartet auf die Entscheidung über die Genehmigung der Entität und geht mit *Approved*, *Rejected* oder *Expired* weiter |
| **Run transition** | führt einen Übergang des Entitäts-Workflows als Benutzer aus; die Bedingungen gelten |
| **Send command** | schickt einen beliebigen Befehl oder eine Abfrage der App über den Dispatcher als Benutzer (`RunTransitionCommand`, ein eigenes `CreateOrderCommand`, ...), mit dessen Berechtigungen, Validierung und Unit of Work; das Ergebnis kommt als JSON zurück |
| **Notify** | benachrichtigt Benutzer und die Mitglieder einer Rolle, in der App und per Mail, wie jeder es für den Benachrichtigungstyp gewählt hat (*Notification type*, Standard `workflow`) |
| **Query OData** | liest eine OData-Entitätsmenge der App, z. B. `Products` mit `$filter=Rate gt 100` |

Elsas Kategorie *Scheduling* ergänzt **Delay** (eine Zeitspanne warten), **Timer** (in jedem Intervall starten oder weitergehen), **Cron** (nach einem Cron-Ausdruck) und **Start at** (zu einem Zeitpunkt).

*Run as* ist der Benutzer, als der eine Aktivität handelt; leer bleibt es der Benutzer, dessen Aktion den Workflow gestartet hat (oder das letzte Signal, die letzte Entscheidung oder Änderung, die ihn weitergebracht hat; ein Timer behält diesen Benutzer). Wer Workflows entwerfen darf, kann also als jeder Benutzer handeln, deshalb gehört `Workflows.Elsa.Manage` nur Administratoren. Ein Workflow, den ein Timer gestartet hat, hat keinen Benutzer: Setz dort *Run as*.

Entitätstypen, deren Änderungen Workflows starten, werden ausdrücklich freigeschaltet:

```csharp
services.AddCoworkeeElsa(elsa => elsa.Watch<Product>("Products"));
```

`Watch<T>` nimmt auch Sets, die ein anderes System schreibt: Ein mit [`AddRealtimeWatch<T>`](realtime.md#anderungen-an-entities) überwachtes Set (etwa die Sendungen des Hubs) startet *Entity changed* mit *Created* oder *Updated* für jede Zeile, die die Überwachung geändert findet, gelesen auch, wenn keine Seite dem Set folgt, einmal, wie viele Instanzen die Änderung auch finden. Die Zeilen brauchen einen Guid-Schlüssel.

```csharp
services.AddRealtimeWatch<CalculatedShipment>(HubPermissions.Shipment.View, watch => watch.ChangedAt(s => s.DateUpdatedUtc));
services.AddCoworkeeElsa(elsa => elsa.Watch<CalculatedShipment>("Shipments"));
```

Die Trigger werden nach dem Commit über die Outbox versorgt: Übergänge und Entscheidungen (die Domain-Events des Workflow-Moduls) und die Änderungen beobachteter Entitäten, die in derselben Transaktion in die Outbox geschrieben werden. Nichts geht verloren, wenn Elsa beschäftigt ist, und ein scheiternder Workflow rollt die Änderung des Benutzers nicht zurück.

**Query OData** ruft den eigenen OData-Endpunkt der App über HTTP mit einem persönlichen API-Schlüssel eines Dienstbenutzers auf, es gelten also dessen Berechtigungen:

| Einstellung | |
|---|---|
| `Coworkee:Workflows:Elsa:ApiUrl` | die Basisadresse der API, z. B. `https://api.example.com` |
| `Coworkee:Workflows:Elsa:ApiKey` | ein persönlicher API-Schlüssel (in User Secrets oder einem Vault ablegen) |

## Timer

*Delay*, *Timer*, *Cron* und *Start at* sind Hangfire-Jobs der App ([Hintergrundjobs](background-jobs.md)) in ihrem gemeinsamen Job-Speicher: Ein Timer ist ein Job, egal welche API-Instanz ihn geplant hat, und läuft auf den Instanzen, die Jobs abarbeiten. Jede Instanz plant beim Start alle Timer neu (so stellt Elsa sie wieder her); ein Timer, dessen Job noch wartet, bleibt unter der [verteilten Sperre](background-jobs.md#nur-eine-instanz-gleichzeitig) unberührt, sodass Neustarts und mehrere Replikate ihn nie doppelt ausführen. *Cron* ist ein wiederkehrender Hangfire-Job; *Timer* plant beim Lauf den nächsten (nach einer Pause den ersten fälligen Zeitpunkt nach jetzt, kein Schwall verpasster Läufe). Im Hangfire-Dashboard heißen die Jobs `ElsaScheduleJob`.

Elsas Uhr ist der `TimeProvider` der App, eine vorgetäuschte Zeit in Tests bewegt also auch Verzögerungen und Timer. Mit SQLite hält Hangfire die Jobs im Speicher: Wartende Timer gehen bei einem Neustart verloren (nur für die Entwicklung).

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

Apps starten und setzen Workflows mit `IWorkflowSignals` aus ihren eigenen Ereignissen fort: eine Buchung wurde angelegt, ein Dokument hochgeladen, ein Alarm ausgelöst. Das Signal geht wie die anderen Trigger mit dem Speichern der Unit of Work über die Outbox, wird also nur gesendet, wenn die Änderung festgeschrieben ist.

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

*Signal received* mit dem Namen des Signals startet einen Workflow (als Trigger, nur nach dem Namen) und liefert Entitätstyp, Entitäts-Id, die mitgeschickten Daten als JSON und wer gesendet hat. Weiter hinten im Workflow wartet es; mit gesetzter *Entity id* (etwa einer Variablen aus dem Trigger) nur auf das Signal dieser Entität:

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

Außerhalb eines Befehls (ein Hintergrunddienst, ein Domain-Event-Handler) ruf nach `SendAsync` noch `SaveChangesAsync` auf. Domain-Events werden mit wenigen Zeilen zu Signalen, die der App ebenso wie die anderer Module (etwa die Alarme von Coworkee.Alerts):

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

*Administration > System > Automatisierte Workflows* (`/admin/workflows`, Berechtigung `Workflows.Elsa.Manage`) listet jeden Elsa-Workflow: Name und Beschreibung, ob er in C# geschrieben oder im Designer gezeichnet ist, seine neueste Version (und die veröffentlichte, wenn sie abweicht), die laufenden oder wartenden Instanzen und die mit einem Fehler beendeten, wer ihn zuletzt wann geschaltet hat, einen Schalter und einen Link in Elsa Studio.

![Die Seite Automatisierte Workflows auf Deutsch: vier Workflows, drei eingeschaltet, mit ihren Instanzen und wer sie zuletzt geschaltet hat](../assets/screenshots/elsa-workflows-light-de.webp){ .shot loading=lazy }

Ein abgeschalteter Workflow startet keine neuen Instanzen; laufende beenden sich. Schalten ist Elsas eigenes *Veröffentlichen* und *Zurückziehen*: Der Schalter auf der Seite veröffentlicht die neueste Version oder zieht die veröffentlichte zurück, und *Publish* und *Retract* in Elsa Studio schalten ihn genauso. Der Zustand liegt in der Datenbank der App (`cw.WorkflowSwitches`, auditiert: Das Audit-Protokoll zeigt, wer was geschaltet hat), denn Elsa speichert C#-Workflows bei jedem Start neu und würde sie wieder veröffentlichen; ein abgeschalteter C#-Workflow bleibt nach einem Neustart oder Deployment aus, auf jeder Instanz. Die Seite aktualisiert sich live für alle, die sie offen haben (`WorkflowSwitch` ist `[Realtime(Workflows.Elsa.Manage)]`).

![Die Rückfrage, bevor ein Workflow abgeschaltet wird, dunkel](../assets/screenshots/elsa-workflows-switch-off-dark.webp){ .shot loading=lazy }

| API | |
|---|---|
| `GET /api/v1/workflows/elsa/definitions` | die Liste mit der Adresse von Elsa Studio (`GetElsaWorkflowsQuery`) |
| `PUT /api/v1/workflows/elsa/definitions/{definitionId}/enabled` | `{ "enabled": false }` schaltet ihn ab (`SwitchElsaWorkflowCommand`) |

Beides sind Requests des Dispatchers mit `[RequiresPermission(Workflows.Elsa.Manage)]`, also können auch der [Assistent und MCP-Clients](ai.md) Workflows schalten. In der Blazor-App ruft `IElsaWorkflowsApi` sie auf.

## Elsa Studio

Elsa Studio, der visuelle Designer, läuft als **eigene App** neben der Blazor-App: `Coworkee.Workflows.Elsa.Studio` macht aus einem kleinen ASP.NET-Projekt einen Host für Elsa Studio (Blazor Server). In die Blazor-App eingebettet ist er bewusst nicht: Studio ist eine vollständige Blazor-Anwendung mit eigenem Router, Layout, MudBlazor-Providern, Radzen, einer Diagramm-Bibliothek und Monaco, und jeder Benutzer der App lüde es herunter, mit oder ohne Berechtigung.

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

Das Projekt ist `Microsoft.NET.Sdk.Web` mit `<RequiresAspNetWebAssets>true</RequiresAspNetWebAssets>` (es hat keine eigenen `.razor`-Dateien, die Skripte des Frameworks müssen angefordert werden) und dem Paket `Coworkee.Workflows.Elsa.Studio`.

- **Anmeldung**: Der Host meldet sich wie die Web-App am Auth-Server der App an, als eigener OIDC-Client (`Coworkee:Bff`, dieselben Einstellungen wie die Web-App, siehe [Clients und Scopes](../security/authentication.md#clients-und-scopes)): dieselben Benutzer, dieselbe Anmeldeseite, Keycloak inklusive. Die Tokens bleiben auf dem Server, der Browser hält nur ein Sitzungscookie.
- **Berechtigung**: Studio ruft die Elsa-API der API (`Coworkee:Workflows:Elsa:Studio:BackendUrl`, z. B. `https://api.example.com/api/elsa`) serverseitig mit dem Access Token des Benutzers auf, die API entscheidet also. Wer `Workflows.Elsa.Manage` nicht hat, sieht statt des Designers eine Seite, die das sagt.
- **Aktivitäten**: Die Palette zeigt die Kategorie *Coworkee* mit den Aktivitäten und Triggern von oben; ihre Ein- und Ausgaben kommen von der API.
- **Link**: Der Navigationseintrag *Workflow designer* der App (Gruppe System, für `Workflows.Elsa.Manage`) führt auf `/api/v1/workflows/elsa/studio`, das auf `Coworkee:Workflows:Elsa:StudioUrl` weiterleitet.

### Im Aspire-App-Host

```csharp
app.AddElsaStudio<Projects.MyApp_ElsaStudio>();   // oder AddProjects(), das *_ElsaStudio findet
```

`AddElsaStudio` registriert den Client `{app}-elsastudio` am Auth-Server (Redirect `/signin-oidc`, API-Scope), gibt dem Host ein eigenes Sitzungscookie und die Adresse der Elsa-API der ersten API und setzt `Coworkee:Workflows:Elsa:StudioUrl` der APIs auf die Adresse des Designers. Ruf es nach der API auf. In einem Deployment ist es ein Werkzeug wie Grafana: `coworkee deploy --without elsastudio` lässt es weg, seine öffentliche Adresse ist der Parameter `<app>-elsastudio-url` (siehe [Deployment](../hosting/deployment.md#tools)).

Ohne laufenden Designer antwortet der Link mit 404; Workflows lassen sich weiter in C# (`WorkflowBase`) schreiben oder als JSON an die API schicken. In C# geschriebene Workflows erscheinen im Designer und lassen sich dort ändern und veröffentlichen; die veröffentlichte Version bleibt nach einem Neustart, ebenso ein dort zurückgezogener Workflow. Die Seite *Automatisierte Workflows* verlinkt jeden Workflow in den Designer.

## In einer neuen App

`coworkee new MyApp --workflows --elsa` (oder die Karte *Elsa workflows* im Studio) fügt das Paket der API hinzu; `--elsa-studio` (Karte *Workflow-Designer*) fügt das Projekt `MyApp.ElsaStudio` und seine Zeile im App-Host hinzu. Mit den Beispielen benachrichtigt `MyApp.Api/Workflows/ProductApprovedWorkflow.cs` die Produktmanager, wenn ein Produkt genehmigt ist.
