---
title: "Building a .NET app on an existing database"
description: "How a Coworkee app works on a database it does not own: an external DbContext, OData sets with permissions down to fields and rows, keyed reads, local copies in the browser, realtime watches, alerts and webhooks on external rows, and migrations for the app's own database only."
---

# Building on an existing database

Many apps do not start on a green field. The data already lives in a database another system owns: an ERP, a warehouse system, an operations database that has grown for twenty years. The schema belongs to another team, other programs write to it all day, and nobody will add your tables or run your migrations there.

A Coworkee app can sit on top of such a database. It keeps a small database of its own for what the framework needs (users, roles, groups, settings, audit, alerts, webhooks), and reads the other database, and writes to it where it is allowed to, through a plain EF Core context. The pages, OData sets, permissions, local copies and live updates work on the external rows as on the app's own.

This page goes through the pattern step by step with an inventory database as the example. The reference is a freight app built on a twenty-year-old operations database on SQL Server, with millions of shipments; the numbers quoted below were measured there.

```mermaid
flowchart TB
    B["Browser<br/>local copies in memory or SQLite"] -- "OData, realtime" --> API["API of the app<br/>OData sets, row filters, watches,<br/>alerts, webhooks, workflows"]
    API -- "migrations, read, write" --> A[("App database<br/>users, groups, settings,<br/>watch marks, alerts, webhooks")]
    API -- "read, write where allowed" --> E[("External database<br/>owned by another team")]
    O["Other systems"] -- write --> E
    O -. "change messages (optional)" .-> API
```

| Lives in the app's database | Lives in the external database |
|---|---|
| users, roles, groups and their codes, permissions, settings, audit, files, tags, comments | the business rows (items, orders, shipments, master data) |
| what the framework keeps about external rows: watch marks, alert rules and alerts, webhook endpoints and deliveries, client entity touches | nothing of the framework: no table, no column, no migration |

## Step 1: map the database in a plain DbContext

