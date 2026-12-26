# Workflows and approvals

`Coworkee.Workflows` gives entities a small state machine. You declare states and transitions in code, with guards on every transition and actions when a state is entered or left. Roles or users can approve, with a deadline, a reminder and an escalation. A full history shows who did what, when and why. The module is optional, and you opt in per entity type. For processes that administrators build themselves in a designer, add [Elsa workflows](workflows-elsa.md) on top.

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

Several modules may call `AddCoworkeeWorkflows`. The entity is loaded through the `DbContext`, so tenant filters apply, and an id of another tenant is not found.

## Database

The module adds these tables. Create a migration in the app after adding it.

- `cw.WorkflowItems`, `cw.WorkflowSteps`
- `cw.WorkflowApprovals` (with `RequestedBy`, who ran the transition into the approval), `cw.WorkflowApprovers`
- `cw.WorkflowSwitches` (which [Elsa workflows](workflows-elsa.md#switching-workflows-on-and-off) are switched off)

## States and transitions

- **`Initial`** names the state a new entity starts in. The state is stored in the module's own table, so the entity class does not change. `MirrorTo(p => p.Status)` also writes the state name into a property of the entity, for columns, filters and facets.
- **`Describe(...)`** names the entity in notifications and the inbox. The entity is loaded without navigations; `Include(l => l.Employee)` loads one with it, for the name, guards and actions: `leave.Include(l => l.Employee).Describe(l => $"Vacation of {l.Employee.Name}")`.
- **`Transition(name, from, to)`** declares a move a user can run; `from` may be several states.
- **Guards**: `RequiresPermission`, `RequiresRole` (one of the roles, directly or through a group), `When(entity => ...)` and `When(async context => ...)`. Every guard has to pass, on top of the permission `Workflows.Transition`. `RequiresComment()` makes the comment mandatory.
- **Actions**: `Then(context => ...)` on a transition, `OnEnter` and `OnExit` on a state, `Set(entity => ...)` to change fields, `NotifyRole(role)` to tell the members of a role. Actions get the tracked entity; what they change is saved together with the transition. `context.NotifyAsync(...)` and `context.UsersInRoleAsync(...)` cover the usual cases.

Only the transitions whose guards pass are offered to the user, and the server checks them again when one runs.

In your own command, you run a transition with `WorkflowEngine.LoadAsync(entityType, id, ct)` and `RunAsync(subject, transition, comment, ct)`. `LoadAsync` has an optional parameter `WorkflowAccess`:

- `See` (the default): only users who see the row through its OData set
- `SeeOrDecide`: also the approvers of its open approval
- `System`: no check, for jobs

A command can create a record and run its first transition in one unit of work, because an entity it has just added (not saved yet) is found in the change tracker. The record, the workflow row, its history and the approval are saved together, and a refused transition saves none of them. Further transitions in the same unit of work (`LoadAsync` again, then `RunAsync`) use the workflow row the first one added.

Such a new entity skips the visibility check of its OData set, since the command that added it already decided. Its `Include(...)` references are loaded through the foreign key when the command set only the id (`CategoryId`, not `Category`). Deeper paths and collections stay as the command left them.

```csharp
db.Add(leave);
var subject = await workflows.LoadAsync(LeaveStates.EntityType, leave.Id, ct);
var submitted = await workflows.RunAsync(subject.Value, LeaveStates.Submit, null, ct);
```

## Approvals

A state with `Approval(approved, rejected, ...)` asks for an approval when the workflow enters it:

- **Approvers**: you name them with `Role(...)` (the members at the moment the approval starts), `User(...)` and `UsersFrom(context => ...)`. The last one finds approvers from the entity when the approval starts, for example the manager of the requester, or a fallback role through `context.UsersInRoleAsync`.
    - One decision is enough by default; `All()` waits for every approver. A rejection always decides.
    - `NotByRequester()` keeps the person who ran the transition out of the approvers (four eyes), also when the escalation role joins.
    - A role that a workflow names cannot be renamed or deleted ([renaming roles](../security/permissions.md#renaming-roles-and-moving-their-users)).
- **Deadline**: `DueIn(...)` sets it. `RemindAfter(...)` sends one reminder to whoever has not decided yet. With `EscalateTo(role)`, the members of that role join at the deadline and one of them decides alone. `OnTimeout(state)` lets the approval expire and moves the workflow on instead.
- **From the settings or the entity**: `Options(context => ...)` chooses deadline, reminder and four eyes per entity when the approval starts (and four eyes again at its deadline), e.g. from the app's settings for the entity's group. For a value it leaves null, `DueIn`, `RemindAfter` and `NotByRequester` apply. `EscalateToUsersFrom(context => ...)` finds the users who join at the deadline (an on-call list from the settings), together with `EscalateTo`:

    ```csharp
    booking.State("Awaiting approval").Approval("Approved", "Rejected", approval => approval
        .UsersFrom(context => policies.ApproversAsync(context))
        .Options(async context => await policies.ApprovalOptionsAsync(context))      // new(Deadline: TimeSpan.FromHours(8), FourEyes: true)
        .EscalateToUsersFrom(context => policies.EscalationAsync(context)));
    ```
- Once decided, the workflow moves to the approved or rejected state by itself. Leaving the state through a transition (e.g. *Withdraw*) cancels the open approval.
- **Approval target from the entity**: the approved (and optionally the rejected) state can be chosen when the approval is decided. One submit transition then covers a second step for large amounts:

    ```csharp
    e.Transition("Submit", "Draft", "Review");
    e.State("Review").Approval(ctx => ctx.Entity.Amount > 1000 ? "Finance review" : "Approved", "Rejected",
        a => a.Role("Manager").ApprovedTo("Finance review", "Approved"));
    e.State("Finance review").Approval("Approved", "Rejected", a => a.Role("Finance"));
    ```

    `ApprovedTo(...)`/`RejectedTo(...)` list every state the choice may return, so filters, facets and the designer know every state. Without them the workflow refuses to start, and a decision that chooses an unlisted state fails. The context has the entity, the decision's comment and who decided. History, inbox, domain events and Elsa triggers see the chosen state like a fixed one.

The recurring job `workflow-deadlines` handles the reminders and deadlines (every five minutes; `Coworkee:Workflows:DeadlineCron` changes it). It runs once per active tenant through `TenantJobRunner`, so an error in one tenant is logged and the others go on.

Approvers get notifications when an approval starts, when it is overdue and as a reminder. They are of the notification type `workflow` (*Workflow messages and approvals*, category *Workflows*). Users choose in their notification settings how they get them: in the app (the default), by mail too, or not at all. In code the type is `WorkflowNotifications.Type`.

## History, audit and realtime

Every transition, decision, reminder, escalation and expiry is a line of the history with the user, the time and the comment. State changes and approvals are also written to the [audit log](auditing.md) like changes of any entity. Every change is sent on the realtime topic `workflow:{entityType}:{entityId}` (`WorkflowTopics.Entity`). A user's approvals are sent on the user's own topic, so the inbox updates live.

The [personal data export](../security/privacy.md) has a section `workflows` (the user's steps, decisions and requested approvals). When a user is erased, history and decisions stay, with the placeholder for erased users and without the user's comments. The user is also removed from pending approvals. If an approval then waits for nobody, it is overdue at once: the deadline job moves it to its `OnTimeout` state or lets the `EscalateTo` role join. If it was already escalated, it is cancelled.

## Extending it

Handlers of the domain events `WorkflowTransitioned`, `ApprovalStarted` and `ApprovalDecided` (`IDomainEventHandler<T>`) run after the commit through the outbox, e.g. to send a mail, call another system or start an [Elsa workflow](workflows-elsa.md). The commands are ordinary requests (`RunTransitionCommand`, `DecideApprovalCommand`), so the [AI assistant and MCP clients](ai.md) can use them too, with the user's permissions.

## In the client

```razor
<CoworkeeWorkflow EntityType="Products" EntityId="product.Id" OnChanged="_ => ReloadAsync()" />
```

`CoworkeeWorkflow` shows:

- the state, and a button for every transition the user may run
- the open approval with its approvers and their decisions (*Approve* and *Reject* for the user's own)
- the history as a timeline; `ShowHistory="false"` leaves it out, `CoworkeeWorkflowTimeline` shows it alone

In a data table, `CoworkeeWorkflowColumn` shows the state as a chip and the same actions in a menu. The states of all rows on a page are loaded together (one request per entity type):

```razor
<CoworkeeDataTable T="ProductDto" EntitySet="Products">
    <Columns>
        <PropertyColumn Property="p => p.Name" />
        <CoworkeeWorkflowColumn T="ProductDto" EntityType="Products" Title="@L["Approval"]" />
    </Columns>
</CoworkeeDataTable>
```

`CoworkeeWorkflowColumn` behaves like a property column. You can sort and group by it (the group keys come from the loaded states), and its filter lists the states of the workflow with their counts plus *Awaiting my approval*. After a transition it reloads the table, so filters and counts are up to date (`ReloadOnChange="false"` turns that off). The id of a row is its `Id` property; `EntityId="row => row.Key"` picks another one. For a `TemplateColumn` of your own, use `CoworkeeWorkflowActions`.

### Filter, sort and facet by state

Every OData set whose entity type has a workflow gets two virtual properties. They are not columns of the entity and never part of the response, but you can use them in `$filter` and `$orderby`, and the database evaluates them:

| Property | |
|---|---|
| `WorkflowState` | the state; a subquery on `cw.WorkflowItems` (rows without an item are in the initial state), or the mirrored column with `MirrorTo` |
| `WorkflowAwaitsMe` | `true` when an open approval waits for the decision of the current user |

```http
GET /odata/Products?$filter=WorkflowState eq 'In review'&$orderby=WorkflowState,Name
GET /odata/Products?$filter=WorkflowAwaitsMe eq true
```

The subquery runs through the query filters of the app's `DbContext`, so a state of another tenant never matches. With facets on, the response contains the facet `WorkflowState`: every state the workflow names (initial state, declared states, the ends of transitions and approvals) with its count, then *Awaiting my approval*. `WithColor` gives a state a CSS color for swatches:

```csharp
product.State("Approved").WithColor("var(--mud-palette-success)");
```

Both properties need `Workflows.View`. Without it, a query that names them is refused (403) and the facet is left out. If an entity type has several workflows, the one whose entity type is named like the set is used.

!!! note "Client entities"
    Rows mirrored into the browser (client entities) are queried locally, where `WorkflowState` does not exist. For such sets, mirror the state into a string property (`MirrorTo(o => o.ApprovalState)`), give it a facet with `[ProvideFacet]` and name it in the column: `<CoworkeeWorkflowColumn ... MirrorProperty="ApprovalState" />`. The column then filters, sorts and groups on the property, in the browser and on the server alike. A mirrored workflow has no `WorkflowState` facet (the property's own facet replaces it); `$filter=WorkflowState ...` still works and reads the mirrored column.

Transitions that need a comment, and every rejection, ask for it in a small dialog. The page **Approvals** (`/workflows/approvals`) lists everything that waits for the user's decision, oldest first, with the deadline. Users with `Workflows.View` find it in the navigation. State and transition names go through the localizer, so add them to the app's texts.

## Permissions

| Permission | |
|---|---|
| `Workflows.View` | see states, histories and your own approvals inbox; decide approvals you are an approver of |
| `Workflows.Transition` | run transitions at all; each transition may ask for more |

In addition, users only get the workflow of a row if they see the row the way its [OData set](../web/odata.md) shows it. That includes the set's permission, the tenant, soft delete and every `IODataEntityFilter<T>` row filter. Everyone else gets 404 on the state, the history, the comments, transitions and the realtime topic, as if the row did not exist.

There is one exception: the approvers of the row's open approval see its state and history and can decide, even if they do not see the row in its list, because they have to see what they decide. They cannot run transitions this way, and the exception ends once the approval is decided. The approvals inbox always shows a user's own open approvals.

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

`coworkee new MyApp --workflows` (or the *Workflows and approvals* card in the Studio) adds the module. With the samples, products get a short version of the workflow above: product managers submit, and an administrator approves within three days. The products table has an *Approval* column to filter, sort and group by.

You can also declare workflows in an [app spec](../getting-started/cli.md#workflows). With `workflow` on an entity, the CLI writes the declaration, registers it and adds the state column to the list. This works for a new app (`coworkee new --spec`) and for an existing one (`coworkee add --spec`, `coworkee entity add`). In Coworkee Studio you edit it on the *Entities* page. The processes of every [starter spec](../getting-started/gallery.md) are declared this way.
