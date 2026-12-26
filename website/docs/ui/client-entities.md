# Client entities

A client entity is an [OData set](../web/odata.md) of which the browser keeps a copy. While the copy downloads, every query still goes to the server; as soon as it is complete, filtering, search, sorting, grouping, paging and facets run in the browser without a round trip. After that, changes on the server arrive as small deltas.

**Why**: lists that users filter all day (orders, customers, articles, tickets) answer at once. The server sees one download per user instead of a query per click, and the table keeps working while the API is slow.

**When not**: for sets with millions of rows, rows a user must not keep on the device, or data that changes every second.

This page walks step by step through a demo app made from the template. Its Sales module has 100,000 sales orders (*Sales → Sales Orders*); the module belongs to the demo, the template does not contain it. The template only sets up the client: `--client-entities` (`clientEntities`, off by default; spec entities with `clientEntity` turn it on) adds the package and `AddCoworkeeClientEntities()` from step 3.

```mermaid
sequenceDiagram
    participant T as Table or your UI
    participant S as ClientEntitySet
    participant API as Server
    T->>S: query
    S->>API: OData query (not local yet)
    S->>API: changes (version, row count)
    S->>API: pages of /odata/SalesOrders?$orderby=Id&$filter=Id gt (last id)&$top=1000&$select=…
    Note over S: each round kept in IndexedDB, so a reload goes on from there
    Note over S: complete as columns, indexed, kept in IndexedDB
    T->>S: query
    S-->>T: answered locally
    API-->>S: realtime event / own write / interval
    S->>API: changes since version
    S->>API: /odata/SalesOrders?$filter=Id in (...)
```

## Step 1: entity and OData set

Every entity with a `Guid` key and an OData set can become a client entity. With `IAuditable` (from `AuditedEntity`) the client can fetch only what has changed; with `[Realtime]` it gets the changes of other users at once.

```csharp title="MyApp.Sales/Domain/SalesOrder.cs"
[Realtime(SalesPermissions.Orders.View)]
[ClientEntity]
public sealed class SalesOrder : AuditedEntity, IMultiTenant
{
    public required string Number { get; set; }

    [ProvideFacet(Label = "Customer", ValuePath = "CustomerId", LabelPath = "Customer.Name", ValueType = typeof(Guid), Order = 3)]
    public Guid CustomerId { get; set; }

    public Customer? Customer { get; set; }

    [ProvideFacet(Label = "Status", Order = 0)]
    public SalesOrderStatus Status { get; set; }

    [ProvideFacet(Label = "Order date", Type = FacetType.DateRange, Order = 4)]
    public DateTimeOffset OrderDate { get; set; }

    public decimal Total { get; set; }

    public Guid TenantId { get; set; }
    // Channel, Region, Items …
}
```

```csharp title="MyApp.Sales/SalesModule.cs"
services.AddODataEntity<SalesOrder>("SalesOrders", SalesPermissions.Orders.View);
services.AddODataEntity<Customer>("Customers", SalesPermissions.Orders.View);
```

`[ClientEntity]` is all the server needs. The rows are loaded through the OData set itself, so everything that applies to a query also applies to the copy: the permission of the set, the tenant and soft delete filters, `IODataEntityFilter` row filters and hidden properties.