Map the tables you need in a context of its own that derives from `DbContext`, not from `CoworkeeDbContext` (that would add the library's tables and conventions). The entities are plain classes: no `AuditedEntity`, no `IMultiTenant`, the column names the other team chose.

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

Map only what the app uses; a wide legacy row costs on every read. A `Guid` key lets the set take part in everything below (client entities, webhooks and alert rules need one); a table keyed by a code, such as countries, still works as an OData set with `o => o.Key(c => c.IsoCode)`.

## Step 2: register it and keep it read-only

Register the context as usual and tell Coworkee about it:

```csharp title="MyApp.Inventory/InventoryModule.cs"
services.AddDbContextPool<ErpDbContext>(options => options.UseSqlServer(
    configuration.GetConnectionString("Erp"),
    sql => sql.EnableRetryOnFailure()));
services.AddCoworkeeExternalDbContext<ErpDbContext>();
```

From then on OData sets, row filters, global search, export, reports, client entities, alert rules and webhooks read each entity from the context that maps it. The details are on [Persistence](../fundamentals/persistence.md#external-databases).

Read-only is a matter of the database login, not of code: give the app a login of its own that may only read (on SQL Server the role `db_datareader`, or `SELECT` on the schemas it maps). A bug or a crafted request then cannot change a row, whatever the code does. Grant write rights only on the tables the app really writes (see [Writes](#writes-where-the-app-may-write)).

The connection string is a secret. In the app host it comes from the user secrets (`ConnectionStrings:Erp`) and goes to the API only; the web app, the auth server and the browser never see it:

```csharp title="MyApp.AppHost/AppHost.cs"
var api = app.AddApi<Projects.MyApp_Api>();
api.WithReference(builder.AddConnectionString("Erp"));
```

## Step 3: OData sets with permissions down to fields

Each table the UI shows becomes an OData set behind a permission. Fields that only some users may see stay in the model but out of reach for the others:

```csharp title="MyApp.Inventory/InventoryModule.cs"
services.AddODataEntity<StockItem>("StockItems", InventoryPermissions.StockItems.View, o => o
    .HideUnless(i => i.PurchasePrice, InventoryPermissions.Prices)
    .SearchFields(i => i.Sku, i => i.Name)
    .MaxFacetRows(20_000));
```

A user without `InventoryPermissions.StockItems.View` gets `403` for the set and for every `$expand` into it. A user without `InventoryPermissions.Prices` gets the items without the price: lists, single reads, `$filter`, `$orderby`, facets, export, reports, global search, the assistant and webhooks leave it out or refuse it, also through navigations ([properties behind a permission](../web/odata.md#properties-behind-a-permission)). Define the permissions like any other ([Permissions](../security/permissions.md)).

`MaxFacetRows` keeps facet counts affordable on a set that can reach hundreds of thousands of rows: above the cap they are counted on the first rows and the table says so.

## Step 4: who sees which rows

The rows of an external database have no tenant, so the tenant filter of the framework does not narrow them. A row filter decides who sees what. Most legacy databases carry some code per row (a warehouse, a branch, a customer number); give the app's groups the same codes (every group has a `Code`) and filter by the codes of the groups the user works in:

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

- One query cannot read two databases: the filter reads what it needs from the app first and passes it as a list. `EF.Parameter` sends that list as one parameter (SQL Server refuses more than 2,100).
- No groups means no codes means no rows: the filter fails closed.
- `ActiveAsync` follows the group picker of the app bar, so lists show the selected warehouses; a link to a single item still opens through any of the user's groups ([which groups a user sees](../features/identity.md#which-groups-a-user-sees)).
- The filter applies wherever the framework reads the set: lists, `$count`, `$expand` targets, facets, global search, export, reports, the browser's local copies, the assistant's and MCP's `query_data`, and alert rules and webhook endpoints, which read as their owner.

On top of the code, administrators narrow sets without code with [layered data filters](../features/data-filters.md): system, tenant, group and role filters, stored as query builder rules and applied as `$filter`. They work on external sets as on the app's own. For the group layer the framework needs to know which rows come through a group; the same codes answer that:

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

A stored filter that no longer translates (the other team renamed a column) becomes "no rows" for its layer, never "all rows". Linked sets and child filters (`AddODataChildFilter`) need both sets in the same context, which they are when both tables live in the external database.

## Step 5: fast lists: keyed reads and local copies

Row filters on a legacy schema can be expensive: an `EXISTS` over a link table of millions of rows, conditions on columns without an index. Two things keep lists fast.

**Keyed reads** are on by default. When a user sees at most `Coworkee:OData:KeyedRowLimit` rows of a set (50,000), the list reads the keys of his visible rows first and then the page, the count and the facets among those keys, with every filter still on. The costly filter runs once, for the keys. On the reference database a filtered count took 39 s and a page of 25 rows 66 s; with the keys first the whole request takes about 2.5 s ([lists read by key](../web/odata.md#lists-read-by-key)). Nothing to configure.

**Local copies** take the next step: the browser keeps a copy of the rows a user may see and answers filters, sorting, paging and facets itself. External tables have no `IAuditable`, so name the date the other system keeps when it changes a row:

```csharp title="MyApp.Inventory/InventoryModule.cs"
services.AddCoworkeeClientEntities(o => o.For<StockItem>(s =>
{
    s.ChangedAt = [nameof(StockItem.UpdatedUtc)];
    s.Overlap = TimeSpan.FromMinutes(5);   // rows that land later than their date (a job that copies them every few minutes)
    s.MaxRows = 200_000;                   // larger visible sets stay on the server
}));
```

```csharp title="MyApp.Web.Client/Program.cs"
builder.Services.AddCoworkeeClientEntities();
builder.Services.AddCoworkeeClientEntitiesSqlite();   // optional: each copy in SQLite inside the browser
```

With SQLite in the browser the server sends the first copy as one SQLite file and the browser opens it on every later visit instead of parsing rows. On the reference database (23,000 visible shipments with tags):

| | server only / copy in memory | copy in SQLite |
|---|---|---|
| first copy local after opening the page | 59–80 s (memory) | 12–16 s |
| reload until the copy answers | 20–29 s, page blocked (memory) | about 1 s |
| filtered count and page | 2–7 s (server) | 6–40 ms |

The copy travels through the same OData read as every list, so the permission, the row filters, the data filters and the hidden fields apply to it. It is kept per user, tenant, group selection and filter state; another user on the same device, a changed filter or a lost permission drops it. Signing out deletes it. It is not encrypted on the device: leave sets with sensitive data on the server (`s.Enabled = false`, or no `For<T>()` at all). Details on [Client entities](../ui/client-entities.md#sqlite-in-the-browser-optional).

Indexes are the other team's business, but ask for them: the date in `ChangedAt` and the codes your row filter compares need one each. The framework cannot add them, you have no migration there.

## Step 6: live updates for changes other systems make

Rows the other system writes never pass the app's `SaveChanges`, so `[Realtime]` cannot see them. A realtime watch reads their dates instead, while someone follows the set:

```csharp title="MyApp.Inventory/InventoryModule.cs"
services.AddRealtimeWatch<StockItem>(InventoryPermissions.StockItems.View, watch => watch
    .ChangedAt(i => i.UpdatedUtc)          // an indexed column, set on insert too
    .Every(TimeSpan.FromSeconds(30))      // the default
    .LookBack(TimeSpan.FromMinutes(5)));  // rows that land later than their date
```

Every interval one query for all followers reads the rows newer than the last look and sends each as `EntityChanged`; open tables, detail pages and local copies follow. Nothing is read while nobody follows. Name only indexed columns: one column without an index makes every look scan the table (on the reference database a minute instead of milliseconds). `.Read((rows, services) => ...)` narrows what the watch reads, e.g. `rows.IgnoreQueryFilters([...])` when the context's own query filters need a signed-in user, since the watch reads as the system.

`AddRealtimeWatch` adds the table `cw.RealtimeWatchMarks` to the app's database (add a migration): while webhooks or workflows want the set, the watch keeps its place there and goes on from it after a restart. Users with `Realtime.Watches.Manage` switch a watch off and on at runtime with `<RealtimeWatchSwitch EntityType="StockItem" />`, e.g. to see what live updates cost. More on [Realtime](../modules/realtime.md#entity-changes).

A watch cannot see a deleted row. Local copies notice it anyway (they compare the row count with the server's and drop what is gone); if the other system announces deletions, publish them yourself with `IRealtimePublisher` and `EntityChangedPayload.Deleted`.

## Step 7: alerts, webhooks and workflows on external rows

Once a set is watched, the automation modules treat its rows like the app's own:

```csharp title="MyApp.Infrastructure/MyAppDatabaseModule.cs"
services.AddCoworkeeWebhooks(webhooks => webhooks.AddAllEntities());   // also every set watched with AddRealtimeWatch
services.AddCoworkeeAlerts(alerts => alerts.AddAllEntities());         // also the sets of external DbContexts
services.AddCoworkeeElsa(elsa => elsa.Watch<StockItem>("StockItems"));
```

- [Webhooks](../modules/webhooks.md#all-entities-and-watched-sets) send `stock_items.created` and `stock_items.updated` from what the watch already reads, no second poll; a watched set offers no `deleted`. Several instances find the same change, it is delivered once. Each endpoint gets only rows and fields its owner may read.
- [Rule alerts](../modules/alerts.md) check *Overdue*, *No update* and *Every matching row* rules on a schedule, reading the external set as the rule's owner: *items whose `UpdatedUtc` is older than 7 days*, *orders overdue by a day while no delivery date is set*. *Changed* rules need to hear about changes; for rows the app does not save, report them with `IAlertSignals` (below).
- [Elsa workflows](../modules/workflows-elsa.md#activities-and-triggers) start *Entity changed* for each row the watch finds changed.

When the other system announces its changes (a message broker, a change table, a queue), a consumer of your own turns its messages into what the app needs, in a DI scope of its own:

```csharp
// the consumer of the other system's change messages
await alerts.ChangedAsync("StockItems", message.ItemId, nameof(StockItem.Quantity), message.OldQuantity, message.NewQuantity, cancellationToken);
```

`IAlertSignals` checks the *Changed* rules of the set (of every active tenant, as the message has none), `INotifier` notifies users, `IRealtimePublisher` updates pages at once instead of at the watch's next look. Coworkee's event bus speaks RabbitMQ; for another broker the consumer is a hosted service with that broker's client. Make it idempotent (remember the message ids you processed, in the app's database) and let failing messages go back for another try or to a dead-letter queue.

## Writes, where the app may write

Some apps only read; others write a few things back (a status, a note, a booking). Handlers inject the external context and change it like any other; the unit of work saves the external contexts first, then the app's:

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
        item.UpdatedUtc = DateTime.UtcNow;   // so watches, local copies and webhooks see the change
        return Result.Success();             // no SaveChangesAsync: the pipeline saves
    }
}
```

- There is no transaction across the two databases: if the app's save fails after the external one, the external change stays. Keep writes that span both idempotent, or write to one side only.
- Audit trail, entity history, soft delete, `[Realtime]` and the outbox belong to the app's context; external rows get none of them. Setting the changed date as above lets the watch carry the change to pages, copies, webhooks and workflows.
- Check row access in the handler too (`FindAsync` does not apply the OData row filter), or read through the visible rows: `ODataEntityAccess.VisibleAsync<StockItem>` returns them.
- Grant the login write rights on exactly these tables.

## Migrations: only for the app's database

- `coworkee migrations add` and `dotnet ef migrations add` with the app's infrastructure project target the app's context only (keep the external context in its module, as above, not in the infrastructure project), and the migrations service migrates only the context of `AddCoworkeeMigrations<T>`. Never call `EnsureCreated` or `Migrate` on the external context, and do not add migrations for it.
- What the framework keeps about external rows goes into the app's database and comes with the usual migrations: `cw.RealtimeWatchMarks` (watches), `cw.ClientEntityTouches` (local copies), the alert and webhook tables, tags and comments on external records.
- When the other team changes its schema, the mapping changes with it. A test that reads one row of each mapped set against a development copy of the external database catches a renamed column before users do.

## The security model in short

| Layer | What protects it |
|---|---|
| Connection | a login of the app's own, read-only where it does not write; the connection string as a secret, passed to the API only |
| Set | the permission of the OData set (`403`), also for `$expand` into it |
| Field | `HideUnless`: left out of reads, refused in filters, sorting, facets, export, reports, search, the assistant and webhooks |
| Row | your `IODataEntityFilter<T>` (code), layered data filters (administrators), the group selection for lists; invalid filters and missing scopes fail closed |
| Everywhere | lists, single reads, `$expand`, facets, search, export, reports, local copies, `query_data` of the assistant and MCP, alert rules and webhook endpoints (as their owner) read through the same filters |
| Live updates | following a set needs its permission; a watch tells followers the type and id of a changed row (no values), and each page reloads through its own filtered query. Where even the ids of rows are confidential, do not watch the set |
| Device | local copies hold only what the user may read, are kept per user and selection and deleted at sign-out, but are not encrypted: sensitive sets stay on the server |

## Checklist

- [ ] Plain `DbContext` for the external database, `AddCoworkeeExternalDbContext<T>()`, a login of its own (read-only where possible), the connection string as a secret for the API.
- [ ] An OData set per table the UI shows, each behind a permission; `HideUnless` for fields some users may not see.
- [ ] A row filter per set (`IODataEntityFilter<T>`), and an `IGroupRowSource<T>` where administrators should filter by group.
- [ ] `ChangedAt` and `Overlap` for local copies of external sets, SQLite in the browser for large ones; indexes on those dates.
- [ ] `AddRealtimeWatch<T>` for sets other systems write, then webhooks, alerts and workflows with `AddAllEntities()` and `Watch<T>`.
- [ ] Migrations for the app's database only (watch marks, alerts, webhooks), none for the external one.
