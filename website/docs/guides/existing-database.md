---
title: "Building a .NET app on an existing database"
description: "How a Coworkee app works on a database it does not own: an external DbContext, OData sets with permissions down to fields and rows, reads by key, local copies in the browser, realtime watches, alerts and webhooks on external rows, and migrations for the app's own database only."
---

# Building on an existing database

Many apps do not start from scratch. The data already lives in a database that another system owns: an ERP, a warehouse system, an operations database that has grown for twenty years. The schema belongs to another team, other programs write to it all day, and nobody will add your tables or run your migrations there.

A Coworkee app can sit on top of such a database. It keeps a small database of its own for what the framework needs (users, roles, groups, settings, audit, alerts, webhooks). It reads the other database through a plain EF Core context, and writes to it where it is allowed to. Pages, OData sets, permissions, local copies and live updates work on the external rows just as they do on the app's own.

This page goes through the pattern step by step with an inventory database as the example. It is modelled on a freight app that works on a twenty-year-old SQL Server operations database with millions of shipments. The numbers below were measured there.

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

Map the tables you need in a context of its own that derives from `DbContext`, not from `CoworkeeDbContext` (that would add the library's tables and conventions). The entities are plain classes, without `AuditedEntity` or `IMultiTenant`, and with the column names the other team chose.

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

Map only what the app uses, because a wide legacy row makes every read more expensive. Client entities, webhooks and alert rules need a `Guid` key; a table keyed by a code, such as countries, still works as an OData set with `o => o.Key(c => c.IsoCode)`.

## Step 2: register it and keep it read-only

Register the context as usual and tell Coworkee about it:

```csharp title="MyApp.Inventory/InventoryModule.cs"
services.AddDbContextPool<ErpDbContext>(options => options.UseSqlServer(
    configuration.GetConnectionString("Erp"),
    sql => sql.EnableRetryOnFailure()));
services.AddCoworkeeExternalDbContext<ErpDbContext>();
```

From then on OData sets, row filters, global search, export, reports, client entities, alert rules and webhooks read each entity from the context that maps it. The details are on [Persistence](../fundamentals/persistence.md#external-databases).

Whether the app can only read is decided by the database login, not by code. Give the app a login of its own that may only read (on SQL Server the role `db_datareader`, or `SELECT` on the schemas it maps). A bug or a crafted request then cannot change a row, whatever the code does. Grant write permissions only on the tables the app really writes to (see [Writing to the external database](#writing-to-the-external-database)).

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

A user without `InventoryPermissions.StockItems.View` gets `403` for the set and for every `$expand` into it. A user without `InventoryPermissions.Prices` gets the items without the price. Lists, single reads, `$filter`, `$orderby`, facets, export, reports, global search, the assistant and webhooks leave it out or refuse it, even when it is reached through a navigation ([properties behind a permission](../web/odata.md#properties-behind-a-permission)). Define the permissions like any other ([Permissions](../security/permissions.md)).

`MaxFacetRows` keeps facet counts cheap on a set that can grow to hundreds of thousands of rows. Above the limit only the first rows are counted, and the table says so.

## Step 4: who sees which rows

The rows of an external database have no tenant, so the tenant filter of the framework does not narrow them. You need a row filter that decides who sees what. In most legacy databases each row has some kind of code (a warehouse, a branch, a customer number). Give the app's groups the same codes (every group has a `Code`), and filter by the codes of the groups the user works in:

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

- One query cannot read two databases, so the filter first reads what it needs from the app's database and passes it on as a list. `EF.Parameter` sends that list as one parameter (SQL Server refuses more than 2,100).
- A user without groups has no codes and therefore sees no rows. When in doubt, the filter shows nothing.
- `ActiveAsync` follows the group picker of the app bar, so lists show the selected warehouses; a link to a single item still opens through any of the user's groups ([which groups a user sees](../features/identity.md#which-groups-a-user-sees)).
- The filter applies wherever the framework reads the set. That covers lists, `$count`, `$expand` targets, facets, global search, export, reports, the browser's local copies, the assistant's and MCP's `query_data`, as well as alert rules and webhook endpoints, which read with the permissions of their owner.

Administrators can narrow sets further without any code, using [layered data filters](../features/data-filters.md): system, tenant, group and role filters, stored as query builder rules and applied as `$filter`. These work on external sets just as on the app's own. For the group layer the framework has to know which rows belong to a group; the same codes tell it:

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

If a stored filter can no longer be translated (say the other team renamed a column), its layer returns no rows, never all rows. Linked sets and child filters (`AddODataChildFilter`) need both sets in the same context, which is the case when both tables live in the external database.

## Step 5: fast lists with keyed reads and local copies

Row filters on a legacy schema can be expensive, for example an `EXISTS` over a link table with millions of rows, or conditions on columns without an index. Two things keep lists fast anyway.

**Keyed reads** are on by default. When a user sees at most `Coworkee:OData:KeyedRowLimit` rows of a set (50,000), the list first reads the keys of the rows this user may see. It then reads the page, the count and the facets among those keys, with all filters still applied. That way the costly filter runs only once, for the keys. On the freight database a filtered count took 39 s and a page of 25 rows 66 s; with the keys read first, the whole request takes about 2.5 s ([lists read by key](../web/odata.md#lists-read-by-key)). You don't have to configure anything.

**Local copies** go one step further: the browser keeps a copy of the rows a user may see and answers filters, sorting, paging and facets itself. External tables have no `IAuditable`, so name the date column that the other system sets when it changes a row:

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

With SQLite in the browser, the server sends the first copy as one SQLite file. On every later visit the browser just opens that file instead of parsing rows. Measured on the freight database (23,000 visible shipments with tags):

| | server only / copy in memory | copy in SQLite |
|---|---|---|
| first copy local after opening the page | 59–80 s (memory) | 12–16 s |
| reload until the copy answers | 20–29 s, page blocked (memory) | about 1 s |
| filtered count and page | 2–7 s (server) | 6–40 ms |

The copy is loaded through the same OData read as every list, so the permission, the row filters, the data filters and the hidden fields apply to it as well. It is kept per user, tenant, group selection and filter state, and it is dropped when another user signs in on the device, a filter changes or a permission is taken away. Signing out deletes it. The copy is not encrypted on the device, so leave sets with sensitive data on the server (`s.Enabled = false`, or no `For<T>()` at all). For details see [Client entities](../ui/client-entities.md#sqlite-in-the-browser-optional).

Indexes are the other team's business, but do ask for them: the date in `ChangedAt` and the codes your row filter compares each need one. The framework cannot add them, because you have no migrations there.

## Step 6: live updates for changes other systems make

Rows that the other system writes never go through the app's `SaveChanges`, so `[Realtime]` does not notice them. A realtime watch looks at their dates instead, as long as someone follows the set:

```csharp title="MyApp.Inventory/InventoryModule.cs"
services.AddRealtimeWatch<StockItem>(InventoryPermissions.StockItems.View, watch => watch
    .ChangedAt(i => i.UpdatedUtc)          // an indexed column, set on insert too
    .Every(TimeSpan.FromSeconds(30))      // the default
    .LookBack(TimeSpan.FromMinutes(5)));  // rows that land later than their date
```

At every interval, one query for all followers reads the rows that are newer than the last look and sends each of them as `EntityChanged`. Open tables, detail pages and local copies update themselves. While nobody follows the set, nothing is read.

Name only indexed columns. With a single unindexed column, every look scans the whole table (on the freight database that took a minute instead of milliseconds). With `.Read((rows, services) => ...)` you change what the watch reads. You need that, for example, when the context's own query filters expect a signed-in user, because the watch reads as the system: `rows.IgnoreQueryFilters([...])`.

`AddRealtimeWatch` adds the table `cw.RealtimeWatchMarks` to the app's database (add a migration). While webhooks or workflows use the set, the watch stores its position there and continues from it after a restart. Users with `Realtime.Watches.Manage` can switch a watch off and on at runtime with `<RealtimeWatchSwitch EntityType="StockItem" />`, for example to see what live updates cost. For more see [Realtime](../modules/realtime.md#entity-changes).

A watch does not notice deleted rows. Local copies do (they compare their row count with the server's and drop what is gone). If the other system announces deletions, publish them yourself with `IRealtimePublisher` and `EntityChangedPayload.Deleted`.

## Step 7: alerts, webhooks and workflows on external rows

Once a set is watched, the automation modules treat its rows like the app's own:

```csharp title="MyApp.Infrastructure/MyAppDatabaseModule.cs"
services.AddCoworkeeWebhooks(webhooks => webhooks.AddAllEntities());   // also every set watched with AddRealtimeWatch
services.AddCoworkeeAlerts(alerts => alerts.AddAllEntities());         // also the sets of external DbContexts
services.AddCoworkeeElsa(elsa => elsa.Watch<StockItem>("StockItems"));
```

- [Webhooks](../modules/webhooks.md#all-entities-and-watched-sets) send `stock_items.created` and `stock_items.updated` from what the watch reads anyway, without polling a second time. A watched set has no `deleted` event. If several instances find the same change, it is still delivered only once. Each endpoint gets only the rows and fields its owner may read.
- [Rule alerts](../modules/alerts.md) check *Overdue*, *No update* and *Every matching row* rules on a schedule and read the external set as the rule's owner, for example *items whose `UpdatedUtc` is older than 7 days*, *orders overdue by a day while no delivery date is set*. *Changed* rules have to be told about changes; for rows that the app does not save itself, you do that with `IAlertSignals` (see below).
- [Elsa workflows](../modules/workflows-elsa.md#activities-and-triggers) start with *Entity changed* for each row in which the watch finds a change.

If the other system announces its changes (through a message broker, a change table or a queue), write a consumer that passes these messages on to the app, in its own DI scope:

```csharp
// the consumer of the other system's change messages
await alerts.ChangedAsync("StockItems", message.ItemId, nameof(StockItem.Quantity), message.OldQuantity, message.NewQuantity, cancellationToken);
```

`IAlertSignals` checks the *Changed* rules of the set (for every active tenant, since the message has none), `INotifier` notifies users, and `IRealtimePublisher` updates pages at once instead of at the watch's next look. Coworkee's event bus uses RabbitMQ; for another broker, write the consumer as a hosted service with that broker's client. Make it idempotent (remember the message ids you processed, in the app's database) and send failed messages back for another try or to a dead-letter queue.

## Writing to the external database

Some apps only read, others write a few things back (a status, a note, a booking). Your handler gets the external context injected and changes it like any other. The unit of work saves the external contexts first and the app's own after that:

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
- Audit trail, entity history, soft delete, `[Realtime]` and the outbox belong to the app's context, so external rows get none of them. Set the changed date as shown above, and the watch passes the change on to pages, copies, webhooks and workflows.
- Check row access in the handler too (`FindAsync` does not apply the OData row filter), or read through the visible rows: `ODataEntityAccess.VisibleAsync<StockItem>` returns them.
- Give the login write permissions on exactly these tables.

## Migrations: only for the app's database

- With the app's infrastructure project, `coworkee migrations add` and `dotnet ef migrations add` only work on the app's context. Keep the external context in its module, as above, not in the infrastructure project. The migrations service only migrates the context of `AddCoworkeeMigrations<T>`. Never call `EnsureCreated` or `Migrate` on the external context, and do not add migrations for it.
- What the framework keeps about external rows goes into the app's database and comes with the usual migrations: `cw.RealtimeWatchMarks` (watches), `cw.ClientEntityTouches` (local copies), the alert and webhook tables, tags and comments on external records.
- When the other team changes its schema, the mapping changes with it. A test that reads one row of each mapped set against a development copy of the external database catches a renamed column before users do.

## The security model at a glance

| Layer | What protects it |
|---|---|
| Connection | a login of the app's own, read-only where it does not write; the connection string as a secret, passed to the API only |
| Set | the permission of the OData set (`403`), including any `$expand` into it |
| Field | `HideUnless`: left out of reads, refused in filters, sorting, facets, export, reports, search, the assistant and webhooks |
| Row | your `IODataEntityFilter<T>` (code), layered data filters (administrators), the group selection for lists; with an invalid filter or a missing scope, no rows are shown |
| Everywhere | lists, single reads, `$expand`, facets, search, export, reports, local copies, `query_data` of the assistant and MCP, alert rules and webhook endpoints (as their owner) read through the same filters |
| Live updates | following a set needs its permission; a watch tells followers the type and id of a changed row (no values), and each page reloads through its own filtered query. If even the ids of rows are confidential, do not watch the set |
| Device | local copies hold only what the user may read, are kept per user and selection and deleted at sign-out, but are not encrypted: sensitive sets stay on the server |

## Checklist

- [ ] Plain `DbContext` for the external database, `AddCoworkeeExternalDbContext<T>()`, a login of its own (read-only where possible), the connection string as a secret for the API.
- [ ] An OData set per table the UI shows, each behind a permission; `HideUnless` for fields some users may not see.
- [ ] A row filter per set (`IODataEntityFilter<T>`), and an `IGroupRowSource<T>` where administrators should filter by group.
- [ ] `ChangedAt` and `Overlap` for local copies of external sets, SQLite in the browser for large ones; indexes on those dates.
- [ ] `AddRealtimeWatch<T>` for sets other systems write, then webhooks, alerts and workflows with `AddAllEntities()` and `Watch<T>`.
- [ ] Migrations for the app's database only (watch marks, alerts, webhooks), none for the external one.
