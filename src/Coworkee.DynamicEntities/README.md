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

## Install

```bash
dotnet add package Coworkee.DynamicEntities
```
