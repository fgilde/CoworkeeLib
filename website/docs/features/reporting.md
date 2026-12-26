---
title: "Dashboards and reporting for Blazor apps"
description: "Self-service dashboards for Blazor and ASP.NET Core: a drag and drop designer, KPIs, charts and pivots over your OData sets, cross filters and SQL-side aggregation."
---

# Reporting and dashboards

```csharp
[DependsOn(typeof(CoworkeeReportingModule))]
public sealed class MyAppDatabaseModule : CoworkeeModule;

builder.Services.AddCoworkeeReporting(baseAddress, reports => reports
    .DrillDown("SalesOrders", "sales/orders"));
```

This is the whole setup, plus one migration for the module's tables, `cw.Reports`, `cw.ReportFavorites`, `cw.ReportSubscriptions` and `cw.DashboardReports`. The module depends on the mailing module, which sends the subscriptions. New apps from the template already have it, because `--reports` is on by default.

Users get pages under `/reports` where they build dashboards from the entity sets you registered for OData:

```csharp
services.AddODataEntity<SalesOrder>("SalesOrders", SalesPermissions.Orders.View);
```

You need no second data model and no export job. Fields come from the EDM, so a property you hid from OData is not offered in a report either. A report reads the same rows as the OData list, with the tenant filter and every row filter applied. A user without the permission for one set sees an error on its widgets, and the rest of the dashboard works.

![The sales overview of the demo app: four KPIs with trend, revenue by month and orders by status](../assets/screenshots/reporting-overview-light.webp){ .shot loading=lazy }

## Aggregated in SQL

A widget sends a small query model to `POST /api/v1/reports/query`, never an expression:

```json
{
  "entitySet": "SalesOrders",
  "filter": "Region eq 'Nord' and Total gt 100",
  "groupBy": { "field": "OrderDate", "bucket": "Month" },
  "aggregates": [ { "function": "Sum", "field": "Total" }, { "function": "Count" } ],
  "top": 10
}
```

The server checks each field against the source, builds `GroupBy` and `Select` as expression trees and leaves the SQL to EF Core, on PostgreSQL, SQL Server and SQLite alike. A query can have up to two group fields (dates by day, week, month, quarter or year), up to 8 values from `Count`, `Sum`, `Average`, `Min`, `Max` and `DistinctCount`, and at most 5,000 groups.

Measured on the demo's 100,000 sales orders (Postgres, warm): count by status 9 ms, sum by month 29 ms, count by week 55 ms, region by channel 23 ms, top 10 customers with join 30 ms, four KPI values 58 ms.

**Status:** reports have no version history, no public link and no map widget yet. On SQLite, date buckets on `DateTimeOffset` fields work for the app's own DbContext (computed in UTC from the stored number); on an [external DbContext](../fundamentals/persistence.md#external-databases) they are refused.

## Designer, cross filter and drill-down

![Report designer in edit mode with the settings of a bar chart open](../assets/screenshots/reporting-designer-dark.webp){ .shot loading=lazy }

The grid is based on GridStack and has 12 columns, on phones one. In edit mode you drag widgets by the title, resize them at the edges and set up each one in the side panel; it redraws while you type. Undo covers everything until you save.

The widget types are a KPI with trend and target, charts (bar, line, area, pie, donut, scatter, radar, treemap, heatmap, chips and a few variants), a scrolling table, the full `CoworkeeDataTable`, a pivot, and Markdown, image or embedded page for the text around the numbers. Colours follow the MudBlazor theme, dark mode included.

Each group comes back from the server with an OData filter for exactly its rows. When you click a bar or a pie slice, this filter also applies to the other widgets on the same set. *Open the data* opens the page you registered with `DrillDown`, already filtered to the rows behind the number.

A report is private, or it is shared with roles, with groups (their members and those of the groups above; a group selection narrows the list) or with the tenant (`Reports.Share`). Others can duplicate it, but only the owner can change it. A saved change reaches everyone who has the report open. You can export a report as PNG or, through the print dialog, as PDF, and each widget as CSV or Excel.

## Filters across data sets

If a report mixes data sets (an order set and two computed sources with the same shipment fields), they are filtered together. A facet chosen in the filter bar applies to every widget whose set has a field with the **same path and the same kind** (`ReportFieldKind`). The OData clause is reused as it is, so the sets must use the same name for the field.

A facet that two sets share is shown once, at the first set. A field whose kind differs between the sets is not shared and is shown per set (this is logged once at information level). A click on a bar or slice works the same way: it narrows the widgets of other sets that have the grouped field. Subscription mails use the same rule (`ReportFilters.For(query, definition, fields, today, fieldsOf)`, `ReportFilters.Applying(values, entitySet, fieldsOf)`).

```csharp
// "TransportMode eq 'Air'" chosen on Orders also narrows a Costs widget whose set has TransportMode
var values = definition.Filters; // ReportFilterValue(..., Field: "TransportMode")
var applying = ReportFilters.Applying(values, "Costs", set => fieldsOfSet(set));
```

Stored definitions without `Field` keep working. In that case the group key is used as the path.

The facet counts also depend on each other, even across data sets. The counts of a group in the filter bar take into account every other facet chosen on its set, the facets of other sets that apply to it (same rule as for the widgets) and the cross filters from clicks, but never the group's own choice. If you choose "North" in one group, only the carriers that exist in the north are left, and a facet chosen at the first set narrows the counts of the second. A group without a field is shared by its key, in the bar and in the filter (the same fallback as for stored values without `Field`).

## Date field

If a report has several date fields (an ETA and an ETD), users can choose one in the filter bar, left of the date range. `DateFields` lists the paths. The first is the default the widgets are designed with; with fewer than two there is no choice.

