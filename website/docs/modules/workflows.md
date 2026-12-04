# Workflows and approvals

`Coworkee.Workflows` gives entities a small state machine: states and transitions declared in code, guards on every transition, actions when a state is entered or left, approvals by roles or users with a deadline, a reminder and an escalation, and a full history of who did what, when and why. It is optional and opt-in per entity type. For processes that administrators build themselves in a designer, add [Elsa workflows](workflows-elsa.md) on top.

```csharp
[DependsOn(typeof(CoworkeeWorkflowsModule))]
public sealed class MyAppCatalogModule : CoworkeeModule
{
    public override void ConfigureServices(ModuleServiceContext context) =>
        context.Services.AddCoworkeeWorkflows(workflows => workflows.Entity<Product>("Products", product =>
        {
            product.Initial("Draft").Describe(p => p.Name).Link(id => $"/catalog/products?id={id}").MirrorTo(p => p.Status);
            product.Transition("Submit", "Draft", "In review").RequiresPermission(CatalogPermissions.Products.Edit).When(p => p.Rate > 0);
            product.Transition("Withdraw", "In review", "Draft").RequiresPermission(CatalogPermissions.Products.Edit);
            product.Transition("Reopen", ["Approved", "Rejected"], "Draft").RequiresRole("Product Manager").RequiresComment();
            product.State("In review").Approval("Approved", "Rejected", approval => approval
                .Role("Manager").All()
                .DueIn(TimeSpan.FromDays(3))
                .RemindAfter(TimeSpan.FromDays(1))
                .EscalateTo("Administrator"));
            product.State("Approved").Set(p => p.ReleasedAt = DateTimeOffset.UtcNow).NotifyRole("Sales");
        }));
}
```

`AddCoworkeeWorkflows` may be called by several modules. The entity is loaded through the `DbContext`, so tenant filters apply; an id of another tenant is simply not found.

## Database

