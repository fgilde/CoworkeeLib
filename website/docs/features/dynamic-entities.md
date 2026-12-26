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

This is the whole setup, plus one migration for the schema tables. For a new app, use the template option `--dynamic-entities` (it needs the files module); for an existing one, run `coworkee add files dynamicEntities`. Administrators then define **schemas** under *Administration → System → Schemas*: customers, moves, cases, devices, with groups and typed properties. Publishing a schema makes it an entity set like one written in C#, on every replica, without a restart.

![The schemas of an app: title, key, entity set, version, records, from code](../assets/screenshots/dynamic-entities-schemas-light.webp){ .shot loading=lazy }

## Drafts and versions

Changes to a schema are collected in a draft. *Publish* first shows what will change: new columns, values that are converted, and the records affected. Every time you publish, a new version is created. Records keep the version they were saved with until someone raises them to the new one. A record that belongs to another one is raised together with it.

![The publish preview: changes, new columns, records](../assets/screenshots/dynamic-entities-publish-dark.webp){ .shot loading=lazy }

## Records like any other entity

Each published schema has its own table and comes with:

- OData with filters, facets and export, and the permissions `Dynamic.<Key>.View/Create/Edit/Delete`
- tenants, data filters and realtime
- import and export
- a list under `/data/<Set>`, an edit dialog and a page per record

A move can **belong to** its customer. The customer's page then shows its moves in a tab, and deleting the customer deletes them too. With the permission mode *Owner*, everyone who can see the customer can see its moves.

![A customer with its moves in a tab, and Raise version](../assets/screenshots/dynamic-entities-detail-light.webp){ .shot loading=lazy }

The record page also has the *History* of the record (who changed what, restore an earlier state), a tab with the attachments of each Files property, and *Download as…* for document templates.

![The history of a move: every change with author and time](../assets/screenshots/dynamic-entities-history-light.webp){ .shot loading=lazy }

![The papers of a move in its Files tab](../assets/screenshots/dynamic-entities-files-dark.webp){ .shot loading=lazy }

## Value lists, formulas, time series

Properties can take their values from **value lists** (countries, move types). The values have attributes, either fixed or per period: the VAT rate of a country, or the price per m³ of a move type from January.

A property with a **formula** is computed before every save and live in the edit dialog, for example `round({Volume} * {Type.Rate}, 2)`, `{Customer.Name}` or `sum(children("Positions").Amount)`. `const("Rate")` reads a constant with the value that is valid on that day.

A **time series** holds a number per month between two dates of the record. When a list or a constant changes, a job recomputes the records that use it.

![The edit dialog computes the estimate while the user types](../assets/screenshots/dynamic-entities-formula-light.webp){ .shot loading=lazy }

![A value list with a price per period](../assets/screenshots/dynamic-entities-value-lists-dark.webp){ .shot loading=lazy }

![Planned revenue per month with its sum](../assets/screenshots/dynamic-entities-time-series-dark.webp){ .shot loading=lazy }

## Dynamic entities in code

Your code reads and writes the same records through `IDynamicEntities` (`Set("Moves").CreateAsync(new { Number = "M-2", Customer = id })`, typed views with LINQ to SQL). An app can also declare schemas in code (`AddDynamicEntities(o => o.Schema("Customer", ...))`), and the migrations publish them. The template's demo has two of them, DemoCustomer and DemoMove (the names avoid a clash with entities of the app), with three customers and eight moves, a value list of move types and a computed estimate.

The types, versions, permissions, the developer API, what works with dynamic sets today and the limits are described in detail in the module reference: [Dynamic entities](../modules/dynamic-entities.md).
