---
title: "Dynamic entities for Blazor apps"
description: "Administrators define new kinds of records while a .NET app runs: typed properties, groups, versions, 'belongs to', value lists, formulas and time series; each schema becomes an OData entity set with permissions, tenants, lists, dialogs, record pages, history and files, without a release."
---

# Dynamic entities

```csharp
[DependsOn(typeof(CoworkeeDynamicEntitiesModule))]
public sealed class MyAppDatabaseModule : CoworkeeModule;

builder.Services.AddCoworkeeDynamicEntities(baseAddress);
```

That is the setup (plus one migration for the schema tables). In a new app it is the template option `--dynamic-entities` (needs the files), in an existing one `coworkee add files dynamicEntities`. Administrators then define **schemas** under *Administration → System → Schemas*: customers, moves, cases, devices, with groups and typed properties. Publishing a schema makes it an entity set like one written in C#, on every replica, without a restart.

![The schemas of an app: title, key, entity set, version, records, from code](../assets/screenshots/dynamic-entities-schemas-light.webp){ .shot loading=lazy }

## Define, publish, raise

Changes collect in a draft; *Publish* shows first what changes: new columns, values that convert, records affected. Every publish is a version; records keep the version they were saved with until they are raised, and a record that belongs to another is raised with it.

![The publish preview: changes, new columns, records](../assets/screenshots/dynamic-entities-publish-dark.webp){ .shot loading=lazy }

## Records like any other entity

Each published schema has its own table, OData with filters, facets and export, permissions `Dynamic.<Key>.View/Create/Edit/Delete`, tenants and data filters, realtime, import and export, a list under `/data/<Set>`, an edit dialog and a page per record. A move can **belong to** its customer: the customer's page shows its moves in a tab, deleting the customer deletes them, and with the permission mode *Owner* whoever sees the customer sees its moves.

![A customer with its moves in a tab, and Raise version](../assets/screenshots/dynamic-entities-detail-light.webp){ .shot loading=lazy }

The record page also has the *History* of the record (who changed what, restore an earlier state), a tab per Files property for its attachments, and *Download as…* for document templates.

![The history of a move: every change with author and time](../assets/screenshots/dynamic-entities-history-light.webp){ .shot loading=lazy }

![The papers of a move in its Files tab](../assets/screenshots/dynamic-entities-files-dark.webp){ .shot loading=lazy }

## Value lists, formulas, time series

Properties choose from **value lists** (countries, move types) whose values carry attributes, plain or per period: the VAT rate of a country, the price per m³ of a move type from January. A property with a **formula** is computed before every save and live in the edit dialog: `round({Volume} * {Type.Rate}, 2)`, `{Customer.Name}`, `sum(children("Positions").Amount)`, `const("Rate")` for a constant valid on the day. A **time series** holds a number per month between two dates of the record. Changing a list or a constant computes the records that read it again, as a job.

![The edit dialog computes the estimate while the user types](../assets/screenshots/dynamic-entities-formula-light.webp){ .shot loading=lazy }

![A value list with a price per period](../assets/screenshots/dynamic-entities-value-lists-dark.webp){ .shot loading=lazy }

![Planned revenue per month with its sum](../assets/screenshots/dynamic-entities-time-series-dark.webp){ .shot loading=lazy }

## From code too

Code reads and writes the same records through `IDynamicEntities` (`Set("Moves").CreateAsync(new { Number = "M-2", Customer = id })`, typed views with LINQ to SQL), and an app can declare schemas in code (`AddDynamicEntities(o => o.Schema("Customer", ...))`), which the migrations publish. The template's demo brings two of them, DemoCustomer and DemoMove (named so that they never meet an entity of the app), with three customers and eight moves, a value list of move types and a computed estimate.

Everything in detail, with the types, versions, permissions, what works with dynamic sets today, the developer API and the limits: [Dynamic entities](../modules/dynamic-entities.md).
