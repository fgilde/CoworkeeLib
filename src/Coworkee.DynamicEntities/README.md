# Coworkee.DynamicEntities

Dynamic entities for Coworkee apps: an administrator defines a schema at runtime (groups, typed properties, versions, references and "belongs to"),
and its records are an entity set like those of a compiled entity: OData, permissions per schema, tenants, audit trail, realtime, import and export.

```csharp
[DependsOn(typeof(CoworkeeDynamicEntitiesModule))]
public sealed class AppModule : CoworkeeModule;
```

The module brings the tables `cw.DynamicSchemas`, `cw.DynamicSchemaVersions`, `cw.DynamicEntityStates` and `cw.DynamicSchemaJobs` into the app's
model; add a migration after you add the module. The tables of the records (schema `dyn`) are created when a schema is published.

## Install

```bash
dotnet add package Coworkee.DynamicEntities
```
