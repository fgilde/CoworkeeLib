# Elsa workflows

`Coworkee.Workflows.Elsa` hosts [Elsa Workflows 3](https://elsa-workflows.github.io/elsa-documentation/) (MIT, 3.9 with .NET 10 builds) inside the API of a Coworkee app. Use it when administrators should build long running processes themselves, beyond the states and approvals declared in code with [Workflows and approvals](workflows.md): "when a product is approved, wait two days, query the open orders and notify sales".

```csharp
[DependsOn(typeof(MyAppDatabaseModule), typeof(CoworkeeWorkflowsElsaModule))]
public sealed class MyAppApiModule : CoworkeeModule, IWebModule { ... }
```

Add it to the API host only: Elsa runs its own background services there. The module depends on `CoworkeeWorkflowsModule`.

## What it sets up

- **Database**: Elsa's workflow definitions and runtime tables live in the app's database (Postgres, SQL Server or SQLite, the same connection as the app) with Elsa's own migrations, which run when the API starts. `Coworkee:Workflows:Elsa:ConnectionString` puts them elsewhere.
- **API**: Elsa's REST API under `/api/elsa`, reached through the BFF like the rest of the API. Only signed-in users of the system tenant with the permission `Workflows.Elsa.Manage` get through (definitions and instances are global: an administrator of another tenant would change or run what all tenants depend on); Elsa's own users and roles are not used. Elsa's endpoints are left out of the app's OpenAPI document and SDKs, and the app's validation errors keep their property names (`Brand.Name`).
- **Code-first workflows**: `services.AddWorkflow<MyWorkflow>()` registers a workflow written in C#.
- **Timers**: Elsa's *Delay*, *Timer*, *Cron* and *Start at* run as jobs of the app's Hangfire, once however many API instances run (see [Timers](#timers)).
- **Switches**: every workflow can be switched off and on, on the page *Automated workflows* and in Elsa Studio; a switched-off workflow stays off after a restart (see [Switching workflows on and off](#switching-workflows-on-and-off)).

## Activities and triggers

| Activity | Category *Coworkee* |
|---|---|
| **Workflow state reached** (trigger) | starts or resumes when an entity's workflow reaches a state, e.g. `Products` reaching `Approved`; outputs the entity id and the user |
| **Entity changed** (trigger) | starts when an entity of a watched type is created, updated or deleted, also rows of watched external sets |
| **Signal received** (trigger) | starts when the app sends a signal (`booking.created`); later in a workflow it waits for the signal, for one entity when *Entity id* is set (see [Signals](#signals)) |
| **Wait for approval** | waits for the decision on the entity's approval and continues with *Approved*, *Rejected* or *Expired* |
| **Run transition** | runs a transition of an entity's workflow as a user; the guards apply |
| **Send command** | sends any command or query of the app through the dispatcher as a user (`RunTransitionCommand`, an own `CreateOrderCommand`, ...), with the user's permissions, validation and unit of work; the result comes back as JSON |
| **Notify** | notifies users and the members of a role, in the app and by mail as each of them chose for the notification type (*Notification type*, default `workflow`) |
| **Query OData** | reads an OData entity set of the app, e.g. `Products` with `$filter=Rate gt 100` |

Elsa's category *Scheduling* adds **Delay** (wait a time span), **Timer** (start or go on every interval), **Cron** (on a cron expression) and **Start at** (at a point in time).

*Run as* is the user an activity acts as; left empty, it is the user whose action started the workflow or the last signal, decision or change that moved it on, as the app authenticated it: every start and resume stamps the instance with user, tenant and impersonator of the authenticated actor (a timer keeps the stamp). The workflow input never sets who an activity acts as, whatever Elsa's execute API is sent. *Run as* takes only active users of the instance's tenant; an instance without one (a timer started it) may run as any active user, which is why designing workflows is for the administrators of the system tenant. When the user who moved the instance was deactivated meanwhile, *Notify* notifies as the system in the instance's tenant (with a warning in the log) and *Run transition* and *Send command* refuse. A workflow a timer started has no user: set *Run as* there.

Entity types whose changes start workflows are opt-in:

```csharp
services.AddCoworkeeElsa(elsa => elsa.Watch<Product>("Products"));
```

`Watch<T>` takes sets another system writes too (a type of the app's own database starts the trigger from its saves only, a watch on it adds nothing): a set watched with [`AddRealtimeWatch<T>`](realtime.md#entity-changes) (the stock items of an ERP, say) starts *Entity changed* with *Created* or *Updated* for each row the watch finds changed, read even while no page follows the set, once however many instances find the change. Rows need a Guid key.

```csharp
services.AddRealtimeWatch<StockItem>(ErpPermissions.StockItems.View, watch => watch.ChangedAt(s => s.UpdatedAtUtc));
services.AddCoworkeeElsa(elsa => elsa.Watch<StockItem>("StockItems"));
```

As triggers, *Workflow state reached* and *Entity changed* start on a transition or change of any tenant, and the workflow runs in that tenant. Later in a workflow they wait for a transition or change of the instance's own tenant only. Waits created before an app updated to this version are moved to their instance's tenant when the API starts (in batches, once whichever instance does it); a wait whose tenant cannot be determined stays as it was and is logged as a warning: it goes on with a transition or change of any tenant until it finishes.

Triggers are fed after the commit through the outbox: workflow transitions and decisions (the domain events of the workflows module) and the changes of watched entities, which are written to the outbox in the same transaction. Nothing is lost when Elsa is busy, and a failing workflow does not roll back the user's change. A wait of *Workflow state reached*, *Entity changed*, *Wait for approval* or *Signal received* goes on only with what happens while it waits: a transition, change, decision or signal that met no wait does not resume waits that begin later (Elsa's bookmark queue would keep it for ten minutes and resume such a wait at once). It stays queued for one minute only for a wait that began before it while the run of that wait had not stored it yet, e.g. a signal the app sends while the workflow that is about to wait for it still runs.

**Query OData** calls the app's own OData endpoint over HTTP with a personal API key of a service user, so that user's permissions apply:

| Setting | |
|---|---|
| `Coworkee:Workflows:Elsa:ApiUrl` | the API's base address, e.g. `https://api.example.com` |
| `Coworkee:Workflows:Elsa:ApiKey` | a personal API key (keep it in user secrets or a vault) |

## Triggers in the designer

A workflow drawn in Elsa Studio starts from the Coworkee triggers like one written in C#; three things decide whether it does:

- **The start**: the first trigger dropped on a flowchart is its start (Studio ticks *Trigger workflow* on the activity's *Common* tab). A trigger without the tick only waits when the workflow reaches it; nothing starts the workflow. In JSON sent to the API this is `"customProperties": { "canStartWorkflow": true }` on the activity.
- **The names**: *Entity type* of *Entity changed* is exactly the name given to `Watch<T>("Products")`, of *Workflow state reached* the name given to `AddCoworkeeWorkflows` (`workflows.Entity<Product>("Products", ...)`), *State* the state's name; upper and lower case count. *Action* left empty means *Created*.
- **The watch**: *Entity changed* starts only for types the app watches with `AddCoworkeeElsa(e => e.Watch<T>(...))`. A type nobody watches never changes for Elsa: publishing such a workflow logs the warning *Entity changed in the workflow ... names the entity type '...', which no AddCoworkeeElsa(e => e.Watch&lt;T&gt;(...)) watches*.

The workflow must be published (the switch on *Automated workflows* on). The page lists its running instances; one that ended with an error shows there too. A workflow saved through the API looks like this (a flowchart with *Entity changed* and *Notify*, inputs as literals):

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

`POST /api/elsa/workflow-definitions` saves it (and publishes it with `"publish": true`), as Studio does.

## Several instances

Elsa takes locks for its migrations, for indexing triggers and for resuming and dispatching instances. Coworkee hands them to the app's [distributed lock](background-jobs.md#only-one-instance-at-a-time) (`IDistributedLock`): a Postgres advisory lock, a SQL Server application lock, on SQLite a file lock in the temp folder, or Redis with `Coworkee:DistributedLock:Provider` = `Redis`. So the locks hold across replicas of the api, and Elsa writes nothing below the app's folder: its own default, a file lock in `App_Data/locks` of the working directory, failed in a container that runs as a non-root user (`/app` is not writable; the .NET images run as `app`), and then Elsa created none of its tables and stored no C# workflow. Elsa's migrations run under that lock once per start of an instance; a second replica waits for the first and finds nothing left to migrate (EF Core takes a migration lock of its own as well). Apps configure nothing for it.

## Timers

*Delay*, *Timer*, *Cron* and *Start at* are Hangfire jobs of the app ([Background jobs](background-jobs.md)), in its shared job storage: a timer is one job, whichever API instance scheduled it, and runs on the instances that process jobs. Every instance schedules all timers again when it starts (that is how Elsa recovers them); under the [distributed lock](background-jobs.md#only-one-instance-at-a-time) a timer whose job still waits is left alone and a one-time timer that already ran for its time is not scheduled again, so restarts and several replicas do not run it twice. Only the job a timer points to runs: a job Hangfire retries after its successor was planned, a job requeued on the dashboard and a job of a timer that was unscheduled meanwhile do nothing (a run that fails is retried by Hangfire like any job). A trigger's timer starts its workflow only while that version is still published; Elsa's requests reach the job whole (input, properties, variables, parent, activity). *Cron* is a recurring Hangfire job; *Timer* plans its next run when it runs (after a pause the first due time after now, no burst of missed runs). The jobs show on the Hangfire dashboard as `ElsaScheduleJob`.

Elsa's clock is the app's `TimeProvider`, so a fake time in tests moves delays and timers too. With SQLite, Hangfire keeps jobs in memory: waiting timers are lost on a restart (development only).

```csharp
public sealed class RemindReviewerWorkflow : WorkflowBase
{
    protected override void Build(IWorkflowBuilder builder) => builder.Root = new Sequence
    {
        Activities =
        {
            new SignalReceived { Signal = new("document.uploaded"), CanStartWorkflow = true },
            new Delay(TimeSpan.FromHours(4)),
            new Notify { Role = new("Reviewer"), Title = new("A document waits for review since four hours") },
        },
    };
}
```

## Signals

Apps start and resume workflows from their own events with `IWorkflowSignals`: a booking was created, a document uploaded, an alert raised. The signal goes through the outbox with the save of the unit of work, like the other triggers, so it is sent only when the change is committed.

```csharp
internal sealed class CreateBookingHandler(AppDbContext db, IWorkflowSignals signals) : IHandler<CreateBookingCommand, Result<Guid>>
{
    public async Task<Result<Guid>> HandleAsync(CreateBookingCommand request, CancellationToken cancellationToken)
    {
        var booking = new Booking { Number = request.Number };
        db.Add(booking);
        await signals.SendAsync("booking.created", "Bookings", booking.Id, new { booking.Number }, cancellationToken);
        return booking.Id;   // the pipeline saves: booking and signal in one transaction
    }
}
```

*Signal received* with the signal's name starts a workflow (as a trigger, by name only) and outputs the entity type, the entity id, the payload as JSON and who sent it. Later in a workflow it waits for signals of the instance's own tenant only (a trigger starts the workflow in the sender's tenant); with *Entity id* set (a variable from the trigger, say) it waits for the signal of that entity only:

```csharp
var bookingId = builder.WithVariable<Guid?>("BookingId", null);
builder.Root = new Sequence
{
    Activities =
    {
        new SignalReceived { Signal = new("booking.created"), SignalEntityId = new(bookingId), CanStartWorkflow = true },
        new SignalReceived { Signal = new("booking.confirmed"), EntityId = new(bookingId) },
        new Notify { Role = new("Operations"), Title = new("A booking was confirmed") },
    },
};
```

Outside a command (a background service, a domain event handler) call `SaveChangesAsync` after `SendAsync`. Domain events become signals with a few lines, those of the app as well as those of other modules (the alerts of Coworkee.Alerts, say):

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

## Switching workflows on and off

*Administration > System > Automated workflows* (`/admin/workflows`, permission `Workflows.Elsa.Manage`, system tenant only) lists every Elsa workflow: name and description, whether it is written in C# or drawn in the designer, its latest version (and the published one when they differ), the instances that run or wait and those that ended with an error, who switched it last and when, a switch and a link into Elsa Studio.

![The page Automated workflows: four workflows, three switched on, with their instances and who switched them last](../assets/screenshots/elsa-workflows-light.webp){ .shot loading=lazy }

A workflow switched off starts no new instances; running ones finish. Switching is Elsa's own *Publish* and *Retract*: the switch on the page retracts the published version or publishes again the version that ran before it was switched off (a newer draft stays a draft; without one, the latest version), and *Publish* and *Retract* in Elsa Studio switch it just the same. A retry of a switch repairs a row a failed attempt left behind. The state is kept in the app's database (`cw.WorkflowSwitches`, audited: the audit log shows who switched what), because Elsa stores C# workflows again at every start and would publish them again; a C# workflow switched off stays off after a restart or deploy, on every instance. The page updates live for everyone who has it open, after every publish and retract, also from Studio. Without the table (the migration is missing) the page shows a warning, switching works until the next restart, and Studio's publish and retract keep working.

![The confirmation before a workflow is switched off, dark](../assets/screenshots/elsa-workflows-switch-off-dark.webp){ .shot loading=lazy }

| API | |
|---|---|
| `GET /api/v1/workflows/elsa/definitions` | the list with the address of Elsa Studio (`GetElsaWorkflowsQuery`) |
| `PUT /api/v1/workflows/elsa/definitions/{definitionId}/enabled` | `{ "enabled": false }` switches it off (`SwitchElsaWorkflowCommand`) |

Both are requests of the dispatcher with `[RequiresPermission(Workflows.Elsa.Manage)]`, so the [assistant and MCP clients](ai.md) can switch workflows too. In the Blazor app `IElsaWorkflowsApi` calls them.

![Three workflows drawn in the designer next to one in C#, one switched off by the administrator, dark (Forest)](../assets/screenshots/elsa-workflows-forest-dark.webp){ .shot loading=lazy }

## Elsa Studio

Elsa Studio, the visual designer, runs as an **app of its own** next to the Blazor app: `Coworkee.Workflows.Elsa.Studio` turns a small ASP.NET project into an Elsa Studio host (Blazor Server). It is not embedded in the Blazor app on purpose: Studio is a complete Blazor application with its own router, layout, MudBlazor providers, Radzen, a diagram library and Monaco, and every user of the app would download it, with or without the permission.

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

The project is `Microsoft.NET.Sdk.Web` with `<RequiresAspNetWebAssets>true</RequiresAspNetWebAssets>` (it has no `.razor` files of its own, the framework scripts have to be asked for) and the package `Coworkee.Workflows.Elsa.Studio`.

- **Sign-in**: the host signs in at the app's auth server like the web app, as an OIDC client of its own (`Coworkee:Bff`, the same settings as the web app, see [Clients and scopes](../security/authentication.md#clients-and-scopes)): same users, same sign-in page, Keycloak included. The tokens stay on the server; the browser only holds a session cookie.
- **Permission**: Studio calls the Elsa API of the api (`Coworkee:Workflows:Elsa:Studio:BackendUrl`, e.g. `https://api.example.com/api/elsa`) server side with the user's access token, so the API decides. Users without `Workflows.Elsa.Manage` or outside the system tenant see a page that says so instead of the designer.
- **Activities**: the palette shows the category *Coworkee* with the activities and triggers above; their inputs and outputs come from the API.
- **Link**: the app's navigation entry *Workflow designer* (System group, for `Workflows.Elsa.Manage` in the system tenant) goes to `/api/v1/workflows/elsa/studio`, which redirects to `Coworkee:Workflows:Elsa:StudioUrl`.

![Elsa Studio: the workflow definitions with their latest and published versions](../assets/screenshots/elsa-studio-definitions-light.webp){ .shot loading=lazy }

![The designer of Elsa Studio, dark: Entity Changed Trigger, Query OData and Notify from the category Coworkee](../assets/screenshots/elsa-studio-designer-dark.webp){ .shot loading=lazy }

### In the Aspire app host

```csharp
app.AddElsaStudio<Projects.MyApp_ElsaStudio>();   // or AddProjects(), which finds *_ElsaStudio
```

`AddElsaStudio` registers the client `{app}-elsastudio` at the auth server (redirect `/signin-oidc`, API scope), gives the host its own session cookie, the address of the first api's Elsa API and sets `Coworkee:Workflows:Elsa:StudioUrl` of the apis to the designer's address. Add it after the api. In a deployment it is a tool like Grafana: `coworkee deploy --without elsastudio` leaves it out, its public address is the parameter `<app>-elsastudio-url` (see [Deployment](../hosting/deployment.md#tools)).

Without a running designer the link answers 404; workflows can still be written in C# (`WorkflowBase`) or sent as JSON to the API. Workflows written in C# show up in the designer and can be changed and published there; the published version stays after a restart, and so does a workflow retracted there. The page *Automated workflows* links each workflow into the designer.

## In a new app

`coworkee new MyApp --workflows --elsa` (or the *Elsa workflows* card in the Studio) adds the package to the API; `--elsa-studio` (card *Workflow designer*) adds the project `MyApp.ElsaStudio` and its line in the app host. With the samples, `MyApp.Api/Workflows/ProductApprovedWorkflow.cs` notifies the product managers when a product is approved, and the API watches products and brands (`Watch<Product>("Products").Watch<Brand>("Brands")`), so *Entity changed* on `Products` or `Brands` starts workflows drawn in the designer.
