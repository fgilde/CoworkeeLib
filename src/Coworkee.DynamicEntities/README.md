# Coworkee.DynamicEntities

Dynamic entities for Coworkee apps: an administrator defines a schema at runtime (groups, typed properties, versions, references and "belongs to"),
and its records are an entity set like those of a compiled entity: OData, permissions per schema, tenants, audit trail, realtime, import and export.

```csharp
[DependsOn(typeof(CoworkeeDynamicEntitiesModule))]
public sealed class AppModule : CoworkeeModule;
```

The module brings the tables `cw.DynamicSchemas`, `cw.DynamicSchemaVersions`, `cw.DynamicEntityStates` and `cw.DynamicSchemaJobs` into the app's
model; add a migration after you add the module. The tables of the records (schema `dyn`) are created when a schema is published.

## Versions and "belongs to"

A record keeps the version of its schema it was saved with until it is raised (`POST /api/v1/dynamic/{set}/{id}/raise`, a preview under
`raise-preview`). A record that belongs to another one is raised with that one, and so is everything under a record, at every level. The
owner's rights cover what belongs to it: Edit on the owner's set raises its children, Delete on it deletes them (softly), also records of sets
the user cannot see. The preview names only the sets the user sees. A record the new version refuses stays on its version; the owner can be
raised again once it fits (`DynamicRecordDto.Behind` says whether a raise changes something). A value in a property that a formula computes in
the new version stays as it is.

## Developer API

`IDynamicEntities` (scoped) reads and writes records in code of the app:

```csharp
var moves = dynamicEntities.Set("Moves");                       // the entity set or the key of the schema
var move = await moves.FindAsync(id);                            // null when the user may not see it
var number = move!.GetValue<string>("Number");
await moves.UpdateAsync(id, r => r.SetValue("Status", "Done")); // sends only what changed
var created = await moves.CreateAsync(new { Number = "M-2", Customer = customerId });
await moves.DeleteAsync(created);

var open = await moves.Query().Where("Status == @0", "Open").OrderBy("Number desc").Take(10).ToListAsync();

public sealed record Move(string Number, DateOnly? Date, decimal? Volume);
var big = await dynamicEntities.Set<Move>("Moves").Query().Where(m => m.Volume > 10).ToListAsync();   // SQL

dynamic d = move.AsDynamic();                                    // d.Number, d.Status = "Done"
var values = DynamicRecords.From(dynamicEntities.Schema("Moves")!, someObjectOrDictionaryOrJson);
using var subscription = entityEvents.Subscribe("Moves", (change, ct) => ...);
```

- **Who acts.** Everything acts as the current user (`ICurrentUser`): in a request the signed-in user; in a seed contributor the system with
  every permission in the seed's tenant; in a background job the user and tenant the job runs as. Reads need View of the set and see the rows
  that user sees (tenant, the schema's tenants, data filters, "belongs to"); the values of a found record are all its values (a read
  permission of a property is not applied in code). Writes go through the record commands: validation by the record's version, Create, Edit
  or Delete of the set, a property's write permission, audit trail, realtime, webhooks. A refused write throws `DynamicRecordException` with
  the command's errors (`Errors[0].Code`, e.g. `dynamic.required`, `auth.forbidden`, `dynamic.set_not_found`). A record needs a tenant: without
  one, a create is refused.
- **`Where(string)`** is System.Linq.Dynamic.Core over the members of the record type: a reference is its key (`CustomerId`), money's currency
  `PriceCurrency`; a property named like a word of that syntax (`Parent`, `It`, `Root`) is written `it.Parent`.
- **Typed views** (`Set<T>`) map the settable properties of `T`, or the parameters of its constructor, by name to the members of the current
  version (`Id` optional, a reference is its key as `Guid?`, the types as the schema has them: `decimal?` for numbers and money, `long?` for
  integers, `DateOnly?`, `DateTimeOffset?`, `bool?`, `string`). The first use throws `InvalidOperationException` naming every property the
  schema lacks or whose type does not fit. `Query()` starts synchronously (it waits for the permission and the data filters).
- **`Schema(keyOrSet)`** answers the schema as this host serves it, with every property.

## Schemas declared in code

```csharp
services.AddDynamicEntities(o => o
    .Schema("Customer", s =>
    {
        s.EntitySet("Customers").Title("en", "Customer").Title("de", "Kunde").DisplayTemplate("{{Name}}");
        s.Text("Name").Required().Searchable();
    })
    .Schema("Move", s =>
    {
        s.EntitySet("Moves").DisplayTemplate("{{Number}} - {{Customer.Name}}").GroupingStyle(DynamicGroupingStyle.Tabs)
            .PermissionMode(DynamicPermissionMode.Owner);   // the moves follow the permissions of their customer
        s.Group("Main", ("en", "Main"), ("de", "Allgemein")).Group("Cargo");
        s.Text("Number").Required().Unique().InGroup("Main");
        s.Reference("Customer", "Customer").BelongsTo().Required().InGroup("Main");
        s.Choice("Status", "Open", "Done").Choice("Done", "de", "Erledigt").Default("Open").Facet(FacetMode.Values).InGroup("Main");
        s.Number("Volume").Min(0).InGroup("Cargo");
    }));
```

Call it where the migrations see it too: a module of the app (its `ConfigureServices`), not only the api's `Program.cs`. A schema refers only
to schemas declared before it or already published. The property ids are a hash of key and name, the same on every installation.

The seed contributor `CodeSchemaSync` (order -100, once per run, without the seed's transaction) publishes them. The migrations run the seed
contributors after `MigrateAsync`, so the tables `cw.DynamicSchemas` and the others exist by then. A schema the database lacks is created and
published as version 1 (`Source = Code`). A changed declaration publishes the next version; titles or order alone change the current version.
A declared property that is gone from the code or has another type stops the seed with a message that names the schema and the property, and
nothing is written: keep the property and declare a new one. A schema of that key made in the admin UI stops the seed too. In the admin UI
the properties declared in code cannot be removed or retyped (`dynamic.declared_in_code`); properties and groups added there stay when the code
changes.

## Install

```bash
dotnet add package Coworkee.DynamicEntities
```

## Documentation

- [Dynamic entities](https://framework.coworkee.de/modules/dynamic-entities/): schemas, versions, "belongs to", permissions, what works with
  dynamic sets today, the developer API, schemas in code, operations and limits
- [All packages](https://framework.coworkee.de/reference/packages/)

The template brings demo schemas (Customer, Move) with `coworkee new MyApp --dynamic-entities` (samples on).