The chosen field is used for the date range and the date grouping of every widget that uses the default (`ReportViews.WithDateField(widget, defaultField, chosen)`: `DateField` and a `GroupBy`/`SplitBy` on that field, buckets stay). It is remembered per user and report under `ReportViews.DateKey(reportId)`. Widgets bound to another date stay as they are.

`RequireDate` on a widget query leaves out rows without a value in its date field (`{DateField} ne null`), so a widget grouped by month does not show an empty group. It follows the chosen field.

```json
{
  "dateFields": ["Eta", "Etd"],
  "widgets": [
    { "id": "perMonth", "type": "Chart",
      "query": { "entitySet": "Shipments", "dateField": "Eta", "requireDate": true,
                 "groupBy": { "field": "Eta", "bucket": "Month" } } }
  ]
}
```

In the designer you find this under "Report settings" as "Date fields to choose from". It offers the date fields of the data sets the widgets use. The order in which you choose them is the order in the filter bar, and the first is the default. A widget with a date field has the switch "Only rows with a date".

A definition that names a date field no data set has (or one that is not a date) is refused when it is saved.

## Filter bar fields

With `FacetFields` you choose the groups of the filter bar and their order. Each entry is a field path. If the set has a facet on that field, it shows as usual. A field without a facet gets its values from a report query (grouped by the field, count, the first 1000), and its counts depend on the other choices as in any group.

Such a value becomes a normal report filter with the field's path, so it also applies to other sets with that field. If a set does not have a field, the field is skipped for that set. An empty list shows every facet. Unknown fields are refused when the report is saved.

In the designer you choose and order the fields under "Report settings" in "Filter bar fields". A field whose values cannot be loaded stays in the bar with the hint "Values not available" (and is logged as a warning) instead of disappearing.

```json
{ "facetFields": ["Region", "Carrier", "Status"] }
```

## More reporting features

- **[Subscriptions by mail](../modules/reporting.md#subscriptions-by-mail):** *Subscribe by mail* sends a report daily, weekly or monthly at a time of a time zone, with KPIs, the first rows of each widget and an Excel workbook. It runs as the subscriber, so the same permissions and row filters apply.
- **[Thresholds](../modules/reporting.md#thresholds)** color KPI values, gauges, pivot cells, a table column and bars by value range, with an icon and a label.
- **[Switches for viewers](../modules/reporting.md#switches-for-viewers):** alternative values and groupings that viewers pick in the widget header, kept per user, without changing the report.
- **[Create with AI](../modules/reporting.md#create-a-report-with-ai):** *Create with AI* and *Ask AI to change this report* turn a prompt into a report definition. It is checked as if you saved it and opens unsaved in the designer. The assistant can do the same with the tool `generate_report`.
- **[Own data sources](../modules/reporting.md#own-data-sources):** `AddReportSource<T>` adds rows of a plain type (a database query or a list) next to the entity sets.
- **[A report as dashboard](../modules/reporting.md#a-report-as-dashboard):** every user can make a report their dashboard, and users with `Reports.Dashboard` can make one the tenant's default.
- A widget can have `AppData`: JSON that an app or a second client stores with it. Reporting neither reads nor changes it.

## The sales report of the demo, step by step

The demo app comes with three reports. The pictures below are all from *Sales overview*, which reads the 100,000 sales orders.

![The reports list with three reports and the filters All, Favorites, Mine and Shared with me](../assets/screenshots/reporting-list-dark.webp){ .shot loading=lazy }

`/reports` lists every report the user may open. Each card says who made it, who it is shared with, how many widgets it has and which entity sets it reads. With *Import* you add a report that was exported as JSON from another installation.

![Edit mode: the bar chart is selected and its settings panel is open on the right](../assets/screenshots/reporting-designer-light.webp){ .shot loading=lazy }

In edit mode every widget has a handle to drag it and a settings button. The panel on the right contains the whole definition of *Revenue by region and channel*: source *Sales orders*, grouped by region, one series per channel, the sum of `Total`, and the date field that the report's *Last 12 months* applies to. When you pick another group field, the chart redraws right away; nothing is stored until *Save*.

![After a click on the Nord bar the pivot shows only Nord and the top customers change](../assets/screenshots/reporting-cross-filter-dark.webp){ .shot loading=lazy }

Here the *Nord* bar was clicked. The pivot below has only one row left, the top 10 are now customers from Nord, and orders per week drop to around 130. A second click on the bar removes the filter.

![The sales orders page opened from the widget, with a Report chip above the table](../assets/screenshots/reporting-drill-down-dark.webp){ .shot loading=lazy }

*Open the data* in the widget menu takes you to the sales orders page. The chip *Report: Revenue by region and channel* stands for the widget's filter, so the table and the facet counts on the left show the 33,050 orders of the last twelve months instead of all 100,000. Remove the chip to see everything again.

![The Latest orders widget switched from table to cards](../assets/screenshots/reporting-table-light.webp){ .shot loading=lazy }

*Latest orders* is the same data table as on the list pages. The buttons in its header switch the view, here from rows to cards; sorting and columns work as on any other table.

![Pivot of orders by region and status with totals](../assets/screenshots/reporting-pivot-light.webp){ .shot loading=lazy }

The pivot puts regions in rows and statuses in columns, with totals at the end of each row and column. The biggest values get a darker cell, which is why *Delivered* stands out.

![The report on a phone: one widget per row](../assets/screenshots/reporting-phone-light.webp){ .shot loading=lazy width=300 }

On a phone the grid has one column and the widgets follow the order of the desktop layout.

Reference: [Reporting](../modules/reporting.md), [OData](../web/odata.md), [Query builder](../ui/query-builder.md).