Some entities cannot have the attribute, such as a class of another library or the table of an [external database](../fundamentals/persistence.md#external-databases). You mirror them with `o.For<TEntity>()` in the options or through their [application service](#step-2-settings-optional). All three ways lead to the same copy.

## Step 2: settings (optional)

The settings of a set are applied in this order: the defaults, the attribute, the options, its application service, and last an administrator's [override](#change-it-at-runtime-the-page-local-copies):

| Setting | Default | |
|---|---|---|
| `BatchSize` | 1000 | rows per download page, at most `Coworkee:OData:MaxTop` |
| `ParallelPages` | 1 | how many download pages load at the same time (also the chunks of changed rows). The download continues from the last id; the second page of a round skips the first (`$skip`), so the database reads that one twice. Only raise this where the set's query is cheap and the network is the bottleneck |
| `MaxRows` | 50 000 | larger sets stay on the server; `[ClientEntity(MaxRows = …)]` sets it per entity |
| `Expand` | none | the navigation properties the copy contains, as in `$expand` (`[ClientEntity(Expand = "Customer")]` or the options). Without it the first query of a visit decides; see below |
| `RefreshInterval` | 5 minutes | how often clients ask for changes |
| `Enabled` | `true` | `false` keeps an attributed entity on the server |
| `ChangedAt` | none | date properties that tell when a row was created or changed, for entities without `IAuditable` (tables of an [external database](../fundamentals/persistence.md#external-databases)); without them such a set is downloaded completely on every refresh |
| `Overlap` | 5 seconds | how far back before the last refresh each refresh looks again, to catch late commits and clock skew |
| `Copy` | none | `Memory` or `Sqlite` tells clients to use that engine (without SQLite in the app, memory is used instead); with none, the client app decides; `Off` is `Enabled = false` |
| `DefaultMode` | `Client` | where queries run for users who did not choose in the table's switch (`Client` or `Server`) |

=== "Options"

    ```csharp
    services.AddCoworkeeClientEntities(o =>
    {
        o.Default.MaxRows = 20_000;
        o.For<Product>(s => s.RefreshInterval = TimeSpan.FromMinutes(1));   // mirrored without the attribute
        o.For<Brand>(s => s.Enabled = false);                               // an attributed entity switched off
    });
    ```

    This example has a table without `IAuditable`, the stock items of an external ERP database that a job rewrites every minute. It names the date that shows what has changed. It also looks further back, because a row can arrive up to one run after its date:

    ```csharp
    services.AddCoworkeeClientEntities(o => o.For<StockItem>(s =>
    {
        s.ChangedAt = [nameof(StockItem.UpdatedAtUtc)];
        s.Overlap = TimeSpan.FromMinutes(5);
    }));
    ```

    The defaults can also come from configuration (`Coworkee:ClientEntities:Default`).

!!! tip "Name the expand"
    A set has one copy per visit. Without `Expand`, the copy uses the expand of the first query that reaches it. If a page with a different expand than the list asks first (a dashboard widget, a picker), the list stays on the server for that visit. Its copy is then stored under another key, which costs a download on the next visit.

    With `Expand` set, the copy contains those properties no matter who asks first, and every query whose expand is part of it is answered locally. Queries with `$select` or `$search` never start a copy, because no copy could answer them.

=== "Per application service"

    An [application service](../web/application-services.md) can name the entity it writes and hold the settings of its set. The demo raises the limit this way, because 100,000 orders are more than the default 50,000:

    ```csharp title="MyApp.Sales/SalesModule.cs"
    services.Configure<ApplicationServiceOptions>(options => options.Configure<ISalesOrderAppService>(service =>
        service.ClientEntity<SalesOrder>(settings => settings.MaxRows = 250_000)));
    ```

    `ClientEntity<TEntity>()` on its own mirrors the set, like `o.For<TEntity>()`; its settings are applied last. There is deliberately no attribute for the service interface, because the interface is in the contracts, which do not know the entity.

## Change it at runtime: the page Local copies

Everything above is decided in code. An administrator can change it afterwards without a deployment under *Administration → System → Data types* (`/cw/admin/local-copies`, `Settings.Manage`, system tenant only; the page comes with `AddCoworkeeClientEntities`). The page lists **every** set that could have a copy (every OData set with a `Guid` `Id`), marked in code or not, with:

| Column | |
|---|---|
| Local copy | *Server only* (no copy), *Memory* (columns in memory, kept in IndexedDB), *SQLite* (a database in the browser) or *Automatic* (mirrored, the client app picks the engine as before). A badge says what decided it: *Default* (the code does not mark the set), *Attribute*, *Code* (`o.For<T>()`), *Service* (`ClientEntity<T>()`) or *Override* |
| Row limit, Batch, Parallel pages, Refresh interval | the values clients get (the batch capped by `Coworkee:OData:MaxTop`); a badge when something other than the defaults decided them |
| Default mode | where queries run for users who did not pick a side in the table's switch themselves: *Browser* or *Server*; a user's own choice still takes precedence |

*Edit* opens a sheet with the same fields. An empty field keeps what the code says (the helper text shows the current value). *Back to what the code says* removes the override of the set. If a set is set to SQLite but the app has no [SQLite engine](#sqlite-in-the-browser-optional) (no `AddCoworkeeClientEntitiesSqlite`, or a client built without native SQLite), the page says *SQLite not available in this app*, and the clients keep that copy in memory.

![Data types: Products set to Memory with a refresh interval of one minute, both marked Override](../assets/screenshots/local-copies-dark.webp){ .shot loading=lazy }

*Products* switched to *Memory* with a refresh every minute; the badges show that both values come from an override.

![The sheet Local copy of Products with the local copy set to Memory and refresh 60 seconds](../assets/screenshots/local-copy-edit-dark.webp){ .shot loading=lazy }

The overrides are stored in the app configuration section `Coworkee:ClientEntities:Sets`, with one entry per entity set. As with the other [settings pages](../modules/settings.md), they are saved in `cw.ConfigurationEntries`, and only what differs from appsettings. You can use the same section in `appsettings.json`:

```json
{
  "Coworkee": {
    "ClientEntities": {
      "Sets": {
        "Products": { "Copy": "Sqlite", "MaxRows": 100000, "RefreshInterval": "00:01:00" },
        "Brands": { "Copy": "Off" },
        "AuditEntries": { "Copy": "Memory", "DefaultMode": "Server", "BatchSize": 500, "ParallelPages": 2 }
      }
    }
  }
}
```

| Key | Values |
|---|---|
| `Copy` | `Off` keeps a marked set on the server; `Memory` or `Sqlite` also mirrors a set the code did not mark, in that engine; missing: as the code says |
| `MaxRows`, `BatchSize`, `ParallelPages` | numbers above 0 |
| `RefreshInterval` | a `TimeSpan` (`"00:00:30"`) |
| `DefaultMode` | `Client` or `Server` |

The override applies after the attribute, the options and the service. It only decides whether and how clients copy what a user may read anyway; permissions, hidden properties and row filters stay on the server, as for every copy.

The API reads the section live (`IOptionsMonitor`). A change takes effect at once on the server that saved it, and within the configuration's reload interval (15 seconds) on the others. Every open client is notified (topic `global:client-entities`), loads the manifest again and only starts over the copies whose settings changed. A table showing such a set asks again, either locally with the new settings or on the server.

You can set the engine and the default mode in code too: `o.For<Product>(s => (s.Copy, s.DefaultMode) = (ClientEntityCopy.Sqlite, ClientEntityDefaultMode.Server))`.

Without overrides nothing changes: the manifest names no engine, and the client app's engine decides per row type as before.

## Step 3: the client, one line

Add the package `Coworkee.Client.Blazor.ClientEntities` to the WebAssembly project and register it after `AddCoworkeeClient`:

```csharp title="MyApp.Web.Client/Program.cs"
builder.Services.AddCoworkeeClient(baseAddress, ...);
builder.Services.AddCoworkeeClientEntities();
```

From now on every `CoworkeeDataTable` and `ODataPicker` asks the local copy of a mirrored set as soon as it is complete. The page of the demo is an ordinary data table; nothing in it refers to client entities:

```razor title="MyApp.Web.Client/Pages/Sales/SalesOrders.razor"
<CoworkeeDataTable @ref="_table" T="SalesOrderDto" EntitySet="SalesOrders" Expand="Customer" SearchFields="SearchFields" ...>
    <Columns>
        <PropertyColumn Property="o => o.Number" />
        <PropertyColumn Property="o => o.Customer!.Name" />
        ...
    </Columns>
</CoworkeeDataTable>
```

### The switch in the table

Every table over a mirrored set gets one control in its tool bar (`ClientEntitySwitch`, added by `AddCoworkeeClientEntities`):

- **Icon**: a computer while searching runs in the browser, a cloud while it runs on the server.
- **Ring** around it: the download progress. It turns while the copy updates or arrives as one file (SQLite gets the whole copy as one snapshot, so there are no rows to count until it is there). It is green when the copy is current, orange for a set that is too large to mirror, and red when syncing has failed. The tooltip says the same in words.
- **Menu**: *Search in the browser* (once the copy is complete), *Search on the server*, and *Compare and choose the faster*. The comparison runs the table's current query (filter, search, facets, order, one page) three times on each side. A message shows the median times and whether both found the same number of rows, then the faster side is chosen. A query the copy cannot answer (a property the row type lacks, a function it does not know) is not compared. The message says so, and the table searches on the server, where such queries went anyway. If you add the missing property to the row type, the browser can answer them.
- **Check mark**: marks where the table's queries go right now. While the browser is chosen but the copy is not local yet (the first download, a restored copy until its first update), it is on *Search on the server*, and the other item reads *Search in the browser (loading…)*. The table also searches on the server when the set is too large to mirror, when the download has failed, or when syncing is paused and there is no copy.

![The products table with its switch menu open: searching locally, Search in the browser checked](../assets/screenshots/products-local-copy-light.webp){ .shot loading=lazy }

The products of the template app with a local copy: the green ring shows that the copy is current, the menu shows where the table searches.

The choice is saved per set in the user setting `Table.ClientEntityModes`, so users have it on every device. The copy keeps syncing even while the table searches on the server, so switching back is instant. When the local rows change, the switch reloads its table. You can also choose in code: `ClientEntities.SetModeAsync("SalesOrders", ClientEntityMode.Server)`.

The switch also works outside a table, e.g. in the page's own tool bar or header: `EntitySet` names the set, `Table` (optional) is the table it reloads and whose query it compares. Without a table it compares the first page of the whole set.

```razor
<ClientEntitySwitch EntitySet="Shipments" Table="_table" />
```

The copy is refreshed

- right after this client saved something (any successful `POST`, `PUT`, `PATCH` or `DELETE` through an `HttpClient` of the app, the generated proxies of application services included),
- when the entity has `[Realtime]` and someone else changed it,
- every `RefreshInterval`.

Signing out removes all copies from the browser storage. A set the user may no longer read (the server answers 403 or 404) loses its copy at the next refresh.

### Kept between visits, and when the copy starts over

The copy should be downloaded only once per user and group selection; after that, only changes are loaded:

- **Resume**: the download pages through the set by the last id (`$filter=Id gt …&$orderby=Id`) and stores every round in the browser storage. After a reload, a closed tab or a failed request it continues from the last stored round, not from zero. The progress ring shows the rows that are already there.
- **Complete stays complete**: the finished copy replaces the rounds. The next visit restores it and only asks for the changes since its version.
- **Changes, not downloads**: the server sends the ids of changed and deleted rows, and the client fetches those rows by id (`ParallelPages` chunks at a time). Many changes at once (a bulk update on the server) come in pages of ids; the copy stays local meanwhile. The feed reports changes again within its `Overlap`. If every value of a row fetched again is the same as in the copy, that is not a change: the copy is only stored again and its tables only reload when a row was added or removed or a value changed. Only a set without `IAuditable` and without `ChangedAt` is downloaded again at each refresh.
- **A restored copy answers after its first update**: the table asks the server until the changes since the copy's version have arrived and rows are gone that were deleted meanwhile or that the user may no longer see. So the copy never shows rows the user lost access to while the browser was closed.
- **Another user or tenant**: the server's manifest names the owner (user, tenant, client). If that is not the owner of the stored copies, all of them are deleted from the device before anything is read, also when the previous user did not sign out (an expired session). Copies of an older version, without an owner, count as another user's.
- **Another group selection**: the partition of the copy includes the [group selection](../features/identity.md#group-tree-and-scope), so a new selection never shows rows of the old one. The copies of the last three selections stay in the browser storage. When the user switches back, that copy is restored and only its changes are loaded. Every answer of the change feed contains the caller's current partition. If a copy belongs to another partition (a selection changed in another tab, another user signed in meanwhile), it is removed from memory at once, and the sets start over with the new one.
- **Starts from zero** only when it has to: the row type or the .NET runtime has changed (the stored columns no longer fit), the set has grown beyond `MaxRows`, the server no longer offers the set or the user has lost the permission (403, 404), or the copy belongs to another user, another tenant or a selection older than the last three.

## Step 4: writes

A client entity is a read-only copy; writes go to the server as before. In the demo they go through `ISalesOrderAppService` (see [Application services](../web/application-services.md)), whose generated client the page injects:

```csharp title="MyApp.Web.Client/Pages/Sales/SalesOrders.razor.cs"
[Inject] private ISalesOrderAppService Orders { get; set; } = null!;

private Task CancelAsync(SalesOrderDto order) => Snackbar.RunAsync(() => Orders.CancelAsync(order.Id));
```

When the `POST` has succeeded, the copy asks for the changes since its version, fetches the changed order by id, and the table reloads.

### Changes no date sees

The feed finds changed rows by `ModifiedAt` (or `ChangedAt`). Some changes do not touch such a column. An example is a tag added to an order through a link table, which the copy shows with `Expand = "Tags"`. The copy would then be out of date until its next full download. Report such rows with `IClientEntityChangeLog` (`Coworkee.OData.ClientEntities`) in the command that makes the change:

```csharp
internal sealed class TagOrderHandler(AppDbContext db, IClientEntityChangeLog changes) : IHandler<TagOrder, Result>
{
    public async Task<Result> HandleAsync(TagOrder command, CancellationToken ct)
    {
        db.Add(new OrderTag { OrderId = command.OrderId, TagId = command.TagId });
        changes.Touch<SalesOrder>(command.OrderId);   // saved with the command, in cw.ClientEntityTouches
        return Result.Success();
    }
}
```

On the next refresh every copy reloads these rows, but only those its user may see (tenant, row filters and group scope apply as for any row). Types without a client entity set are ignored. The library's tags, ratings, comments and reactions report the entity themselves if it is registered with its type (`Tags<SalesOrder>("SalesOrders")`). Reports are kept for `Coworkee:ClientEntities:ChangeLogLifetime` (30 days, the job `coworkee-client-entity-touches` deletes older ones). A copy that was last refreshed before that is downloaded again.

## Step 5: your own UI

`ClientEntities.SetAsync<T>` gives you the copy of a set. It is `null` when the server does not offer the set to this user.

```csharp
[Inject] private ClientEntities Entities { get; set; } = null!;

var orders = await Entities.SetAsync<SalesOrderDto>("SalesOrders", expand: "Customer");
var top = await orders!.QueryAsync(q => q.Where(o => o.Status == SalesOrderStatus.Open).OrderByDescending(o => o.Total).Take(10));
```

| Member | |
|---|---|
| `QueryAsync(ODataQuery)` | an OData query: local once complete, the server until then and for what it cannot answer locally |
| `QueryAsync(q => q.Where(…))` | LINQ over the local rows; waits until they are here |
| `Items`, `Query()` | the local rows as list and `IQueryable` (empty until complete); rows kept as columns are turned into objects on first use, so prefer `QueryAsync(ODataQuery)` for large sets |
| `Status`, `Changed` | state, progress (`Loaded` of `Total`), version and a `Revision` that grows with every change of the rows |
| `WhenLocalAsync()` | completes when the rows are local, fails for sets that stay on the server |
| `RefreshAsync()` | ask for changes now |
| `Mode` | `Client` or `Server`: where OData queries run once the copy is complete (`ClientEntities.SetModeAsync` also keeps it for the user) |
| `MeasureAsync(query, side)` | runs a query on one side, regardless of the mode, and returns the time and the row count |

The OData client that bypasses the copies is registered under a key, for example to compare:

```csharp
[Inject(Key = ClientEntitiesServiceCollectionExtensions.ServerKey)] private IODataClient Server { get; set; } = null!;
```

A [QuickGrid](https://learn.microsoft.com/aspnet/core/blazor/components/quickgrid) works on the local rows directly:

```razor
<QuickGrid Items="_orders?.Query().Where(o => o.Region == "Nord")">
    <PropertyColumn Property="o => o.Number" Sortable="true" />
</QuickGrid>
```

or through an items provider that also works while the copy downloads:

```csharp
private GridItemsProvider<SalesOrderDto> Provider => async request =>
{
    var page = await _orders!.QueryAsync(new ODataQuery { Filter = _filter, OrderBy = "Number", Skip = request.StartIndex, Top = request.Count }, request.CancellationToken);
    return GridItemsProviderResult.From([.. page.Items], (int)(page.Count ?? 0));
};
```

`ODataLinq.Filter<T>("contains(tolower(Number),'42')")` and `ODataLinq.OrderBy(rows, "Total desc")` turn OData text into LINQ for rows you hold yourself.

## What runs locally

A table's search box over a local copy never asks the server (in memory and in SQLite, also over nested objects and computed properties), and it waits 90 ms after the last key instead of 300 ms. Two other parts use local copies as well:

- The [command palette](../web/global-search.md#local-copies-first) finds records of a local copy before the server answers, if the set has a global search.
- The [AI assistant](../modules/ai.md#answers-from-the-browsers-local-data) answers its `query_data` reads of a local copy in the browser, in milliseconds instead of with a database query. Reads the copy cannot answer go to the server.

The first query of a set that its copy cannot answer logs a warning with the reason (later ones log at debug level). If a copy answers nothing although its ring is green, you therefore see it in the browser console.

In code, `IClientDataCache.LocalSets` names the sets that answer locally right now. `QueryLocallyAsync(entitySet, query)` answers a query from the copy, as rows by field name with the total. It returns `null` when only the server can answer. That includes the case that the answer would have fewer fields than the server's (no select and a row type without every field of the manifest's `Fields`).

The local copy understands what tables, facets and pickers send: `eq ne gt ge lt le and or not in`, arithmetic, `contains startswith endswith tolower toupper trim length year month day hour minute second`, paths like `Customer/Name` (null safe) and literals of every simple type, enums included. `$search`, lambda operators (`any`, `all`), an `$expand` the copy was not loaded with and every other function go to the server. Facets keep the server's groups and options; only their counts are computed locally. The copy stores the server's facets with its rows and requests them again in the background, at most every 10 minutes. Options for values that are new since then appear at that point.

## Performance

WebAssembly interprets .NET code, so work per row is expensive in the browser: parsing 35 MB of JSON takes over 15 seconds, sorting 100,000 texts close to a second. The local copy is therefore built like a small column store instead of a list of objects:

- **Columns**: every property path (`Number`, `Customer/Name`, …) is an array of values. Rows become objects only when they are shown, 25 per page.
- **Indexes**: once the copy has arrived, the columns are sorted in the background, one at a time and with a pause for the page in between. Each row then has the rank of its value, as in a database index.
- **Filters** run on the ranks: `Status eq 'Open'`, `(Total ge 5 and Total lt 10)`, `Options has 'Express'` or `contains(tolower(Number),'123')` are evaluated once per distinct value and become a mask over the rows. Comparisons keep a range of ranks; `contains` searches all distinct values of a column in one pass instead of one call per value. Only conditions that do not compare a property with a literal (`length(Name) eq 4`) run row by row.
- **Sorting** follows the index of the column; with several columns, their ranks are combined into one number per row. A filter keeps that order, so filtering and sorting take a single pass.
- **Facets** count the ranks of the rows found, in one pass per facet property, no matter how many options there are. Value, range and flag options then add up the counts of the ranks they accept (ranges with prefix sums). That is why 35 month ranges over 100,000 distinct order dates cost no more than one value list.
- **Results** of the last 16 filter and sort combinations are kept: for the next page, a group change or a return to an earlier filter, only a slice is cut from them.
- **Storage**: columns and their sort orders are written as binary arrays (gzip) to IndexedDB. A reload reads them back in a few hundred milliseconds, column by column with pauses in between; until then the table asks the server, so it shows rows at once.
- **Download**: only the properties of the row type are transferred (`$select`, nested `$expand`). The pages follow each other by the last id (`$filter=Id gt …`). A growing `$skip` is never used, because the database would have to read all earlier rows again for every page. The rows are read in one pass. Packing and unpacking the stored copy pauses between columns and slices, so the page stays responsive.

Measured in Chromium with the 100,000 orders of the demo (Release build, local machine; the server answers from Postgres in the same machine):

| | before | now |
|---|---|---|
| first download until local | 36 s | 14.5 s |
| page reload: first rows visible | 20.6 s | 2.9 s |
| page reload: queries local | (after the 20 s) | 0.3 s after the first rows |

The following table only shows the query time, measured with *Compare and choose the faster* of the [switch](#the-switch-in-the-table). It is the median of three runs of the table's query with its facets and 25 rows, each with a condition that keeps either side from reusing a result. Measured on 2026-10-15 with the demo's facets (status, channel, flags, region, customer, 35 order date months, 16 total ranges, items, paid):

| current filter | server | browser before | browser now |
|---|---|---|---|
| none | 216-236 ms | 1,035 ms | 39-56 ms |
| search "Hamburg" (3 text columns) | 638-661 ms | 516 ms | 152 ms |

"Before" is the release before 2026-10-15. Option filters that are not a plain value (`Options has 'Express'`, ranges) ran row by row on objects, and their masks did not fit into the cache of 64. Every new filter therefore had to compute all of them again.

From the click on a column filter option until the table shows the result (Chromium, 2026-10-15):

| column | browser | server |
|---|---|---|
| Status, Channel, Region, Options, Paid, Total | 240-310 ms | 500-600 ms |
| Order date (month) | 369 ms | 527 ms |
| Number (contains) | 500-680 ms | 835-897 ms |

From the click to the rendered table, local copy with indexes (the table needs about 130 ms to render a page, no matter which side answers):

| | while downloading (server) | local |
|---|---|---|
| sort by total | 600 ms | 165 ms |
| sort by customer | 584 ms | 135–163 ms |
| next page | 292 ms | 131–136 ms |
| search (after the 300 ms input delay) | 808 ms | 435–458 ms |
| clear the search | 938 ms | 286 ms |

The first sort on a column right after the very first download can take up to 1.5 s, while that column is still being indexed; after a reload the indexes come from the storage. The server numbers during the download include the work the browser does for the download at the same time.

The library's tests (`LargeSetTests`, `LocalTableTests`) check the same with 100,000 rows in .NET.

## SQLite in the browser (optional)

By default the copy is held as columns in memory and, gzip compressed, in IndexedDB. That suits row types with simple properties. If a row type has a list among its properties (tags, for example), the copy is kept as JSON. A JSON copy of tens of thousands of rows takes 20 to 30 seconds to parse after every reload, and the browser is busy all that time.

With the package `Coworkee.Client.Blazor.ClientEntities.Sqlite`, each copy has its own SQLite database inside the browser instead, and EF Core answers the table's queries with SQL:

```csharp title="MyApp.Web.Client/Program.cs"
builder.Services.AddCoworkeeClientEntities();
builder.Services.AddCoworkeeClientEntitiesSqlite();
```

You change nothing on the server, on the pages or in the settings of the sets. The switch, the modes, the deltas and the partitions work as described above.

### Which copies

By default, only row types that the in-memory copy would keep as JSON go to SQLite. These are the ones that have a list, or another type that cannot be split into columns, among their properties. For them SQLite is faster at everything. Row types with simple properties (and nested objects of such) stay in memory as columns, because their indexes answer facets about ten times faster than SQL.

`AllRowTypes` puts every copy into SQLite. The first download and a reload are then several times faster, and the facets slower. The demo does this for its sales orders:

```csharp title="MyApp.Web.Client/Program.cs"
builder.Services.AddCoworkeeClientEntitiesSqlite(o => o.AllRowTypes = true);
```

### What you need

- **The `wasm-tools` workload where the client is built** (developer machines, CI): `dotnet workload install wasm-tools`, once per machine. SQLite is native code, so the build links it into `dotnet.native.wasm`. The package turns on `<WasmBuildNative>true</WasmBuildNative>` in the WebAssembly project by itself; without the workload the build stops with `NETSDK1147` and names the command.
- **Nothing in the browser**: users get the linked file with the other files of the app, on any machine.
- The cost: users download about 1.7 MB more, once (brotli: EF Core and SQLite 1.4 MB, the larger `dotnet.native.wasm` 0.3 MB), and the client build takes about a minute longer.
- If the client was built without native SQLite, it logs a warning in the browser console and keeps its copies in memory as before. This happens when `WasmBuildNative` is set to `false`, or when an app references the library's projects instead of the package and does not set it.

In CI, add the workload before the build:

```yaml
- run: dotnet workload install wasm-tools
```

### How the copy works

- **First download as one file**: instead of loading pages of JSON, the client calls `POST /api/v1/client-entities/{set}/snapshot` with the columns of its table. The server reads the rows through the same OData read as the pages (permission, tenant, soft delete, `IODataEntityFilter` row filters, hidden properties, group selection), writes them into a SQLite file and sends it gzip compressed. The browser only stores and opens it. If that fails (an older server, a property the set hides, more rows than `MaxRows`), the client downloads pages as before.
- **Kept between visits**: the database file is stored in IndexedDB as it is. After a reload it only has to be opened, no rows are parsed; that takes about a second for 23,000 shipments.
- **Changes**: the deltas of the change feed are written into the database (delete and insert by id, in slices so that the page can render in between). If more than 500 rows changed at once (more than ten chunks of 50), a new snapshot is loaded instead. For every chunk the server has to read the visible keys of the set, so beyond ten chunks one snapshot of the whole set is faster. The table keeps searching the old file until the new one replaces it. A server without snapshots, or one whose snapshot failed, sends the chunks as before.
- **Queries**: filter, order, page and count are SQL through EF Core on indexed columns. List facets are counted with one `GROUP BY` per column, no matter how many options there are. Range facets (dates, amounts) are counted with one statement that puts every row into the interval between the options' bounds it falls in (`CASE`). The values of a filter are parameters, so another search text or choice reuses the statements EF Core has already compiled. The facets of a copy are counted once in the background after it has been opened, so the first click does not have to wait for the queries to be compiled.
- **Filters SQL cannot read**: these are paths into a nested object (kept as a JSON column, e.g. `contains(tolower(Customer/Name),'x')` of a table's search) and properties the row type computes. Such filters run on the rows in memory, not on the server: the store reads the rows once and keeps them until the copy changes. `tolower`/`toupper` are SQL's `lower()`/`upper()`, which only convert A–Z (an `Ü` in a value does not match a typed `ü`).
- **What stays with the server**: `$search`, `any`/`all` over lists and grouping in the table go to the server. So do facet options of lists; their counts come from the server.
- **A changed row type** opens a new database: the key of the stored copy includes the columns and their formats, so a new property never reads an old file.

Columns are stored like this; the server writes the snapshot in the same formats:

| Property type | Column |
|---|---|
| text, `char`, enums (by name) | `TEXT` |
| `Guid` | `TEXT`, upper case |
| integers, `bool` | `INTEGER` |
| `decimal`, `double`, `float` | `REAL` (`decimal` compares as `double`) |
| `DateTimeOffset` | `INTEGER`: the UTC instant in 0.1 ms, then the offset, so values of different offsets sort by the instant |
| `DateTime` | `TEXT` `yyyy-MM-dd HH:mm:ss.FFFFFFF` |
| `DateOnly` | `TEXT` `yyyy-MM-dd` |
| `TimeOnly`, `TimeSpan` | `INTEGER`, their ticks |
| lists, nested objects, expanded navigations | `TEXT`, JSON |

A JSON column without a value is `NULL`. The server's snapshot selects no navigation outside the copy's `Expand`, so a list such as `List<OrderLineDto> Lines` of the row type arrives empty. If the property is not nullable, you get an empty collection (`[]`, for a dictionary `{}`). If it is nullable (`List<OrderLineDto>? Lines`), or for a nested object, you get `null`. The copy answers locally either way.

```csharp
public sealed class OrderRowDto
{
    public Guid Id { get; set; }
    public string Number { get; set; } = "";
    public List<OrderLineDto> Lines { get; set; } = [];   // not in the expand: [] in every row of the copy
    public CustomerDto? Customer { get; set; }            // not in the expand: null
}
```

The library's tests (`CopyRoundTripTests`, `ClientEntitySnapshotTests`) write every type in the browser and as a server snapshot, read it back and compare filters and orders with the rows themselves.

### Measured

23,177 shipments of an external database with tags (JSON in memory), Chromium, local machine, SQL Server in Azure:

| | in memory | SQLite |
|---|---|---|
| first copy local after opening the page | 59-80 s | 12-16 s |
| reload until the copy answers | 20-29 s, page blocked | about 1 s |
| filtered count / page | (server, 2-7 s) | 6-40 ms |
| facets of all rows / filtered | (server, 2-5 s) | 1.3 s / 0.25 s |
| longest block of the page | 10-29 s | under 0.7 s |

The demo's 100,000 sales orders, a row type of simple properties, with `AllRowTypes` (Release build, Chromium, local Postgres):

| | in memory | SQLite |
|---|---|---|
| first copy local after opening the page | 33.7 s | 9.4 s |
| reload until the copy answers | 11.5 s | 4.4 s |
| the table's query with its 10 facet groups | 37 ms | about 370 ms |

The server answered the same query in 210 ms. That is why such row types stay in memory unless `AllRowTypes` is set: with SQLite they are local sooner, but the columns in memory answer clicks faster.

## Storage and limits

- The rows are held in memory as columns and, gzip compressed, in IndexedDB (`coworkee-client-entities`). Their key consists of the server's partition (user, tenant, group selection), the set and its expand. The next visit only asks for changes (see [above](#kept-between-visits-and-when-the-copy-starts-over)). If the row type changes, the stored copy is discarded.
- Replace `IClientEntityStorage` to keep the copies elsewhere, or register `NoClientEntityStorage` to keep nothing between visits. A replacement should also implement `DeleteAsync(prefix)`, which removes the rounds of a finished download and the copies of old group selections (the default removes nothing).
- Row types with properties of simple types (text, numbers, dates, `Guid`, enums, their nullable forms) and nested objects of such properties are kept as columns. Other row types (for example with lists) work too, but are kept as JSON. They are slower to restore and are filtered row by row.
- The default copy is plain .NET: no native SQLite, no `wasm-tools` workload, no extra files to serve. [SQLite in the browser](#sqlite-in-the-browser-optional) is the option for large copies and row types with lists.
- Memory: 100,000 orders take some tens of MB in the browser tab; keep `MaxRows` reasonable and only expand what you show.
- The first download of a large set takes a while (14.5 s for 100,000 rows) and keeps the browser busy. Meanwhile the table gets its answers from the server, more slowly than usual. Response compression in the API (or the BFF) helps on slow networks.
- The server finds changes by `IAuditable` (`CreatedAt`, `ModifiedAt`) and deletions by `ISoftDelete` (`DeletedAt`). If the row count after a delta differs from the server's, the client compares the ids, so hard-deleted rows and rows that are no longer visible disappear too. Entities without `IAuditable` and without `ChangedAt` are downloaded again at each refresh. You report changes that no date shows with [`IClientEntityChangeLog`](#changes-no-date-sees).
- Text is sorted ignoring case, by the culture of the browser. The server sorts by the collation of its database, so the order of special characters can differ.
- Clients only mirror the rows a user may see, so a copy contains nothing an OData query would not return. It is not encrypted on the device; leave sets with sensitive data on the server.

## Endpoints

| Request | Answer |
|---|---|
| `GET /api/v1/client-entities` | the sets this user may mirror with their settings and `Fields` (what `query_data` returns of the set for this user), a partition key per user, tenant and group selection and an owner key per user and tenant |
| `GET /api/v1/client-entities/{set}/changes?since=…&skip=…` | new version, visible row count, changed and deleted ids and the caller's partition; with `skip` the changed ids come in pages of `BatchSize × 10` (`more`), without it, more changes than that give `reset`; also `reset` when `since` is older than `ChangeLogLifetime` |
| `GET /api/v1/client-entities/{set}/ids` | all visible ids, to find rows that disappeared without a trace |
| `GET /api/v1/client-entities/admin` | `Settings.Manage`: every set that could be mirrored with its effective settings, the source of each value and its override (the page [Local copies](#change-it-at-runtime-the-page-local-copies)) |
| `POST /api/v1/client-entities/{set}/snapshot` | with [SQLite in the browser](#sqlite-in-the-browser-optional): the visible rows as a SQLite file (gzip) in the columns the body names, the version in `X-Coworkee-Version`; 400 for a hidden property, 403 without the permission, 413 above `MaxRows` |

## Files of the demo

| File | |
|---|---|
| `MyApp.Sales/Domain/SalesOrder.cs` | entity with `[ClientEntity]`, `[Realtime]` and facets |
| `MyApp.Sales/SalesModule.cs` | OData sets and the client entity settings of the service |
| `MyApp.Contracts/Sales/ISalesOrderAppService.cs` | the writes, see [Application services](../web/application-services.md) |
| `MyApp.Migrations/DemoSales.cs` | 100,000 orders generated by Postgres in one statement |
| `MyApp.Web.Client/Program.cs` | `AddCoworkeeClientEntities()` and `AddCoworkeeClientEntitiesSqlite(o => o.AllRowTypes = true)`: the orders in [SQLite](#sqlite-in-the-browser-optional) |
| `MyApp.Web.Client/Pages/Sales/SalesOrders.razor(.cs)` | the table; the switch comes with it |
