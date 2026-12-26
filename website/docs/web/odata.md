# OData and facets

Every entity can be an OData set with one line. Tables, exports and external tools read through it, so you don't write list queries.

```csharp
[DependsOn(typeof(CoworkeeODataModule))]
public sealed class MyAppCatalogModule : CoworkeeModule
{
    public override void ConfigureServices(ModuleServiceContext context)
    {
        context.Services.AddODataEntity<Brand>("Brands", CatalogPermissions.Brands.View);
        context.Services.AddODataEntity<Product>("Products", CatalogPermissions.Products.View);
    }
}
```

| Request | Result |
|---|---|
| `GET /odata/Products?$filter=Rate gt 20&$orderby=Name&$top=25&$skip=50&$count=true` | page, total count |
| `GET /odata/Products?$expand=Brand` | products with their brand |
| `GET /odata/Products({id})` | one product |
| `GET /odata/Products?$select=Name,Rate` | only these columns |

The permission of the set is checked on every call, and tenant and soft delete filters apply as everywhere. `$top` is capped at 1000, and further [query limits](#query-limits) apply. Invalid queries get a `400` with problem details.

The service document (`GET /odata`) and `GET /odata/$metadata` list every set and property name of the model. They therefore need a sign-in on every route (`401` without one), whatever the user's permissions. `Coworkee:OData:AnonymousMetadata` (`CoworkeeODataOptions.AnonymousMetadata`, default `false`) opens both again for clients that read the model anonymously. The sets keep their checks.

- **Names** in the URI match regardless of case, so a camelCase client may send `$filter=name eq 'x'`, `$orderby=price` or `$expand=brand`. `Coworkee:OData:CaseInsensitive` (default `true`) turns that off. Responses on `/odata` keep the names of the C# properties (`Name`); a [route with other names](#routes-with-other-names) answers in camelCase.
- **Enum properties** can be compared with names (`Status eq 'Shipped'`) and with the member's number (`Status ne 16`); `in` needs names.
- **Query options** need their `$`: `filter=` is not read.
- **Errors:** a `400` answer explains OData's own errors in `detail`. Other failures of a query (for example, EF cannot translate it) have no detail and are logged, because their messages can quote row filters.

### Keys other than `Id`

If another property is the key of a set, name it with `Key`. It can have any primitive type:

```csharp
services.AddODataEntity<Country>("Countries", MasterDataPermissions.View, o => o.Key(c => c.IsoAlpha2Code));
```

`GET /odata/Countries('DE')` reads one row (`/odata/Ranks(2)` for a number key). Lists, `$count`, facets, the global search (the hit's id is the key), exports, reports and `query_data` work as for any set.

Some features address rows by a Guid `Id` and refuse an entity without one when they are registered: record attachments, social (comments, tags, ratings, reactions), workflows, entity history, webhook entity events and `AddExtendedAttributes`. Client entities leave such sets on the server. An entity that has a Guid `Id` next to another OData key can still use all of them.

Imports that update or upsert (`AddODataImport` with an id) find rows by the set's key, which must be a Guid. For other keys, register the import without an id (create only); otherwise the registration throws.

### Routes with other names

If a client expects other property names (camelCase JSON, names of an older API), give it a second route over the same sets:

```csharp
services.AddCoworkeeODataRoute("rt/odata", route => route
    .CamelCase()                                                       // name, isoAlpha2Code, eta
    .Alias<IAuditable>(e => e.CreatedAt, "creationTime")              // a base class or interface: every type with it
    .Alias<IAuditable>(e => e.ModifiedAt, "lastModificationTime")
    .FacetsOnWildcardPrefer());                                        // the default; false builds facets for "cn.facets" only
```

`/rt/odata/Shipments?$filter=creationTime gt 2026-01-01T00:00:00Z&$orderby=creationTime&$select=name,creationTime&$expand=customer` works and answers with these names. The C# name of an aliased property is unknown on that route.

The route has its own model, built from the same registrations, and goes through exactly the same steps as `/odata`: the set's permission, row filters, `Hide` and `HideUnless`, computed properties and their permissions, the navigation scope, the query checks, `$search` and facets. The rules follow the C# member whatever it is called, so a `HideUnless` property with an alias is refused and left out just as it is under its own name.

Facets on the route use the route's names for their field, value path and option filters, so their filters work as `$filter` there. The facet context header is read in these names too. `ODataRoutes.Find("rt/odata").AliasOf(type, "CreatedAt")` returns the alias, for JSON of your own that should match the route. If two members of one type end up with the same name (case does not count), the app fails at startup.

`/odata` stays as it is: the Blazor client, reports, `query_data` and client entities use it.

`query_data`, reports and the global search only accept C# names, whatever route the client reads. An alias, or a lower camel case name that differs from the C# name, gets a `400` there (an unknown property). A client of a route with other names must therefore translate them back before it calls them. Exports read the names of a route with `route=` (`/api/v1/data/Shipments/export?route=rt/odata&$filter=creationTime gt 2026-01-01T00:00:00Z`, see [import and export](import-export.md#export)); without it, they use the C# names as well.

### Queries in code

`IODataQueries` runs a list query of a route in process, for the current user and through the same steps as the HTTP route. Use it for REST endpoints that answer from an entity set:

```csharp
var page = await odata.QueryAsync<Shipment>("rt/odata", "Shipments", "$filter=state ne 16&$orderby=etd&$top=20&$count=true", facets: true, ct);
if (!page.IsSuccess) return page.Error.ToHttpResult();
var (rows, shaped, count, facets) = page.Value;
```

**Rows.** `Rows` holds the entities if the query does not shape them. Whatever the route would not write (hidden or protected properties, members outside the model) is cleared to its default. This happens through the setter, the field EF reads the member from, or the field of an auto-property.

**Shaped.** With `$select`, `$expand`, `$apply` or an `[AutoExpand]` navigation, the rows are in `Shaped` instead: dictionaries by the route's names, with expanded navigations nested and without the members the user may not read. The whole page also goes into `Shaped` if a hidden or protected member, or one EF maps, cannot be cleared in any of these ways (a getter over a field EF does not know). No entity is handed out with such a member.

**Count and facets.** `Count` is set with `$count=true`, and `Facets` when you ask for them, in the route's names. A page size of the model (`[Page(PageSize = 50)]`) cuts the rows as on the route.

**Errors.** A query that the route refuses comes back as a `Forbidden` or `Validation` error, and a user who is not signed in gets `Unauthorized`. A query that the database cannot run is logged and comes back as a `Validation` error without its message, which could quote row filters.

`GetByKeyAsync` reads one record by its key, like `GET /{route}/{set}({key})`. The record opens as on the route: the group selection does not narrow it, and [data filters](../features/data-filters.md) that do not apply to details are skipped. Every set it expands is still a list and keeps its list filters.

The answer has the same form as with `QueryAsync` and the same options, but with one row: typed in `Rows`, or in `Shaped` by the route's names if `$select` or `$expand` shape it. `Count` and `Facets` are null. `$select` and `$expand` are the only options:

```csharp
var read = await odata.GetByKeyAsync<Shipment>("rt/odata", "Shipments", id.ToString(), "$expand=containers($select=number),customer", ct);
if (!read.IsSuccess) return read.Error.ToHttpResult(); // NotFound: no such row, or hidden from the user
var shipment = read.Value.Shaped!.Single(); // shipment["containers"]: the containers the user's list filters let through
```

Pass the key's value as text (a Guid, `2`, `DE`; no OData quotes). Rows are cleared and shaped by the same rules as with `QueryAsync`, and an entity with a member that cannot be cleared comes back in `Shaped` here too.

- `NotFound` means that the row does not exist or that the user may not see it.
- A key that cannot be parsed gives a `Validation` error of `key`.
- An option other than `$select`/`$expand` gives a `Validation` error of `query`.
- An expand that the route refuses comes back as `Validation` or `Forbidden`.

If your endpoint answers a `CoworkeeDataTable` (its `DataSource`), pass on the table's facet choice, so that each facet group counts without its own choice, as on the route. Use `ODataQuery.FacetContext` on the client, the `Coworkee-Facets` header on the request, and `FacetContextDto.Decode(header)` and `odata.QueryAsync<T>(route, set, query, facets: true, facetContext, ct)` on the server. Without it, every group counts with the whole filter.

The table asks for its facets in a separate request (`Top = 0`, `Facets = true`, no count) and for its rows without facets. The endpoint has to answer both.

### The model from EF

By convention, the OData model contains every public property with a public setter and a key named `Id` or `{Type}Id`. If you set `Coworkee:OData:ModelFromEntityFramework` to `true` (`CoworkeeODataOptions.ModelFromEntityFramework`), keys and properties come from the EF model of each set's DbContext, including external ones:

- Every entity type that the sets reach through EF navigations gets its EF primary key. A `PackLineId` column next to an inherited `Id` is then a plain property, and `$expand=PackLines` works. (By convention both are key candidates, so the type gets no key and becomes a complex type.)
- Properties that EF maps without a public setter (`public int State { get; private set; }`, a computed column) are in the model and can be filtered, sorted and selected.

Such properties are only added to the types of registered sets, where `Hide` and `HideUnless` reach them. A type reached only through navigations keeps its conventional members (and gets its EF key). The app logs a warning at startup for every property it adds.

The option is off by default because it adds properties that were not in the model before. Before you turn it on, use `Hide` or `HideUnless` for everything users must not see. Properties a set hides stay out.

## Facets

Mark the properties users should filter by:

```csharp
using Nextended.Core.Facets;

public sealed class Product : AuditedEntity, IMultiTenant
{
    [ProvideFacet(Label = "Brand", ValuePath = "BrandId", LabelPath = "Brand.Name", ValueType = typeof(Guid))]
    public Guid BrandId { get; set; }

    public Brand? Brand { get; set; }
}
```

### Facets without attributes

If entities must not have `[ProvideFacet]` (a model copied from another repository), declare their facets in code. With `Coworkee.CodeGen`, you do this in a `CodeGenConfig` class in the entity's assembly ([Configuring in code](../fundamentals/dtos.md#configuring-in-code-fluent)):

```csharp
Facets<Product>(f => f.Facet(x => x.BrandId, o => o.Label("Brand").ValuePath("BrandId").LabelPath("Brand.Name").ValueType<Guid>()));
```

Without the generator, `FacetRegistry.Register(typeof(Product), nameof(Product.BrandId), f => { f.Label = "Brand"; })` (Nextended.Core) does the same at startup. Registrations and attributes are read together (`FacetRegistry.GetFacets`): a registration on a property with `[ProvideFacet]` changes only the values it sets, and a registration on a base type also applies to the derived types. Entities that only have attributes work as before.

You can also set how a facet looks, how its values combine and how they are shown without attributes. `ConfigureFacet` sets what `[FacetBehavior]`, `[FacetDisplay]` and `[CountryCode]` set:

```csharp
services.ConfigureFacet<Shipment>(x => x.LoadingPort, f => f.Display = "port");
services.ConfigureFacet<Shipment>(x => x.OriginCountry, f => { f.Display = FacetDisplayAttribute.Country; f.View = FacetView.Buttons; });
```

`LabelPath` is a Dynamic LINQ expression. If a navigation has the name of one of its keywords (`Parent`, `It`, `Root`, `New`, ...), it needs the `it.` prefix: `LabelPath = "it.Parent.Name"`. Without it the facet query fails. `coworkee entity add` always writes `it.`.

If the request asks for facets with `Prefer: odata.include-annotations="cn.facets"` (or `"*"`, unless the route turns that off), the page contains the facet groups under `@cn.facets`: every option with its label, its count and the OData filter fragment to apply. The counts follow the current filter, as you know it from filters in a shop.

- Enum options have the member name as value and filter (`Status eq 'Shipped'`) and their `[Display]` name as label. `[Flags]` enums list each flag (`Options has 'Express'`).
- Number ranges and dates come with their smallest and largest value and a histogram.
- `[FacetBehavior]` next to `[ProvideFacet]`, or `services.ConfigureFacet<T>(...)`, sets the view and how values combine (*any of*, *all of*, single, with exclusion).
- With the `Coworkee-Facets` header, a group counts without its own choice.

[`CoworkeeDataTable`](../ui/data-table.md#facets) shows the facets in views that fit their values.

### How facets are counted

A filtered set of at most `Coworkee:OData:FacetRowLimit` rows (default 50,000) is read once, with only the members its facets need, and counted in memory. `0` turns this off. It covers:

- list groups of the row's own properties (text, enum, yes/no, whole numbers)
- number and date ranges with their histogram
- the options of [computed properties](#computed-properties) (their filters run in the same read)

The rest stays a database query, one for all list groups together:

- groups whose value or label is read through a navigation (`LabelPath = "it.Customer.Name"`)
- `Guid`, date or decimal values in list groups
- `double` and `float` ranges
- a group the user chose in the `Coworkee-Facets` header (it counts without its own choice)
- every group of a set with more rows than the limit, plus three queries per range there

A list of a few thousand rows then needs three or four statements for its facets instead of one per group, or two or three if the list reads by key.

**The count at the start.** If either limit is on, a facet request starts with one count of the filtered set, which decides both limits. The read then needs no `TOP`. With a `TOP`, SQL Server could plan for rows found early and scan the whole table.

**Keys first.** The read takes the keys of the matching rows first and then their members by key. In a single read under a costly row filter (a tenant scope with an `EXISTS` over millions of rows), SQL Server tested the filter for every row: more than five minutes for 11,772 rows instead of about 3 s. Both reads go through the same row filters, navigation scope and checks as the database queries. A list that is [read by key](#lists-read-by-key) anyway reads the members among its keys at once.

In memory, values are grouped exactly. A case-insensitive collation, such as SQL Server's default, would merge `Red` and `red`.

```json
{ "Coworkee": { "OData": { "FacetRowLimit": 50000 } } }
```

A list that may cover the whole database can skip its facets above a certain size. With `Coworkee:OData:MaxFacetRows` set, a filtered set with more rows gets no facets (an empty list); one count before any facet query checks this. The rows still come, and the client can say why the facets are missing (for example "pick a narrower filter"). `0` (the default) counts the facets of every set.

```json
{ "Coworkee": { "OData": { "MaxFacetRows": 20000 } } }
```

A set can also have its own cap and keep its filters above it. `AddODataEntity<Shipment>("Shipments", permission, o => o.MaxFacetRows(20_000))` counts the facets of a larger filtered set on its first 20,000 rows (by key) and marks every group with `SampleRows` and `TotalRows`. `CoworkeeDataTable` then shows "Filter counts from the first 20,000 of 210,000 rows". A local copy of the set (client entities) counts on all of its rows and therefore asks for the facets of all of them. The server allows that within `FacetRowLimit`.

![Brand facet with counts](../assets/screenshots/products.png){ .shot }

## Row level rules

Some rows are not for everyone. Administrators can add filters per system, tenant, group and role without code; see [layered data filters](../features/data-filters.md).

In code, an entity filter narrows lists, counts, facets and single reads alike:

```csharp
internal sealed class DocumentODataFilter(DocumentVisibility visibility) : IODataEntityFilter<Document>
{
    public Task<IQueryable<Document>> ApplyAsync(IQueryable<Document> query, CancellationToken cancellationToken) =>
        visibility.VisibleAsync(query, cancellationToken);
}

services.AddScoped<IODataEntityFilter<Document>, DocumentODataFilter>();
```

### Child rows follow their parent

Rows that belong to a parent (items of a talk, lines of an order) should be visible exactly when the parent is. You don't have to repeat the parent's filter for that:

```csharp
services.AddODataChildFilter<TalkItem, Talk>(i => i.Talk);
```

An item is shown if its talk is among the visible talks (every `IODataEntityFilter<Talk>`, tenant and soft delete, as `ODataEntityAccess.VisibleAsync<Talk>` returns them). The query uses a subquery on the foreign key, not a join. Items without a talk are hidden. Other filters of the child apply as well.

### Navigations follow their target

A query can reach other rows through navigations: `$expand` (also `[AutoExpand]` navigations, which expand without it), `$filter=Invoices/any(...)`, `$orderby=Customer/Name`, nested `$count`, `$compute`, `/$count`, facets and their labels, filters of exports and `query_data`, global search fields, report fields. They show exactly what the target's own set lists for the user:

- A collection only has the rows that the target's `IODataEntityFilter<T>`s let through, and `any`, `all` and `$count` only see those.
- A single navigation (`Customer`) is `null` if its row is hidden, at every level (`Invoice/Shipment/Customer`), and a collection under a hidden reference is empty.
- `$expand` into a set whose permission the user lacks gets a `403` that names the navigation. In a `$filter`, and behind an `[AutoExpand]` navigation, that set has no rows.
- The target's protected properties (`HideUnless`), hidden members of a shared base and computed properties with a `Permission` stay hidden through the navigation too. A query that names them gets a `403`; expanded rows leave them out.
- A type with row filters but no set of its own gets its filters too.
- A navigation to a base type (`Invoice.Shipment` of type `ShipmentBase`) applies the filters and permissions of every derived set to its rows.
- Facets count the narrowed rows. A facet label read through a navigation (`[ProvideFacet(LabelPath = "it.Customer.Name")]`) shows the key instead of the name if the user may not see that row.
- A facet whose value is read through a navigation into filtered rows (`ValuePath = "Buyer.OrganizationId"`, `"it.Customer.Region"`) groups and counts only the targets the user may see. A row with a hidden target has no value there, just as `$expand` shows `null`. It is left out of that group like a row without a target, and neither its key nor its label appears. Choices in the group combine as usual (*any of* keeps its alternatives).

The filters are applied inside the query, so they must be plain `Where` calls on the query they get. Closures with ids, `EF.Parameter`, subqueries and `AddODataChildFilter` are fine. Two kinds of filters cannot be applied to a navigation: one that does more (`OrderBy`, `Take`, `Join`, a new query), and one that fails on the empty in-memory query it is read from, for example because it asks the database first. `$expand` into such a type gets a `400`, and in a `$filter` the type has no rows.

Other queries are not affected, because only the targets a query actually reaches are checked, once per request. The set's own list still uses the filter as it is. EF query filters of the DbContext (tenant, soft delete) apply to navigations as always.

**What is checked.** The checks run on the query that OData binds, not on its text. Every property and navigation read in `$filter`, `$orderby`, `$compute`, `$apply`, `$select` and `$expand` (nested options too) is checked against the denied members of the type it is read from and of its bases. If it is read through a base type, every derived set is checked as well. So `?+$filter=`, `%20$expand=` and `Featured/ Size` are checked like any other spelling, and a literal such as `'a/Note'` does not count as a property. It does not matter which node reads the member: aggregates over entity sets (`aggregate(Employees(Salary with max as M))`) and options nested in `$expand` are included. A query that the check cannot parse gets a `400` instead of running.

**`$search`.** It looks in the fields an `ISearchable` entity names, otherwise in the fields of the set's [global search](global-search.md) (`AddGlobalSearch<T>(s => s.Fields(...))`), otherwise in every string property. In lists and exports it only matches what the user may read (no `Hide`, no `HideUnless` without the permission). A search field of an `ISearchable` entity (`x => x.FirstName + " " + x.LastName`, `x => x.Note.ToLower()`) is left out if any member it reads is hidden or denied, or is reached through a navigation whose target has row filters or a permission the user lacks.

**Refused with `400`.** Parameter aliases (`$filter=@a gt 5&@a=Size`) are refused, and so is `$apply` through a navigation into rows with row filters or permissions, because a hidden target would make a group of empty values. `$apply` over the set's own properties, or through navigations without such rules, works.

**Facets.** A facet is left out in these cases:

- Its value or label path reads a member that is denied to the user. That can be a property of the row other than the one with `[ProvideFacet]` (`ValuePath = "ManagerId"`) or one behind a navigation (`LabelPath = "it.Customer.Rating"`).
- Its label path is an expression rather than a path, which cannot be checked.
- Its value is read through a navigation (`ValuePath = "it.Customer.Name"`), also through an owned type, and the user may not read the target's set (no permission), or the target's row filters do more than `Where` and cannot apply inside the facet query.
- Its paths were not checked in this way. The group is then missing, but the request does not fail.

Targets with plain row filters only count their visible rows (see above). This includes keys and number or date ranges (`Customer/Id`, the smallest and largest value of the visible targets). Facet groups come from `[ProvideFacet]` on public properties of the entity. A facet through a collection (`it.Lines.Id`) is refused when the model is built.

**Wildcard expand.** `$expand=*($levels=2)` into a set the user may not read comes back empty instead of with a `403`, like an `[AutoExpand]` navigation.

Two things are not covered: code of your own that composes navigations on `ODataEntityAccess.VisibleAsync` without the scope, and the `Title`, `Subtitle`, `Url` and `Thumbnail` functions of the global search (they only see the row's own columns). `ODataNavigationScope.For(services, typeof(T))` gives your own queries the same rules: `await scope.ApplyAsync(query, ct)` narrows every navigation in the query, outside the rows `VisibleAsync` returned.

### Lists read by key

A list first reads the keys of its visible rows. If the user sees at most `Coworkee:OData:KeyedRowLimit` rows of the set (default 50,000), one count and one read of their keys come before anything else. The page, `$count`, `$apply` groups, facets and the pages of a local copy are then read among those keys, with every filter still on (tenant, soft delete, row filters, the navigation scope, `$filter`). `0` turns this off.

A costly row filter (a tenant scope with an `EXISTS` over millions of rows) then only runs once, for the keys. Conditions without a matching index test the listed rows instead of the whole table. An example on SQL Server: 282 of 19,007 visible shipments, filtered by their pickup date, took 39 s to count and 66 s for a page of 25. With their keys first, the request takes about 2.5 s, and a page of 1,000 rows for a local copy takes 2 s instead of 40 s.

These are read without the keys first: a single record (`/odata/Shipments(id)`), a set without a single key of its own, and a set of which the user sees more rows than the limit.

The count is remembered for two minutes per set and partition (user, tenant, client, group selection), and every read of the keys refreshes it. A list request therefore only pays for the read of the keys (about 0.8 s for those 19,007 shipments). The keys themselves are read for every request, so a new row shows at once. The assistant's `query_data` reads by key without the count, because its keys give the total ([the tools of the assistant](../modules/ai.md#tools)).

```json
{ "Coworkee": { "OData": { "KeyedRowLimit": 50000 } } }
```

## Computed properties

A value computed from other columns, or from other tables, is an `ODataComputedProperty` of the set. The database evaluates it, so `$filter`, `$orderby` and `$select` work on it. It is only returned if `$select` names it:

```csharp
internal sealed class ShipmentProperties : IODataComputedPropertySource
{
    private static readonly Expression<Func<Shipment, string>> Display = s => s.Number + " / " + s.HouseBill;

    public IEnumerable<ODataComputedProperty> Properties(ODataEntityRegistry registry) =>
        [new(typeof(Shipment), "Reference", typeof(string), row => ODataComputedProperty.Inline(Display, row))];
}

services.AddSingleton<IODataComputedPropertySource, ShipmentProperties>();
```

```http
GET /odata/Shipments?$select=Id,Reference&$orderby=Reference&$filter=contains(Reference, 'HB-1')
```

An expression over the row's own columns works on every set, also on a set of an [external database](../fundamentals/persistence.md#external-databases). For a subquery on another table, use `ComputedQueryRoot.Of<T>()` as its source; that needs the app's own DbContext.

`Permission` hides the property from users without it, `Exported` makes it an export column, and `Facet` gives it a facet group. A getter-only C# property (`public string Display => ...`) is not a column, and the OData model leaves it out. Use a computed property for such a value.

## Hiding properties

Keep internal fields out of the model, and they are neither returned nor filterable:

```csharp
services.AddODataEntity<Document>("Documents", DocumentPermissions.Documents.View, d => d.BlobKey);
```

`Hide` and `HideUnless` also accept members that a base class declares (`o => o.Hide(s => s.Tags)` with `Tags` on `ShipmentBase`). Usually the EDM gives every set its own copy of the base's members, so they only disappear from this set.

It is different when a navigation points to the base class (`Invoice.Shipment` of type `ShipmentBase`). The EDM then has the base as a separate type that every derived set shares, and a hidden member cannot be removed for one set alone. It stays in the model, but on the set that hides it, it is refused for everyone, like a `HideUnless` property whose permission nobody has. It is not serialized, `$filter`, `$orderby`, `$select` and `$expand` that name it get a `403`, and exports, reports and search leave it out. Other sets of the base keep it. The app logs a warning at startup.

Rows reached through a navigation to the base leave out the hidden properties and navigations of their own set (`Stickers?$expand=Owner($expand=Stickers)` has no stickers on owners whose set hides them).

### Properties behind a permission

Some fields are only for some users, for example salaries for HR. `HideUnless` keeps a property in the model but out of reach of users without the permission:

```csharp
services.AddODataEntity<Employee>("Employees", HrPermissions.Employees.View, o => o
    .Hide(e => e.PasswordResetToken)
    .HideUnless(e => e.Salary, HrPermissions.Salaries)
    .HideUnless(e => e.BirthDate, HrPermissions.PersonalData));
```

For a user without the permission:

- lists and single reads leave the property out (make it nullable in the client's DTO, so it reads as empty and not as `0`);
- `$filter`, `$orderby`, `$select`, `$expand`, `$apply`, `$compute` and facet filters that name it get a `403`, also through a navigation (`Manager/Salary`);
- its facet group is left out;
- exports leave the column out and refuse filters on it;
- reports neither list the field nor group, aggregate or filter by it;
- the global search does not match on it (a `Title` or `Subtitle` function of your own must not show it either);
- the assistant's `list_data_sets` and `query_data` neither list nor return nor filter it;
- the entity history leaves its changes out and a restore does not touch it;
- webhooks of an endpoint whose owner lacks the permission leave it out.

The check is per permission, not per row. The audit log for administrators (`Audit.View`) still shows every change.

## Query limits

`$top` is capped at `Coworkee:OData:MaxTop` (default 1000). OData's other query limits are options of `Coworkee:OData` too. They apply wherever the library reads a caller's query:

- the entity sets on every route, `IODataQueries` and exports
- `query_data` (MCP and the assistant)
- facet filters (`FacetResponse.FilterAsync`) and row filters of code (`ODataEntityAccess.FilteredAsync`, e.g. mail recipients)
- reports, including computed sources

If your own code parses options, check them with `ODataLimits.Check(options, services)`.

| Option | Default | Limits |
|---|---|---|
| `MaxTop` | 1000 | rows of one page (`$top`) |
| `MaxNodeCount` | 100 | nodes of `$filter` and `$orderby` (each operator, property, literal and function call); a search that combines `contains` over 20 fields with `or` exceeds 100 |
| `MaxAnyAllExpressionDepth` | 1 | nested `any`/`all` |
| `MaxExpansionDepth` | 2 | nested `$expand`; 0 allows any depth |
| `MaxOrderByNodeCount` | 5 | properties in `$orderby` |

```json
{ "Coworkee": { "OData": { "MaxNodeCount": 200, "MaxExpansionDepth": 3 } } }
```

With values below 1 (below 0 for `MaxExpansionDepth`), the app does not start. Raise the limits only as far as a client needs, because larger limits let every user send more expensive queries. If the clients of one set send long filters (a dashboard that combines many chosen values with `or`), give that set its own node limit instead of raising it for every set:

```csharp
services.AddODataEntity<Shipment>("Shipments", ShippingPermissions.Shipments.View, o => o.MaxNodeCount(1000));
```

It applies wherever that set's queries are checked: its routes (`/odata` and every [route with other names](#routes-with-other-names)), `IODataQueries`, exports, facet filters, row filters of code and `query_data`. For checks of your own, `ODataLimits.Settings(services, entityType)` returns the limits of a set's rows, including its own node limit. A value below 1 throws at registration.

## From the Blazor client

`IODataClient` builds the URL and reads values, count and facets:

```csharp
var page = await odata.QueryAsync<BrandDto>("Brands", new ODataQuery { OrderBy = "Name", Top = 1000, Count = false });
```

The BFF forwards `/odata` to the API with the user's token.

OData writes enums by name (`"Status":"Shipped"`, `[Flags]` as `"Red, Blue"`). `IODataClient`, `ApiClientBase`, the [application service](application-services.md) proxies, [client entities](../ui/client-entities.md) and `Coworkee.Client` read and write JSON with `CoworkeeJson.Web` (namespace `Coworkee.Contracts`). These are the web defaults plus `JsonStringEnumConverter`, so both names and numbers can be read into plain and `[Flags]` enums. Derive your own options from it (`new JsonSerializerOptions(CoworkeeJson.Web) { WriteIndented = true }`); the shared instance is read-only.

## Client entities

If you mark an entity with `[ClientEntity]`, Blazor clients keep a copy of its set and query it locally; see [Client entities](../ui/client-entities.md).

## Export and import

You can export every entity set as Excel, CSV or JSON with the list's `$filter`, `$search` and `$orderby`. `AddODataImport` makes a set importable through a wizard with column mapping, preview, upsert, dry run, background jobs and undo:

```http
GET /api/v1/data/Products/export?format=csv&$filter=Rate gt 10&$orderby=Name
```

```csharp
services.AddODataImport("Brands", (Guid? id, AddEditBrandRequest row) => new AddEditBrandCommand(id, row));
```

![Import result](../assets/screenshots/import.png){ .shot }

For details, see [Import and export](import-export.md).
