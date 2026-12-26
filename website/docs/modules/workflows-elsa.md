# Elsa workflows

`Coworkee.Workflows.Elsa` hosts [Elsa Workflows 3](https://elsa-workflows.github.io/elsa-documentation/) (MIT, 3.9 with .NET 10 builds) inside the API of a Coworkee app. Use it when administrators should build long-running processes themselves, beyond the states and approvals you declare in code with [Workflows and approvals](workflows.md). An example: "when a product is approved, wait two days, query the open orders and notify sales".

```csharp
[DependsOn(typeof(MyAppDatabaseModule), typeof(CoworkeeWorkflowsElsaModule))]
public sealed class MyAppApiModule : CoworkeeModule, IWebModule { ... }
```

Add it to the API host only: Elsa runs its own background services there. The module depends on `CoworkeeWorkflowsModule`.

## What it sets up

- **Database**: Elsa's workflow definitions and runtime tables are in the app's database (Postgres, SQL Server or SQLite, the same connection as the app). Elsa's own migrations create them when the API starts. With `Coworkee:Workflows:Elsa:ConnectionString` you use another database.
- **API**: Elsa's REST API is under `/api/elsa`, reached through the BFF like the rest of the API.
    - Only signed-in users of the system tenant with the permission `Workflows.Elsa.Manage` have access. Definitions and instances are global, so an administrator of another tenant would change or run what all tenants depend on. Elsa's own users and roles are not used.
    - Elsa's endpoints are left out of the app's OpenAPI document and SDKs, and the app's validation errors keep their property names (`Brand.Name`).
- **Code-first workflows**: `services.AddWorkflow<MyWorkflow>()` registers a workflow written in C#.
- **Timers**: Elsa's *Delay*, *Timer*, *Cron* and *Start at* run as jobs of the app's Hangfire. Each runs once, however many API instances there are (see [Timers](#timers)).
- **Switches**: you can switch every workflow off and on, on the page *Automated workflows* and in Elsa Studio. A workflow that is switched off stays off after a restart (see [Switching workflows on and off](#switching-workflows-on-and-off)).

## Activities and triggers

| Activity | Category *Coworkee* |
|---|---|
| **Workflow state reached** (trigger) | starts or resumes when an entity's workflow reaches a state, e.g. `Products` reaching `Approved`; outputs the entity id and the user |
| **Entity changed** (trigger) | starts when an entity of a watched type is created, updated or deleted, also rows of watched external sets |
| **Signal received** (trigger) | starts when the app sends a signal (`booking.created`); later in a workflow it waits for the signal, for one entity when *Entity id* is set (see [Signals](#signals)) |
| **Wait for approval** | waits for the decision on the entity's approval and continues with *Approved*, *Rejected* or *Expired* |
| **Run transition** | runs a transition of an entity's workflow as a user; the guards apply |
| **Send command** | sends any command or query of the app through the dispatcher as a user (`RunTransitionCommand`, your own `CreateOrderCommand`, ...), with the user's permissions, validation and unit of work; the result comes back as JSON |
| **Notify** | notifies users and the members of a role, in the app and by mail, as each of them chose for the notification type (*Notification type*, default `workflow`) |
| **Query OData** | reads an OData entity set of the app, e.g. `Products` with `$filter=Rate gt 100` |

Elsa's category *Scheduling* adds **Delay** (wait a time span), **Timer** (start or go on every interval), **Cron** (on a cron expression) and **Start at** (at a point in time).

*Run as* is the user an activity acts as. If you leave it empty, it is the user whose action started the workflow, or whose signal, decision or change last moved it on. Every start and resume records the user, tenant and impersonator on the instance, as the app authenticated them (a timer keeps the recorded values). The workflow input never sets who an activity acts as, whatever is sent to Elsa's execute API.

- *Run as* only accepts active users of the instance's tenant. An instance without a tenant (a timer started it) may run as any active user, which is why only the administrators of the system tenant design workflows.
- If the user who moved the instance has been deactivated in the meantime, *Notify* notifies as the system in the instance's tenant (with a warning in the log), and *Run transition* and *Send command* refuse.
- A workflow started by a timer has no user: set *Run as* there.

You opt in the entity types whose changes start workflows:

```csharp
services.AddCoworkeeElsa(elsa => elsa.Watch<Product>("Products"));
```

You can also use `Watch<T>` for sets that another system writes, for example the stock items of an ERP. Watch the set with [`AddRealtimeWatch<T>`](realtime.md#entity-changes) as well. *Entity changed* then starts with *Created* or *Updated* for each row the watch finds changed. The set is read even while no page follows it, and the trigger starts once, however many instances find the change. Rows need a Guid key. For a type of the app's own database, the trigger starts from the app's saves only, and a realtime watch on it adds nothing.

```csharp
services.AddRealtimeWatch<StockItem>(ErpPermissions.StockItems.View, watch => watch.ChangedAt(s => s.UpdatedAtUtc));
services.AddCoworkeeElsa(elsa => elsa.Watch<StockItem>("StockItems"));
```

As triggers, *Workflow state reached* and *Entity changed* start on a transition or change of any tenant, and the workflow runs in that tenant. Later in a workflow they wait for a transition or change of the instance's own tenant only.

Waits created before an app updated to this version are moved to their instance's tenant when the API starts (in batches, each wait once, however many instances start). If the tenant of a wait cannot be determined, the wait stays as it was and a warning is logged: it goes on with a transition or change of any tenant until it finishes.

Triggers are fed after the commit through the outbox. They react to workflow transitions and decisions (the domain events of the workflows module) and to changes of watched entities, which are written to the outbox in the same transaction. Nothing is lost when Elsa is busy, and a failing workflow does not roll back the user's change.

A wait of *Workflow state reached*, *Entity changed*, *Wait for approval* or *Signal received* goes on only with what happens while it waits. A transition, change, decision or signal that no workflow was waiting for does not resume waits that begin later. (Elsa's bookmark queue would keep it for ten minutes and resume such a wait at once.) It stays queued for one minute only, for a wait that had already begun but was not stored yet. This happens, for example, when the app sends a signal while the workflow that is about to wait for it is still running.

**Query OData** calls the app's own OData endpoint over HTTP with a personal API key of a service user, so that user's permissions apply:

| Setting | |
|---|---|
| `Coworkee:Workflows:Elsa:ApiUrl` | the API's base address, e.g. `https://api.example.com` |
| `Coworkee:Workflows:Elsa:ApiKey` | a personal API key (keep it in user secrets or a vault) |

## Triggers in the designer

A workflow drawn in Elsa Studio starts from the Coworkee triggers like one written in C#. Three things decide whether it starts:

- **The start**: the first trigger dropped on a flowchart is its start (Studio ticks *Trigger workflow* on the activity's *Common* tab). A trigger without the tick does not start the workflow; it only waits when the workflow reaches it. In JSON sent to the API this is `"customProperties": { "canStartWorkflow": true }` on the activity.
- **The names**: upper and lower case count.
    - *Entity type* of *Entity changed* is exactly the name given to `Watch<T>("Products")`.
    - *Entity type* of *Workflow state reached* is the name given to `AddCoworkeeWorkflows` (`workflows.Entity<Product>("Products", ...)`), and *State* is the state's name.
    - *Action* left empty means *Created*.
- **The watch**: *Entity changed* starts only for types the app watches with `AddCoworkeeElsa(e => e.Watch<T>(...))`. For any other type, Elsa never gets a change. Publishing such a workflow logs the warning *Entity changed in the workflow ... names the entity type '...', which no AddCoworkeeElsa(e => e.Watch&lt;T&gt;(...)) watches*.

The workflow must be published (its switch on *Automated workflows* is on). That page also shows its running instances and those that ended with an error. A workflow saved through the API looks like this (a flowchart with *Entity changed* and *Notify*, inputs as literals):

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

Elsa uses locks for its migrations, for indexing triggers and for resuming and dispatching instances. Coworkee uses the app's [distributed lock](background-jobs.md#only-one-instance-at-a-time) (`IDistributedLock`) for them, so they hold across all replicas of the API:

- Postgres: an advisory lock
- SQL Server: an application lock
- SQLite: a file lock in the temp folder
- Redis, with `Coworkee:DistributedLock:Provider` = `Redis`

You do not have to configure anything for this. Elsa also writes nothing below the app's folder. Its own default is a file lock in `App_Data/locks` of the working directory. That failed in a container that runs as a non-root user (`/app` is not writable; the .NET images run as `app`), and then Elsa created none of its tables and stored no C# workflow.

Elsa's migrations run under that lock once per start of an instance. A second replica waits for the first and finds nothing left to migrate (EF Core takes a migration lock of its own as well).

## Timers

*Delay*, *Timer*, *Cron* and *Start at* are Hangfire jobs of the app ([Background jobs](background-jobs.md)), in its shared job storage. A timer is one job, whichever API instance scheduled it, and runs on the instances that process jobs. The Hangfire dashboard shows the jobs as `ElsaScheduleJob`. *Cron* is a recurring Hangfire job. *Timer* plans its next run when it runs; after a pause this is the first due time after now, so missed runs are not made up for.

Restarts and several replicas do not run a timer twice. Every instance schedules all timers again when it starts (that is how Elsa recovers them), under the [distributed lock](background-jobs.md#only-one-instance-at-a-time). A timer whose job still waits is left alone, and a one-time timer that already ran for its time is not scheduled again.

Only the job a timer points to runs. These jobs do nothing:

- a job Hangfire retries after its successor was planned
- a job requeued on the dashboard
- a job of a timer that was unscheduled in the meantime

A run that fails is retried by Hangfire like any job. A trigger's timer starts its workflow only while that version is still published. The job gets Elsa's requests complete (input, properties, variables, parent, activity).

Elsa uses the app's `TimeProvider` as its clock, so a fake time in tests moves delays and timers too. With SQLite, Hangfire keeps jobs in memory, and waiting timers are lost on a restart (development only).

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

Apps start and resume workflows from their own events with `IWorkflowSignals`, for example when a booking was created, a document uploaded or an alert raised. The signal goes through the outbox with the save of the unit of work, like the other triggers, so it is sent only when the change is committed.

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

As a trigger, *Signal received* starts a workflow by the signal's name only. It outputs the entity type, the entity id, the payload as JSON and who sent it. The workflow starts in the sender's tenant. Later in a workflow, *Signal received* waits for signals of the instance's own tenant only. If *Entity id* is set (to a variable from the trigger, for example), it waits for the signal of that entity only:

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

Outside a command (in a background service or a domain event handler), call `SaveChangesAsync` after `SendAsync`. With a few lines you turn domain events into signals, both those of the app and those of other modules (for example the alerts of Coworkee.Alerts):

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

*Administration > System > Automated workflows* (`/cw/admin/workflows`, permission `Workflows.Elsa.Manage`, system tenant only) lists every Elsa workflow. For each one it shows:

- name and description, and whether it is written in C# or drawn in the designer
- its latest version (and the published one when they differ)
- the instances that run or wait and those that ended with an error
- who switched it last and when
- a switch and a link into Elsa Studio

![The page Automated workflows: four workflows, three switched on, with their instances and who switched them last](../assets/screenshots/elsa-workflows-light.webp){ .shot loading=lazy }

A workflow that is switched off starts no new instances; running ones finish. The switch does the same as Elsa's own *Publish* and *Retract*, and *Publish* and *Retract* in Elsa Studio also switch the workflow:

- Switching off retracts the published version.
- Switching on publishes the version that ran before again. A newer draft stays a draft. If there is no such version, the latest one is published.
- If an attempt failed and left a row behind, switching again repairs it.

The state is stored in the app's database (`cw.WorkflowSwitches`) and audited, so the audit log shows who switched what. This is necessary because Elsa stores C# workflows again at every start and would publish them again. A C# workflow you switched off therefore stays off after a restart or deploy, on every instance.

The page updates live for everyone who has it open, after every publish and retract, also from Studio. Without the table (the migration is missing) the page shows a warning, and switching only works until the next restart. Studio's publish and retract keep working.

![The confirmation before a workflow is switched off, dark](../assets/screenshots/elsa-workflows-switch-off-dark.webp){ .shot loading=lazy }

| API | |
|---|---|
| `GET /api/v1/workflows/elsa/definitions` | the list with the address of Elsa Studio (`GetElsaWorkflowsQuery`) |
| `PUT /api/v1/workflows/elsa/definitions/{definitionId}/enabled` | `{ "enabled": false }` switches it off (`SwitchElsaWorkflowCommand`) |

Both are requests of the dispatcher with `[RequiresPermission(Workflows.Elsa.Manage)]`, so the [assistant and MCP clients](ai.md) can switch workflows too. In the Blazor app you call them with `IElsaWorkflowsApi`.

![Three workflows drawn in the designer next to one in C#, one switched off by the administrator, dark (Forest)](../assets/screenshots/elsa-workflows-forest-dark.webp){ .shot loading=lazy }

## Elsa Studio

Elsa Studio, the visual designer, runs as an **app of its own** next to the Blazor app: `Coworkee.Workflows.Elsa.Studio` turns a small ASP.NET project into an Elsa Studio host (Blazor Server). It is deliberately not embedded in the Blazor app. Studio is a complete Blazor application with its own router, layout, MudBlazor providers, Radzen, a diagram library and Monaco, and every user of the app would download it, with or without the permission.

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

The project uses `Microsoft.NET.Sdk.Web` with `<RequiresAspNetWebAssets>true</RequiresAspNetWebAssets>` and the package `Coworkee.Workflows.Elsa.Studio`. The property is needed because the project has no `.razor` files of its own, so it has to ask for the framework scripts.

- **Sign-in**: the host signs in at the app's auth server like the web app, as an OIDC client of its own (`Coworkee:Bff`, the same settings as the web app, see [Clients and scopes](../security/authentication.md#clients-and-scopes)). Users and sign-in page are the same, Keycloak included. The tokens stay on the server; the browser only holds a session cookie.
- **Permission**: Studio calls the Elsa API of the app's API (`Coworkee:Workflows:Elsa:Studio:BackendUrl`, e.g. `https://api.example.com/api/elsa`) on the server side with the user's access token, so the API decides. Users without `Workflows.Elsa.Manage` or outside the system tenant see a page that says so instead of the designer.
- **Activities**: the palette shows the category *Coworkee* with the activities and triggers above; their inputs and outputs come from the API.
- **Link**: the app's navigation entry *Workflow designer* (System group, for `Workflows.Elsa.Manage` in the system tenant) goes to `/api/v1/workflows/elsa/studio`, which redirects to `Coworkee:Workflows:Elsa:StudioUrl`.

![Elsa Studio: the workflow definitions with their latest and published versions](../assets/screenshots/elsa-studio-definitions-light.webp){ .shot loading=lazy }

![The designer of Elsa Studio, dark: Entity Changed Trigger, Query OData and Notify from the category Coworkee](../assets/screenshots/elsa-studio-designer-dark.webp){ .shot loading=lazy }

### In the Aspire app host

```csharp
app.AddElsaStudio<Projects.MyApp_ElsaStudio>();   // or AddProjects(), which finds *_ElsaStudio
```

`AddElsaStudio` does the following. Call it after adding the API.

- It registers the client `{app}-elsastudio` at the auth server (redirect `/signin-oidc`, API scope).
- It gives the host its own session cookie and the address of the first API's Elsa API.
- It sets `Coworkee:Workflows:Elsa:StudioUrl` of the APIs to the designer's address.

In a deployment, the designer is a tool like Grafana: `coworkee deploy --without elsastudio` leaves it out, and its public address is the parameter `<app>-elsastudio-url` (see [Deployment](../hosting/deployment.md#tools)).

Without a running designer the link answers 404. You can still write workflows in C# (`WorkflowBase`) or send them as JSON to the API. Workflows written in C# show up in the designer, where you can change and publish them. The published version stays after a restart, and a workflow you retracted there stays retracted. The page *Automated workflows* links each workflow into the designer.

## In a new app

`coworkee new MyApp --workflows --elsa` (or the *Elsa workflows* card in the Studio) adds the package to the API. `--elsa-studio` (card *Workflow designer*) adds the project `MyApp.ElsaStudio` and its line in the app host.

With the samples, `MyApp.Api/Workflows/ProductApprovedWorkflow.cs` notifies the product managers when a product is approved. The API also watches products and brands (`Watch<Product>("Products").Watch<Brand>("Brands")`), so *Entity changed* on `Products` or `Brands` starts workflows drawn in the designer.