The module adds the tables `cw.WorkflowItems`, `cw.WorkflowSteps`, `cw.WorkflowApprovals` (with `RequestedBy`, who ran the transition into the approval), `cw.WorkflowApprovers` and `cw.WorkflowSwitches` (which [Elsa workflows](workflows-elsa.md#switching-workflows-on-and-off) are switched off); create a migration in the app after adding it.

## States and transitions

- **`Initial`** names the state a new entity starts in. The state lives in the module's own table, so the entity class does not change. `MirrorTo(p => p.Status)` writes the state name into a property of the entity as well, for columns, filters and facets.
- **`Describe(...)`** names the entity in notifications and the inbox. The entity is loaded without navigations; `Include(l => l.Employee)` loads one with it, for the title, guards and actions: `leave.Include(l => l.Employee).Describe(l => $"Vacation of {l.Employee.Name}")`.
- **`Transition(name, from, to)`** declares a move a user can run; `from` may be several states.
- **Guards**: `RequiresPermission`, `RequiresRole` (one of the roles, directly or through a group), `When(entity => ...)` and `When(async context => ...)`. Every guard has to pass, on top of the permission `Workflows.Transition`. `RequiresComment()` makes the comment mandatory.
- **Actions**: `Then(context => ...)` on a transition, `OnEnter` and `OnExit` on a state, `Set(entity => ...)` to change fields, `NotifyRole(role)` to tell the members of a role. Actions get the tracked entity; what they change is saved together with the transition. `context.NotifyAsync(...)` and `context.UsersInRoleAsync(...)` cover the usual cases.

Only the transitions whose guards pass are offered to the user, and the server checks them again when one runs.

From your own command, `WorkflowEngine.LoadAsync(entityType, id, ct)` and `RunAsync(subject, transition, comment, ct)` run a transition. `LoadAsync` takes an optional `WorkflowAccess`: `See` (the default: only users who see the row through its OData set), `SeeOrDecide` (also the approvers of its open approval) or `System` (no check, for jobs). An entity the command has just added (not saved yet) is found in the change tracker, so a command can create a record and run its first transition in one unit of work: the record, the workflow row, its history and the approval are saved together, and a refused transition saves none of them. Further transitions in the same unit of work (`LoadAsync` again, then `RunAsync`) take the workflow row the first one added. Such a new entity skips the visibility check of its OData set, since the command that added it already decided. Its `Include(...)` references are loaded through the foreign key when the command set only the id (`CategoryId`, not `Category`); deeper paths and collections stay as the command left them.

```csharp
db.Add(leave);
var subject = await workflows.LoadAsync(LeaveStates.EntityType, leave.Id, ct);
var submitted = await workflows.RunAsync(subject.Value, LeaveStates.Submit, null, ct);
```

## Approvals

A state with `Approval(approved, rejected, ...)` asks for an approval when the workflow enters it:

- **Approvers**: `Role(...)` (the members at the moment the approval starts) `User(...)` and `UsersFrom(context => ...)`, which finds approvers from the entity when the approval starts (for example the manager of the requester, or a fallback role through `context.UsersInRoleAsync`). One decision is enough by default; `All()` waits for every approver. A rejection always decides. `NotByRequester()` keeps the person who ran the transition out of the approvers (four eyes), also when the escalation role joins. A role a workflow names keeps its name: renaming or deleting it is refused ([renaming roles](../security/permissions.md#renaming-roles-and-moving-their-users)).
- **Deadline**: `DueIn(...)` with `RemindAfter(...)` (one reminder to whoever has not decided yet) and `EscalateTo(role)`: at the deadline the members of that role join and one of them decides alone. `OnTimeout(state)` lets the approval expire and moves the workflow on instead.
- **From the settings or the entity**: `Options(context => ...)` chooses deadline, reminder and four eyes per entity when the approval starts (and four eyes again at its deadline), e.g. from the app's settings for the entity's group; a value it leaves null falls back to `DueIn`, `RemindAfter` and `NotByRequester`. `EscalateToUsersFrom(context => ...)` finds the users who join at the deadline (an on-call list from the settings), together with `EscalateTo`:

    ```csharp
    booking.State("Awaiting approval").Approval("Approved", "Rejected", approval => approval
        .UsersFrom(context => policies.ApproversAsync(context))
        .Options(async context => await policies.ApprovalOptionsAsync(context))      // new(Deadline: TimeSpan.FromHours(8), FourEyes: true)
        .EscalateToUsersFrom(context => policies.EscalationAsync(context)));
    ```
- Once decided, the workflow moves to the approved or rejected state by itself. Leaving the state through a transition (e.g. *Withdraw*) cancels the open approval.
- **Approval target from the entity**: the approved (and optionally rejected) state is chosen when the approval is decided, so one submit transition covers a second step for large amounts:

    ```csharp
    e.Transition("Submit", "Draft", "Review");
    e.State("Review").Approval(ctx => ctx.Entity.Amount > 1000 ? "Finance review" : "Approved", "Rejected",
        a => a.Role("Manager").ApprovedTo("Finance review", "Approved"));
    e.State("Finance review").Approval("Approved", "Rejected", a => a.Role("Finance"));
    ```

    `ApprovedTo(...)`/`RejectedTo(...)` list every state the choice may return; the workflow refuses to start without them (so filters, facets and the designer know every state), and a decision that chooses an unlisted state fails. The context has the entity, the decision's comment and who decided. History, inbox, domain events and Elsa triggers see the chosen state like a fixed one.

The reminders and deadlines are handled by the recurring job `workflow-deadlines` (every five minutes; `Coworkee:Workflows:DeadlineCron` changes it). It runs once per active tenant through `TenantJobRunner`, so an error in one tenant is logged and the others go on. Approvers get notifications when an approval starts, when it is overdue and as a reminder. They are of the notification type `workflow` (*Workflow messages and approvals*, category *Workflows*), which every user sets on the notification settings: in the app (the default), by mail too, or off. `WorkflowNotifications.Type` names it in code.

## History, audit and realtime

Every transition, decision, reminder, escalation and expiry is a line of the history with the user, the time and the comment. State changes and approvals also land in the [audit log](auditing.md) like changes of any entity. Every change is sent on the realtime topic `workflow:{entityType}:{entityId}` (`WorkflowTopics.Entity`); the approvals of a user reach their own topic, so the inbox follows along.

The [personal data export](../security/privacy.md) has a section `workflows` (the user's steps, decisions and requested approvals). Erasing the user keeps history and decisions with the erased-user placeholder and without his comments; he leaves pending approvals, and one that then waits for nobody is overdue at once: the deadline job moves it to its `OnTimeout` state or lets the `EscalateTo` role join; one already escalated is cancelled.

## Extending it

Handlers of the domain events `WorkflowTransitioned`, `ApprovalStarted` and `ApprovalDecided` (`IDomainEventHandler<T>`) run after the commit through the outbox, e.g. to send a mail, call another system or start an [Elsa workflow](workflows-elsa.md). The commands are ordinary requests (`RunTransitionCommand`, `DecideApprovalCommand`), so the [AI assistant and MCP clients](ai.md) can use them too, with the user's permissions.

## In the client

```razor
<CoworkeeWorkflow EntityType="Products" EntityId="product.Id" OnChanged="_ => ReloadAsync()" />
```

`CoworkeeWorkflow` shows the state, a button for every transition the user may run, the open approval with its approvers and their decisions (*Approve* and *Reject* for the user's own), and the history as a timeline; `ShowHistory="false"` leaves the timeline out, `CoworkeeWorkflowTimeline` shows it alone. In a data table, `CoworkeeWorkflowColumn` shows the state as a chip and the same actions in a menu; the rows of a page ask for their states together (one request per entity type):

```razor
<CoworkeeDataTable T="ProductDto" EntitySet="Products">
    <Columns>
        <PropertyColumn Property="p => p.Name" />
        <CoworkeeWorkflowColumn T="ProductDto" EntityType="Products" Title="@L["Approval"]" />
    </Columns>
</CoworkeeDataTable>
```

`CoworkeeWorkflowColumn` behaves like a property column: its filter lists the states of the workflow with their counts plus *Awaiting my approval*, it sorts, and it groups (the group keys come from the loaded states). After a transition it reloads the table, so filters and counts follow (`ReloadOnChange="false"` turns that off). The id of a row is its `Id` property; `EntityId="row => row.Key"` picks another one. `CoworkeeWorkflowActions` stays for a `TemplateColumn` of your own.

### Filter, sort and facet by state

Every OData set whose entity type has a workflow gets two virtual properties. They are no columns of the entity and never part of the response, but `$filter` and `$orderby` know them and the database evaluates them:

| Property | |
|---|---|
| `WorkflowState` | the state; a subquery on `cw.WorkflowItems` (rows without an item are in the initial state), or the mirrored column with `MirrorTo` |
| `WorkflowAwaitsMe` | `true` when an open approval waits for the decision of the current user |

```http
GET /odata/Products?$filter=WorkflowState eq 'In review'&$orderby=WorkflowState,Name
GET /odata/Products?$filter=WorkflowAwaitsMe eq true
```

The subquery runs through the query filters of the app's `DbContext`, so a state of another tenant never matches. With facets on, the response carries the facet `WorkflowState`: every state the workflow names (initial state, declared states, the ends of transitions and approvals) with its count, then *Awaiting my approval*. `WithColor` gives a state a CSS color for swatches:

```csharp
product.State("Approved").WithColor("var(--mud-palette-success)");
```

Both properties need `Workflows.View`; without it a query that names them is refused (403) and the facet is left out. An entity type with several workflows uses the one whose entity type is named like the set.

!!! note "Client entities"
    Rows mirrored into the browser (client entities) are queried locally, where `WorkflowState` does not exist. For such sets mirror the state into a string property (`MirrorTo(o => o.ApprovalState)`), give it a facet with `[ProvideFacet]` and name it in the column: `<CoworkeeWorkflowColumn ... MirrorProperty="ApprovalState" />`. The column then filters, sorts and groups on the property, in the browser and on the server alike. A mirrored workflow has no `WorkflowState` facet (the property's own facet replaces it); `$filter=WorkflowState ...` still works and reads the mirrored column.

A transition that needs a comment and every rejection ask for it in a small dialog. The page **Approvals** (`/workflows/approvals`) lists everything that waits for the user's decision, oldest first, with the deadline; it appears in the navigation for users with `Workflows.View`. State and transition names go through the localizer, so add them to the app's texts.

## Permissions

| Permission | |
|---|---|
| `Workflows.View` | see states, histories and the own approvals inbox; decide approvals the user is an approver of |
| `Workflows.Transition` | run transitions at all; each transition may ask for more |

On top of that, the workflow of a row is only there for users who see the row the way its [OData set](../web/odata.md) shows it: the set's permission, the tenant, soft delete and every `IODataEntityFilter<T>` row filter. Everyone else gets 404 on the state, the history, the comments, transitions and the realtime topic, as if the row did not exist. One exception: the approvers of the row's open approval see its state and history and decide, even without seeing the row in its list, because they have to see what they decide; they cannot run transitions through it, and once the approval is decided the exception ends. The approvals inbox always shows a user's own open approvals.

## Limits

| | |
|---|---|
| Names | entity type, state and transition 100 characters |
| Comment | 2,000 characters, of a transition and of a decision |
| States in one request | 200 ids |

## Endpoints

| Endpoint | |
|---|---|
| `GET /api/v1/workflows/{entityType}/{entityId}` | state, the transitions the user may run, the open approval and the history |
| `POST /api/v1/workflows/{entityType}/states` | states of up to 200 rows `{ "ids": [...] }` in one request, without history; rows the user cannot see are left out |
| `POST /api/v1/workflows/{entityType}/{entityId}/{transition}` | run a transition with `{ "comment" }` |
| `GET /api/v1/workflows/approvals` | the open approvals waiting for the user |
| `POST /api/v1/workflows/approvals/{id}` | decide with `{ "approve": true, "comment" }` |

## In a new app

`coworkee new MyApp --workflows` (or the *Workflows and approvals* card in the Studio) adds the module. With the samples, products get the workflow above in short: product managers submit, an administrator approves within three days, and the products table has an *Approval* column to filter, sort and group by.

An [app spec](../getting-started/cli.md#workflows) declares workflows too: `workflow` on an entity makes the CLI write its declaration, register it and add the state column to the list, for a new app (`coworkee new --spec`) and for an existing one (`coworkee add --spec`, `coworkee entity add`). Coworkee Studio edits it on the *Entities* page, and every [starter spec](../getting-started/gallery.md) brings its processes this way.
