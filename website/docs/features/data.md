---
title: "EF Core data layer and OData for .NET apps"
description: "Coworkee's EF Core data layer: PostgreSQL, SQL Server or SQLite, field-level audit, outbox, OData sets with facets, browser-side queries and Excel import."
---

# Data and queries

![Sales orders table with 100,000 rows and the measured median times of server and browser](../assets/screenshots/orders-compare-light.webp){ .shot loading=lazy }

This is the demo's sales order list with 100,000 rows. The line under the facets shows how long the table's own query took on both sides, here 141 ms on the server and 58 ms in the browser. The browser is faster because the rows are already there. (The screenshot is from an older, lighter run. The full measurements, 39-56 ms in the browser against 216-236 ms on the server, are in [Client entities](../ui/client-entities.md).)

The data layer is plain EF Core. Handlers inject `CoworkeeDbContext` and call `db.Set<T>()`, with no repository layer in between (EF Core already is one).

## One DbContext, markers on the entities

The app derives a single context. Modules contribute their entities, the library adds identity, settings, audit and outbox tables.

```csharp
public sealed class MyAppDbContext(DbContextOptions<MyAppDbContext> options, ICurrentUser currentUser, IEnumerable<IModelContributor> contributors)
    : CoworkeeDbContext(options, currentUser, contributors);

context.Services.AddCoworkeeDbContext<MyAppDbContext>((provider, options) =>
    options.UseCoworkeeDatabase(provider.GetRequiredService<IConfiguration>(), "myapp"));
```

What an entity gets depends on what it implements. `IMultiTenant` adds a query filter on the current tenant and fills `TenantId` on insert. `ISoftDelete` turns `Remove` into a flag that queries hide. `AuditedEntity` fills the created/modified columns, and `[Realtime(permission)]` pushes every committed change to SignalR clients holding that permission.

Changes to audited entities are also written field by field, with user, time, old and new value, in the same transaction. The admin UI shows them as a global *Audit log* and per record with `AuditTimeline`. For a property marked `[Sensitive]`, the audit records that it changed, but not the value.

Domain events (`Raise(...)` on an `AggregateRoot`) and integration events go through an outbox in that transaction too, so nothing is sent for a change that rolled back.

`Coworkee:Database:Provider` picks PostgreSQL (the default), SQL Server or SQLite. The library takes care of what differs between them, such as the row locks of the outbox or where Hangfire keeps its jobs. SQLite is for demos and one-machine setups: one writer at a time, background jobs in memory.

Tables of another database stay in their own plain `DbContext`: `AddCoworkeeExternalDbContext<TContext>()` lets OData sets, row filters, search, export, reports and client entities read its entities, and the unit of work saves it along with the app's context ([external databases](../fundamentals/persistence.md#external-databases)).

## OData sets with facets

```csharp
context.Services.AddODataEntity<Product>("Products", CatalogPermissions.Products.View);
```

With this line the entity gets a set with `$filter`, `$orderby`, `$expand`, paging and counts. The permission is checked on every call, and tenant and soft delete filters apply as everywhere. Rows that only some users may see are restricted with an `IODataEntityFilter<T>`, which applies to lists, counts and facets alike.

A set has more options:

- a key other than `Id` (`o => o.Key(c => c.IsoCode)`)
- properties that are hidden, or shown only with a permission (`Hide`, `HideUnless`), see [hiding properties](../web/odata.md#hiding-properties)
- its own query limit (`o => o.MaxNodeCount(1000)` instead of `Coworkee:OData:MaxNodeCount`)

Child rows can follow the row filters of their parent (`AddODataChildFilter<TChild, TParent>`), and navigations follow the rules of their target. A second route with other names (`AddCoworkeeODataRoute("rt/odata", ...)`) serves the same sets with the same checks ([routes with other names](../web/odata.md#routes-with-other-names)). `IODataQueries.QueryAsync` runs a list query of a route in process, with count, facets and a table's facet choice ([queries in code](../web/odata.md#queries-in-code)).

Properties marked `[ProvideFacet]` come back as facet groups: each option with label, count and the filter fragment that applies it. Counts follow the current filter, as in the sidebar of an online shop. Number and date facets include a histogram.

Most facets of a filtered set of up to `FacetRowLimit` rows (50,000) are counted in memory from one read. If you set `MaxFacetRows`, larger results come without facets ([how facets are counted](../web/odata.md#how-facets-are-counted)). For a list of up to `KeyedRowLimit` visible rows (default 50,000), the server first reads their keys and then works out the page, the count and the facets from these keys ([lists read by key](../web/odata.md#lists-read-by-key)).

The same sets are used for export and import. Exports write the current view as Excel, CSV or JSON, with headers of your choice (`columns=Number:Shipment no.`), in the names of another route (`route=`) and under a file name (`fileName=`). A progress stream reports the rows read and written and ends with a one-time download link. Above `BackgroundExportRows` (10,000) the export runs as a job and the stream follows it; if the user has left in the meantime, the file arrives by mail. Exports can also be mailed or scheduled.

`AddODataImport` lets users import into a set through a wizard. They match columns to fields, values are converted with the file's language, and the command's validators check every row before anything is written. The import itself (new rows, updates by key or both) runs as a job with live progress, a file of the failed rows and an undo. See [Import and export](../web/import-export.md).

For conditions that users put together themselves there is the `QueryBuilder` with nested *all / any* groups. `ODataQueryTranslator.ToFilter` turns the result into `$filter` text, `LinqQueryTranslator.ToExpression<T>` into an expression EF Core can run, and the tests make sure both return the same rows.

Filters that administrators set per system, tenant, group or role, and that users never see, are covered in [layered data filters](data-filters.md).

## Client entities: queries in the browser

Put `[ClientEntity]` on an entity and the Blazor client keeps a copy of its OData set. While the copy downloads, queries go to the server. Once it is complete, filters, search, sorting and facet counts run locally, and changes arrive as deltas.

The copy is a small column store with an index per column, kept in IndexedDB. For the 100,000 orders the first download takes about 14.5 s. After a page reload, queries are local again 0.3 s after the first rows show. Without a filter, the table query took 216-236 ms on the server and 39-56 ms in the browser.

Large copies and row types with lists can be kept in [SQLite inside the browser](../ui/client-entities.md#sqlite-in-the-browser-optional) instead, which takes one more package and one more line. The server then sends the first copy as a SQLite file, a reload opens it in about a second, and EF Core answers with SQL.

Each table over such a set has a switch with *Compare and choose the faster*, which runs the current query three times on each side and keeps the faster one. The copy only holds what the user could read through OData anyway. It is not encrypted on the device, though, so sets with sensitive data should stay on the server.

## Attributes and backups

`AddExtendedAttributes<T>` lets users add key/value pairs (text, decimal, date or JSON) to any entity without a migration; the app's own code reads and writes them with `IExtendedAttributes`. `CoworkeeBackupModule` writes the whole database as one zip to the file storage and restores it in one transaction. It refuses a backup that was made on another migration.

**Status:** backups need PostgreSQL or SQL Server. MySQL and MariaDB are not offered, because Pomelo has no EF Core 10 release yet. Facets over `bool` columns fail on SQL Server and SQLite until the next Nextended release. The query builder cannot import OData text yet, and its rules cannot be reordered by drag and drop.

- [Persistence](../fundamentals/persistence.md): providers, base classes, migrations and seeding
- [OData and facets](../web/odata.md), [query builder](../ui/query-builder.md) and [client entities](../ui/client-entities.md) with the full measurements
- [Auditing](../modules/auditing.md), [extended attributes](../modules/extended-attributes.md) and [database backups](../modules/backups.md)
