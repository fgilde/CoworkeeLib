# Reporting

`Coworkee.Reporting` (server) and `Coworkee.Client.Blazor.Reporting` (client) add dashboards over the OData entity sets of your app. Users arrange widgets on a grid, filter them together, click a bar to narrow the rest and share the result with roles, groups or the whole tenant. Every number is aggregated by the database, so a dashboard over 100,000 rows answers in a few milliseconds.

![A sales dashboard with KPIs, charts, a pivot and a table](../assets/screenshots/reporting-dashboard.png){ .shot }

## Setup

```csharp
// API: the module brings tables, endpoints, permissions and live updates
[DependsOn(typeof(CoworkeeReportingModule))]
public sealed class MyAppDatabaseModule : CoworkeeModule;
```

```csharp
// WebAssembly client: pages under /reports and the "Reports" navigation entry
builder.Services.AddCoworkeeReporting(baseAddress, reports => reports
    .DrillDown("SalesOrders", "sales/orders")      // "Open the data" lands on your page with the widget's filter
    .DrillDown("Products", "catalog/products"));
```

Add `typeof(Coworkee.Client.Blazor.Reporting.ReportingOptions).Assembly` to the router's `AdditionalAssemblies` (in `Routes.razor` and in `AddAdditionalAssemblies` of the web host) and create a migration for the tables `cw.Reports`, `cw.ReportFavorites`, `cw.DashboardReports` and `cw.ReportSubscriptions`. The module depends on the [mailing module](mailing.md) (subscription mails), which brings `cw.OutgoingMailAttachments`. New apps get all of this with the template option `--reports` (on by default).

## Reports in another app

A second client (a customer portal next to the internal app) can host the reports with its own path and look, or render `ReportPage` inside a page of its own:

```csharp
builder.Services.AddCoworkeeReporting(baseAddress, reports =>
{
    reports.BasePath = "dynamic-reports";   // /reports belongs to something else in this app
    reports.Dashboards = false;             // no Coworkee home page: no "Set as my dashboard"
    reports.Subscriptions = false;          // no subscriptions page here: no "Subscribe by mail"
    reports.DataPages = false;              // drill down only to pages registered with DrillDown
    reports.Colors = ["#002C61", "#00B6E8", "#D3D800", "#E89A00"];   // series colours instead of the theme's
    reports.ConfigureChart = (chart, widget) =>                       // every chart's ApexCharts options, last
    {
        chart.Grid!.StrokeDashArray = 0;
        chart.PlotOptions!.Bar!.BorderRadius = 0;
    };
});
```

```razor
@page "/dynamic-reports/{Id:guid}"
@* the library page inside the app's page; AllowEdit="false" keeps it read-only, also for its owner *@
<ReportPage Id="Id" AllowEdit="_canEdit" />
```

`BasePath` changes the routes of the library pages, the links between them (back to the list, a new or duplicated report, the subscriptions) and the navigation entry. A widget's own palette still wins over `Colors`.

## Your entity sets as data sources

Reports use what you already registered for OData, nothing else:

```csharp
services.AddODataEntity<SalesOrder>("SalesOrders", SalesPermissions.Orders.View);
services.AddODataEntity<Customer>("Customers", SalesPermissions.Orders.View);
```

- **Fields** come from the EDM: properties hidden with `AddODataEntity(..., o => o.Hide(...))` never show up, neither as field nor in a filter; those behind `HideUnless(..., permission)` only for users with that permission.
- **Navigation** properties to another registered set add its fields, e.g. `Customer/Name`; the user needs the permission of that set too, and its row filters apply: a customer the user may not see counts as empty (`null`), never under its name.
- **Labels** come from `[ProvideFacet(Label = ...)]`, `[Display(Name = ...)]` or the property name; enum members show their `[Display]` names.
- **Rows** are the ones the OData list returns: tenant filter, soft delete and every `IODataEntityFilter<T>` apply. A user without the set's permission gets a 403 for widgets on it, the rest of the report still works.
- Entities with `[Realtime]` refresh open dashboards when their rows change.

`GET /api/v1/reports/sources` lists the sets and fields the signed-in user may use.

## Own data sources

Some numbers are no rows of one table: headcount per month from hire and exit dates, turnover or sick rate per month, overtime per department, training compliance. Register them as a source with a plain row type; reports list it after the entity sets (marked with a sum icon) and aggregate its rows like those of a set:

```csharp
public sealed record HeadcountRow(
    DateOnly Month,
    string Department,
    [property: DisplayName("Employees")] int Headcount,
    int Hires,
    int Exits);

services.AddReportSource<HeadcountRow>("HeadcountByMonth", "Headcount by month", HrPermissions.Reports,
    async (context, cancellationToken) =>
    {
        // the employees the user may read: tenant, soft delete and the set's row filters apply
        var employees = await ODataEntityAccess.VisibleAsync<Employee>(context.Services, cancellationToken);
        var from = context.DateFrom ?? new DateOnly(DateTime.Today.Year - 1, 1, 1);
        var to = context.DateTo ?? DateOnly.FromDateTime(DateTime.Today).AddDays(1);
        var people = await employees
            .Where(e => e.HireDate < to && (e.ExitDate == null || e.ExitDate >= from))
            .Select(e => new { e.HireDate, e.ExitDate, Department = e.Department!.Name })
            .ToListAsync(cancellationToken);

        var rows = new List<HeadcountRow>();
        for (var month = new DateOnly(from.Year, from.Month, 1); month < to; month = month.AddMonths(1))
        {
            var end = month.AddMonths(1);
            rows.AddRange(people.GroupBy(p => p.Department).Select(g => new HeadcountRow(month, g.Key,
                g.Count(p => p.HireDate < end && (p.ExitDate is not { } exit || exit >= end)),
                g.Count(p => p.HireDate >= month && p.HireDate < end),
                g.Count(p => p.ExitDate >= month && p.ExitDate < end))));
        }

        return rows;
    });
```

- **Fields** are the simple public properties of the row type (text, numbers, dates, booleans, enums, GUIDs), labelled like those of entity sets (`[Display]`, `[DisplayName]`, `[ProvideFacet(Label = ...)]`, `[Display]` names of enum members). The name must not be the name of an OData set.
- **Permission** works like the one of a set: without it the source is not listed and its queries answer 403. The rows are what your function returns, so it applies row rules itself, e.g. through `ODataEntityAccess.VisibleAsync<T>` or the current user from `context.Services`.
- **Context**: `context.Services` are the services of the request. `DateFrom`/`DateTo` are the bounds a date field gets in the widget's filter (the report's date range sends `Month ge 2026-01-01 and Month lt 2026-04-01`), so the source computes only those months. They are a hint: the filter still applies to the rows the source returns.
- **Aggregation**: the widget's filter (OData `$filter`, parsed against the row type), group by with date buckets, the values and top work as for sets. A list is aggregated in memory; return an `IQueryable` of the database (the `Task<IEnumerable<T>>` takes it) and the database aggregates it. A synchronous overload `AddReportSource<T>(name, label, permission, context => rows)` exists too.
- Values that are a stock per month (headcount) add up per quarter; use `Average` or `Max` for them and `Sum` for flows like hires.
- **Currency**: amounts that are in a currency of the user (the preferred one) need a resolver, the overload with `currency`:

  ```csharp
  services.AddReportSource<CostRow>("Costs", "Costs", CostPermissions.View,
      async (context, cancellationToken) => await LoadCostsAsync(context, cancellationToken),
      async (services, cancellationToken) => await services.GetRequiredService<IPreferredCurrency>().GetAsync(cancellationToken)); // your own service, e.g. "CHF"
  ```

  `GET /api/v1/reports/sources` states it per user (`ReportSourceDto.Currency`). A widget of the source formats a *Currency* number with it (not with its own `Options.Currency`), and `{currency}` in the title and subtitle becomes the currency code: a KPI titled `Total cost in {currency}` shows "Total cost in CHF". Subscription mails do the same. `{currency}` also works for sources without a resolver (the widget's own currency).
- **Empty as zero**: `Average` skips rows without a value. With `EmptyAsZero = true` (`new ReportAggregate(AggregateFunction.Average, "TransitDays", EmptyAsZero: true)`) they count as 0: `Sum(field ?? 0) / Count(*)`, e.g. the average transit time over all shipments, also those without one. Other functions refuse the flag. The designer shows the switch "Empty counts as zero" next to the function when it is *Average*, in the widget settings and the value switches.
- **Shared filters**: report facets and cross filters also narrow a computed source that has a field with the same path and kind as the facet's field (`ReportFilters.Applying`); see [Filters across data sets](../features/reporting.md#filters-across-data-sets).
- **Widgets**: KPI, charts, pivot and table work; tables read the rows from `POST /api/v1/reports/rows`. The data table widget, facets in the filter bar and realtime refresh need an OData set (use the report's refresh interval instead). *Open the data* shows only when the client registers a page for the source: `ReportingOptions.DrillDown("HeadcountByMonth", "/hr/people")`.
- **AI**: the reporting tools of the assistant and the MCP server (`get_report_sources`, `run_report`, `read_report_rows`, `generate_report`) see the sources the user may read; `list_data_sets`/`query_data` cover OData sets only.

### Seeding a report on a source

A report stores only the source's name, so an app seeds it like any report, e.g. in its migrations host:

```csharp
var definition = new ReportDefinition
{
    DateRange = new ReportDateRange(DateRangePreset.Last12Months),
    Widgets =
    [
        new ReportWidget
        {
            Id = "trend", Type = WidgetType.Chart, Title = "Headcount by department", W = 12, H = 5,
            Query = new WidgetQuery
            {
                EntitySet = "HeadcountByMonth", DateField = "Month",
                GroupBy = new ReportGroupBy("Month", DateBucket.Month), SplitBy = new ReportGroupBy("Department"),
                Aggregates = [new(AggregateFunction.Sum, "Headcount")],
            },
            Options = new WidgetOptions { Chart = ChartKind.Line },
        },
    ],
};
db.Add(new Report
{
    TenantId = tenantId, OwnerId = adminId, Name = "Headcount", Visibility = ReportVisibility.Organisation,
    Definition = JsonSerializer.Serialize(definition, new JsonSerializerOptions(JsonSerializerDefaults.Web)),
});
```

Report name and description, widget titles and value labels are stored as written and shown translated when the app has a text for them (its `Localization/*.json`), so a seed writes English keys and ships their translations. Users' own names without a text show as typed.

## Server side aggregation

Widgets send a query model, never an expression:

```json
POST /api/v1/reports/query
{
  "entitySet": "SalesOrders",
  "filter": "Region eq 'Nord' and Total gt 100",
  "groupBy": { "field": "OrderDate", "bucket": "Month" },
  "splitBy": { "field": "Channel" },
  "aggregates": [ { "function": "Sum", "field": "Total" }, { "function": "Count" } ],
  "sortBy": "Value", "descending": true, "top": 10
}
```

The server checks every field against the source, builds `GroupBy` and `Select` with expression trees and lets EF Core translate them to SQL. The filter is OData `$filter`, parsed against the EDM like on the OData endpoint. Each group comes back with an OData filter for exactly its rows, which the client uses for cross filters and drill-down.

| | |
|---|---|
| Group by | any field, two at most (categories and series); dates by `Day`, `Week` (Monday), `Month`, `Quarter`, `Year` |
| Values | `Count`, `Sum`, `Average`, `Min`, `Max` (numbers), `DistinctCount` (any field), up to 8 |
| Limits | 5,000 groups, top 1 to 1,000 |
| Rejected | unknown or hidden fields, sums of text, buckets on non-dates, OData that does not parse |

All three database providers aggregate in SQL. On SQL Server weeks are counted with `DATEDIFF` from a Monday, as its day of week depends on server settings. On SQLite a Coworkee DbContext stores `DateTimeOffset` as a number; date buckets compute the UTC date from it. A `DateTimeOffset` stored otherwise on SQLite (an [external DbContext](../fundamentals/persistence.md#external-databases), also with the binary converter, or an own `HasConversion`) has no date parts, so its date buckets are rejected there.

Measured on the demo's 100,000 sales orders (Postgres, warm): count by status 9 ms, sum by month 29 ms, count by week 55 ms, region by channel 23 ms, top 10 customers with join 30 ms, four KPI values 58 ms.

### Grouped tables

A table grouped by several fields (up to 8), with values of up to three other data sets grouped by the same fields next to them, sorted by any column and paged on the server. `IReportsApi.TableAsync` sends it; through the dispatcher it is `RunReportTableQuery`.

```json
POST /api/v1/reports/table
{
  "entitySet": "SalesOrders",
  "filter": "OrderDate ge 2025-01-01",
  "groupFields": [ "Region", "Channel" ],
  "aggregates": [ { "function": "Count" }, { "function": "Average", "field": "DaysToShip", "emptyAsZero": true } ],
  "joins": [
    { "entitySet": "Returns", "filter": null, "aggregates": [ { "function": "Sum", "field": "Amount" } ] }
  ],
  "orderBy": [ { "column": 2, "descending": true } ],
  "skip": 0, "top": 20
}
```

```json
{
  "rows": [
    { "keys": [ { "value": "North", "label": "North", "filter": "Region eq 'North'" }, { "value": null, "label": "", "filter": "(Channel eq null or Channel eq '')" } ],
      "values": [ 120, 3.5, 4200.5 ] }
  ],
  "more": true,
  "elapsedMilliseconds": 12
}
```

- Each source is grouped by all group fields in the database, through the same rows as the other report queries (row filters, data filters, navigation scope, or the rows of an own source); raw rows never leave it.
- The rows are the groups of the main set. Texts group as `COALESCE(x, '')`: rows with an empty and a missing text are one group (count, sum and average over all of them), shown with a null key whose filter selects both. A join adds its values to the group with the same key: texts match ignoring case and an empty text equals null, like `ISNULL(x, '')` under SQL Server's case-insensitive collation. A group without rows in a join gets null values; groups only a join has are left out.
- `orderBy` columns count the group fields first (0 to fields - 1), then the main values, then each join's values in order. Ties are broken by every group field ascending. Texts sort ignoring case, nulls first (last when descending), as on SQL Server.
- `more` says whether rows follow the page.
- Every joined set needs its read permission (403 otherwise) and every group field (400 otherwise). Limits: 1 to 8 group fields, 8 values per set, 3 joins, `top` 1 to 50,000, at most 50,000 groups per set (`ReportTables.MaxRows`).
- Keys that are equal ignoring case but stored apart (Postgres groups "North" and "north" separately) are ordered last by their exact text, so pages never overlap. A join's values go to the first of them by exact text only, the others get null, so nothing is counted twice.

The [grouped table widget](#grouped-table-widget) shows such a table on a report.

## Widgets

| Widget | Shows |
|---|---|
| KPI | one value with trend against the period before, a curve over time and a gauge towards a target |
| Chart | bar, horizontal bar, stacked bar, line, area, pie, donut, scatter, radar, treemap, heatmap, chips; dates on a time axis |
| Table | rows of the set with endless scrolling (each scroll loads the next page), sortable, as table, cards or list |
| Data table | the library's [`CoworkeeDataTable`](../ui/data-table.md): paging, grouping, column chooser, facets, search |
| Pivot | categories as rows, series as columns, shaded by size, with totals |
| Grouped table | groups of up to 8 fields with values of the set and of joined sets, sorted and paged on the server ([below](#grouped-table-widget)) |
| Text, image, web page | Markdown (HTML is not rendered), an image or a sandboxed page from an http(s) address |

Charts use [Blazor-ApexCharts](https://github.com/apexcharts/Blazor-ApexCharts): maintained, animated and good looking out of the box, with click events for cross filters. Colours, font and dark mode come from the MudBlazor theme's CSS variables, so custom themes need no extra setup.

A widget's fullscreen view clears the side bar for every header position, animates from the widget and closes by Esc, a click on the backdrop or the close button; chart tooltips show in full.

### Chips chart

`ChartKind.Chips` shows the values of the group-by field as chips with their share of the total ("25 % Air"), as a filter: a click toggles the value and narrows the other widgets (several chips combine with "or"; clicking a selected chip again removes it). `WidgetOptions.ValueIcons` is an ordered list of `ValueIcon(Value, Icon)` naming the values that get a chip, each with a MudBlazor icon (SVG); a list, not a dictionary, because a stored report keeps the order. `Value` is the key the data carries: the member name for enums (not its label), an empty string for rows without a value. Other values still count towards the 100 %. Chosen values that disappear from the data (reload, another widget's filter) leave the filter. Selected chips are filled, others outlined. A chips widget ignores its own filter, so the shares always cover all values; its filter carries the group-by field and therefore narrows widgets of other data sets with the same field too. The designer offers "Chips" among the chart kinds and an editor for the values and icons (order, icon choice); subscription mails list the shares as a table.

```csharp
new ReportWidget
{
    Type = WidgetType.Chart, Title = "Transport mode",
    Query = new WidgetQuery { EntitySet = "Shipments", GroupBy = new ReportGroupBy("TransportMode") },
    Options = new WidgetOptions
    {
        Chart = ChartKind.Chips,
        ValueIcons = [new("Air", Icons.Material.Outlined.Flight), new("Sea", Icons.Material.Outlined.DirectionsBoat)],
    },
}
```

![The same dashboard in dark mode](../assets/screenshots/reporting-dark.png){ .shot }

### Grouped table widget

`WidgetType.GroupedTable` shows a [grouped table](#grouped-tables): one row per combination of `WidgetQuery.GroupFields` (1 to 8), the widget's `Aggregates` next to them and, after those, the values of each `WidgetJoin` (another data set grouped by the same fields, e.g. costs next to shipment counts).

```csharp
new ReportWidget
{
    Type = WidgetType.GroupedTable, Title = "Trade lanes", W = 12, H = 7,
    Query = new WidgetQuery
    {
        EntitySet = "Shipments", DateField = "Etd",
        GroupFields = ["OriginCountry", "DestinationCountry", "Mode", "Supplier"],
        Aggregates =
        [
            new(Label: "Shipments"),
            new(AggregateFunction.Sum, "Weight", "Weight", Unit: "kg"),
            new(AggregateFunction.Average, "TransitDays", "Avg transit", EmptyAsZero: true, Format: NumberFormat.Integer, Unit: "days"),
        ],
        Joins = [new WidgetJoin { EntitySet = "ShipmentCosts", Aggregates = [new(AggregateFunction.Sum, "Amount", "Total cost", Format: NumberFormat.Currency)] }],
        OrderBy = "Total cost desc, Shipments desc",
    },
    Options = new WidgetOptions { HiddenColumns = ["Supplier"] },
}
```

- **Columns** are named by the group field's path or the value's label (without a label e.g. `Count` or `Sum Amount`, a join's value with its set: `Count (InsightContainers)`, shown with the set's label; `ReportTableColumns.Of(query)`). Names are unique ignoring case: saving refuses a second column of the same name with the key of its label, e.g. `Widgets[lanes].Aggregates[1].Label` (`ReportTableColumns.Clashes`). `WidgetOptions.HiddenColumns` lists columns that still group (or are still computed) but are not shown, e.g. the supplier columns of a brokerage variant that groups by all lane fields.
- **Order**: `WidgetQuery.OrderBy` is a list like `"Total cost desc, Shipments desc"`; entries naming no column are skipped, so for a reader who may not read the joined costs the table starts sorted by shipments. Clicking a header sorts by that column on the server (ascending, descending, back to the widget's order); ties are broken by the group fields.
- **Column order**: `WidgetOptions.ColumnOrder` lists value columns by the names `HiddenColumns` uses, e.g. `Options = new WidgetOptions { ColumnOrder = ["Total cost", "Shipments"] }`. Group fields stay first; own and joined values follow in that order, unlisted ones after in query order. `ReportTableColumns.Of(query, options)` returns the columns in this order with `Column.Index` still the data position, so the table, mails and workbooks show the same order; the widget panel moves values up and down.
- **Fixed decimals**: `NumberFormat.Decimal` ("Two decimals", on a widget or on a `ReportAggregate.Format`) always shows two decimals (`1,234.50`, `0.00`), in the browser and in mails.
- **Filters**: the widget's filter, facets, date field and the report's facets and cross filters narrow the main set and every joined set, each through its own fields (the joined set needs the fields of the widget's filter too).
- **Readers**: a joined set the reader may not read is left out with its columns, without an error (`ReportViews.ForReader`); without the main set's permission the widget is left out.
- **Display**: pages of 20 rows (`ReportTableColumns.PageSize`), scrolling to the end loads the next one; a sticky header, skeleton rows while loading, "No data for these filters." when empty. Numbers are right-aligned, each value in its own `ReportAggregate.Format` (else counts as whole numbers and other values in the widget's number format) with its `ReportAggregate.Unit` after the number ("1,234 kg"); a currency value takes the currency of its own set (the widget's source or the join's), "–" where a join has no value. Sorting again or a new filter keeps the rows shown, dimmed under the progress line, until the new first page arrives.
- **Designer**: the widget panel edits the group fields (add, change, move, remove), the values with label, number format and unit, the hidden columns and the order (columns, direction, sequence). A new label moves the order and hidden entries of the old name along; a label another column has is marked. Joins come from the report file or an app; the panel shows them as chips that can be removed, it does not add them, because a joined set needs every group field.
- **Mails** show the first 20 rows with the shown columns; the workbook holds up to 1,000.

### App data of a widget

`ReportWidget.AppData` (a dictionary of JSON values) is data an app or a second client keeps with a widget, e.g. its own settings of it. Reports neither read nor change it; it is saved, read and duplicated with the report and limited to 20,000 characters of JSON per widget (more is refused on save).

## Designer

![Designer with the widget panel](../assets/screenshots/reporting-designer.png){ .shot }

- **Edit** switches the grid into edit mode: drag widgets by their title, resize them at the edges, add new ones from *Add widget*. The layout uses [GridStack](https://gridstackjs.com/) with 12 columns and falls back to one column on phones.
- The **widget panel** edits data source, group by, series, values, sort, top, the date field for the report's date range, facets and rules of the [query builder](../ui/query-builder.md), number format, target, legend and more; the widget redraws while you change it.
- **Undo** and **redo** cover every change until you save. *Report settings* hold name, description, icon, sharing and the refresh interval.
- **View mode**: date range for all widgets, facets per entity set, cross filters by clicking a bar, slice or pivot cell, *Open the data* on every widget, full screen per widget, presentation mode, refresh, export.

## Switches for viewers

A widget can offer viewers other values and groupings without a second widget: *Switches for viewers* in the widget panel adds alternatives, each starting as a copy of the widget's own value or grouping.

- **Values** (`WidgetOptions.Metrics`, a list of `MetricView`): label, aggregates, number format and an extra OData filter that is and-ed to the widget's own. KPIs, charts and pivots switch their values; tables only take the filter (e.g. *Open orders* next to *All*). `EntitySet` shows the value from another data set, e.g. costs of `InsightCosts` next to counts of the shipments; field, filter and the widget's grouping then refer to that set, and saving checks them against it.
- **Groupings** (`WidgetOptions.Buckets`, a list of `BucketView`): label, group-by field and date bucket, and optionally another date field for the report's date range. Charts and pivots regroup; KPIs change the bucket of their curve. `SplitBy` splits the series by another field, `NoSplit = true` shows no series (e.g. *Year* split by transport mode, *Month* without a split).

**Rights:** the source list only holds data sets the user may read. A choice on an unreadable set is not offered (the indices stay the author's); a widget whose own set is unreadable shows its first readable value instead, and one without any is left out of the report (`ReportViews.ForReader`). A viewer without the financial permission therefore sees neither cost values nor cost widgets and gets no error. A widget left out leaves no gap (`ReportLayout.ForReader`, not while designing; the saved layout stays): the other widgets of its row (same `Y` and `H`) share the row's width, scaled to whole columns with the rest to the last (a row that would widen over another widget, e.g. a taller one beside it, stays as saved), and rows nobody fills close upward. A remembered value choice keeps the reader's joins, so a grouped table never shows the columns of a joined set he may not read.

```csharp
// KPI row: four tiles of width 3; without the cost permission the cost tile is left out
Widgets =
[
    new() { Type = WidgetType.Kpi, X = 0, Y = 1, W = 3, H = 2, Query = new() { EntitySet = "Shipments" } },
    new() { Type = WidgetType.Kpi, X = 3, Y = 1, W = 3, H = 2, Query = new() { EntitySet = "InsightCosts" } },
    new() { Type = WidgetType.Kpi, X = 6, Y = 1, W = 3, H = 2, Query = new() { EntitySet = "Shipments" } },
    new() { Type = WidgetType.Kpi, X = 9, Y = 1, W = 3, H = 2, Query = new() { EntitySet = "Containers" } },
],
// such a reader sees three tiles of width 4 at X 0, 4 and 8
```

The report also reloads when the user's group selection changes (`GroupScopeState.Changed`).

Viewers pick them from dropdowns in the widget's header; the widget's own entry comes first. The choice runs the widget again with the alternative (the report is not changed), works with facets, the date range and cross filters, and is what *Export CSV/Excel* writes. It is remembered per user, report and widget in the user setting `Reports.Views`. Saving a report checks every alternative like the widget itself, so one with an unknown field or a broken filter is refused (`400`, key `Widgets[{id}].Metrics[{i}]...`).

```csharp
new ReportWidget
{
    Type = WidgetType.Chart,
    Title = "Orders",
    Query = new WidgetQuery { EntitySet = "SalesOrders", GroupBy = new ReportGroupBy("Region"), DateField = "OrderDate" },
    Options = new WidgetOptions
    {
        Metrics = [new MetricView("Revenue", [new(AggregateFunction.Sum, "Total")], NumberFormat.Currency)],
        Buckets = [new BucketView("By month", "OrderDate", DateBucket.Month)],
    },
};
```

## Thresholds

*Thresholds* in the widget panel colour a value by bands (`WidgetOptions.Thresholds`, a list of `ThresholdStop`): each stop has a start value, a colour and a label, and a value takes the band of the highest stop it reaches (values below the first stop keep their own colour). Colours are the theme's `success`, `warning`, `error` and `info` (they follow custom themes and dark mode) or an own `#rrggbb`; anything else is refused on save.

| Widget | What the bands colour |
|---|---|
| KPI | the value and the gauge, with the band's icon and label below the value |
| Chart | with *Colour bars by threshold* (`ColorBarsByThreshold`), each bar of a bar or horizontal bar chart; a legend lists the bands in words |
| Pivot | the cells, with the band's icon |
| Table | the cells of the number column `ThresholdColumn`, with the band's icon |

Colour is never the only sign: every band shows an icon (check, warning, error, info) and its label as text or tooltip. Subscription mails show the bands of KPIs too, with ✓, !, ✕ or i before the value. *Bands from the target* builds three bands from the widget's `Target` and *Higher is better*: below 80 % / near / on target, or for lower is better on target / up to 120 % / above.

## Create a report with AI

With an AI model set up (*Administration › AI settings*, see [AI](ai.md)), holders of `Reports.Manage` get **Create with AI** on the report list and **Ask AI to change this report** (sparkle icon) in the designer. The prompt box suggests three examples built from the user's own data sets.

The server (`GenerateReportDefinitionQuery`, `POST /api/v1/reports/generate`) writes the instructions from what the user may read: every visible set with label, field paths, kinds and enum members (computed sources marked), the widget types, chart kinds, aggregates, buckets, options incl. switches and thresholds, the 12-column grid rules, a small example definition and the user's language for titles. It takes the model's JSON, checks it like a save would (validator plus every widget and alternative against the sources) and, if something is wrong, asks the model again with the error list, at most twice. The definition comes back **unsaved**:

- a new report opens at `reports/new` in the designer; *Save* creates it, *Cancel* drops it;
- a change replaces the designer's definition as one step of the history, so *Undo* brings the old one back.

Without a model the endpoint answers `403` and the buttons stay hidden (`GET /api/v1/reports/ai` says `{ "available": false }`); a model that gives no usable report three times ends in a `400` naming the last errors.

The assistant and MCP clients get the same as the read-only tool `generate_report` (prompt, optional current definition). `create_report` and `update_report` save the result; as commands they run in the assistant only after the user confirmed the call.

## Filters

![A click on a slice filters the other widgets](../assets/screenshots/reporting-cross-filter.png){ .shot }

A widget's rows are narrowed by, in this order: its own query builder rules and facets, the report's facets for its entity set, the report's date range on the widget's date field, and the cross filters of other widgets on the same set. Facets and date range are part of the report and saved with it; cross filters are for the moment.

## Sharing and permissions

| Permission | Allows |
|---|---|
| `Reports.View` | open reports shared with you, favorites |
| `Reports.Manage` | create reports, change and delete your own, duplicate any you can open |
| `Reports.Share` | share with roles, groups or the tenant |
| `Reports.Dashboard` | choose the tenant's dashboard |
| `Reports.Subscriptions` | see and end the report subscriptions of the tenant |

A report is *private*, shared with *roles* (holders of one of them, directly or through groups), with *groups* or with the *tenant*. Shared with groups, it reaches the members of those groups and of the groups above them: the user's active groups (`IGroupScope.ActiveAsync`, exactly the selected ones), so a group selection narrows the report list like it narrows the data and reloads it when the selection changes. The report settings dialog picks the groups in a `MudExPicker` with the group tree and the *Include sub-groups* switch (`<GroupTree IncludeSubgroups="true" />`); chips list the chosen groups, closing a chip removes only that group. The owner shares only with own groups and the groups below them (`GET /api/v1/reports/groups`, `Reports.Share`), at most 100 (`SaveReportRequest.MaxGroups`); another group answers `403` (`reports.foreign_group`). Groups shared before stay when the owner leaves one. The owner always sees the report. With *Include sub-groups* a checked parent brings its whole subtree, which can pass the limit: the dialog shows the count against it (*12 of 100 groups*) and above it an error and a disabled *Apply*; with the switch off a click checks a single group.

`SaveReportRequest` carries `Visibility`, `RoleIds` and `GroupIds` (`ReportDto` returns them). `Reports.Share` is checked only when the sharing changes, so an owner without it can still change a shared report. A client that saves a report it read passes `RoleIds` and `GroupIds` along: a report shared with roles or groups saved without them is refused with `400` (*Choose the groups to share with.*). Only the owner changes it; others duplicate it into a private copy. A change reaches everyone who has the report open, over the [realtime hub](realtime.md).

## Subscriptions by mail

*Subscribe by mail* (envelope icon) on a report mails it on a schedule: every day, every week on a weekday or every month on a day (shorter months take their last day) or on a weekday of a week (`ReportSchedule.Week`, e.g. the last Friday), every n-th day, week or month (`Every`), at a time of a time zone (IANA ids like `Europe/Berlin` or Windows ids; the time follows summer time, a time the clock skips runs right after the gap, a time that happens twice runs the first time). The dialog can replace the report's date range (e.g. *Last month* for a monthly mail) and use the facets chosen at the moment; the Excel attachment can be switched off. A user has at most 50 subscriptions; creating or changing one is refused while signed in as another user.

The mail (template `Reports.Subscription`, in every shipped language, editable under *Mail templates*) shows each KPI with its value, threshold colour, sign and label, and the first ten rows of every chart, pivot and table (a chart over a date bucket shows its latest ten, oldest first; a grouped table its first 20), with a link to the report. It is written in the subscriber's language, else in the default language of the tenant (Languages page), like the unsubscribe page. The attached workbook has one sheet per widget with all its rows (tables up to 1,000), written like *Export Excel*. Images of the widgets or a PDF are not rendered on the server.

The recurring job `coworkee-report-subscriptions` (every five minutes, `Coworkee:Reporting:SubscriptionCron`) runs the due subscriptions tenant by tenant, each **as the subscriber**: the report must still be shared with them, and their permissions, protected fields and row filters decide what the mail shows. As on the report page (`ReportViews.ForReader`), a widget on a data set the subscriber may not read shows its first readable value instead, one without any is left out (no block, no sheet), and joins of a grouped table on such sets are left out with their columns. When something is in the way (report no longer shared, no active mail address, `Reports.View` gone) nothing is sent and the subscription shows the reason; the next run tries again. Mails need `Coworkee:Notifications:PublicAppUrl` for their links.

Every mail ends with a link that ends the subscription without signing in (a protected token; opening it asks first, the confirm button posts). *Reports › Subscriptions* (`reports/subscriptions`) lists the user's subscriptions with schedule, next and last mail and the last error, to edit, send now or end them. Holders of `Reports.Subscriptions` switch to *Everybody in the tenant* to see and end all of them. Sent mails and their attachments are part of the mail log and go with its retention.

| Endpoint | |
|---|---|
| `GET /api/v1/reports/subscriptions`, `GET /api/v1/reports/subscriptions/all` | the user's subscriptions, those of the tenant (`Reports.Subscriptions`) |
| `POST /api/v1/reports/subscriptions`, `PUT …/{id}`, `DELETE …/{id}` | subscribe, change, end (others' with `Reports.Subscriptions`) |
| `POST /api/v1/reports/subscriptions/{id}/send` | mail it now, the schedule stays |
| `GET`/`POST /api/v1/reports/subscriptions/unsubscribe` | the unsubscribe page of the mail link (anonymous, needs no `X-CSRF`) |

### Personal data

The [personal data export](../security/privacy.md) has a section `reports`: the reports the user owns, his favourites, subscriptions and dashboard choice. Erasing the user deletes his private reports, favourites, subscriptions and dashboard choice, so no subscription mails him any more; reports he shared stay for their audience, owned by the erased-user placeholder, and nobody changes them any more.

## A report as dashboard

Every report you can open can be your dashboard: *Set as my dashboard* in the menu of its card or on the report page. Holders of `Reports.Dashboard` (administrators) also set the tenant's dashboard, which everybody sees who has made no choice of their own. Your own choice wins; a report you cannot open (any more) is skipped, and deleting a report removes it as dashboard.

`ReportDashboard` shows it. Wrap the app's own dashboard in it, so users without a chosen report, or without `Reports.View`, keep seeing that; without child content it shows a hint to choose a report. A change of the choice reaches open tabs at once (realtime topic `type:DashboardReport`).

```razor
@using Coworkee.Client.Blazor.Reporting.Components

<ReportDashboard>
    <PageHeader Title="Dashboard" />
    @* the app's own dashboard *@
</ReportDashboard>
```

The template's dashboard page (*Personal > Dashboard*, above *Reports*) does this, and with samples the setup makes the report *Catalog overview* the tenant's dashboard. The seed adds a `DashboardReport` row (`UserId` null for the tenant) next to the report.

## Export

- Report: image (PNG), PDF through the browser's print dialog (print styles hide navigation and tools) and the report file (`.report.json`) to import elsewhere.
- Widget: CSV and Excel of what it shows; tables export their loaded rows.

## Limits

| | |
|---|---|
| Report | name 200 characters, description 2,000, 60 widgets, refresh every 10 seconds to a day or never, shared with at most 100 groups, 8 date fields to choose from, 20 filter bar fields |
| Widget | id 40 characters, title 200, text 20,000, `AppData` 20,000; width 1 to 12 columns, height 1 to 40 rows |
| Values and switches | 8 values per query or switch, 8 value and 8 grouping switches, labels 100 characters, units 16 |
| Chips | 50 values per widget, value 200 characters, icon 4,000 |
| Thresholds | 10 per widget |
| Aggregation | 5,000 groups, top 1 to 1,000; grouped tables 1 to 8 fields, 3 joins, 50,000 groups per set |
| AI prompt | 4,000 characters, three tries |
| Subscriptions | 50 per user; mails show 10 rows per widget (grouped tables 20), the workbook up to 1,000 rows per table |

## Endpoints

| Endpoint | |
|---|---|
| `GET /api/v1/reports` | reports you can open, favorites first |
| `POST /api/v1/reports`, `PUT /api/v1/reports/{id}`, `DELETE /api/v1/reports/{id}` | create, change, delete |
| `POST /api/v1/reports/{id}/duplicate`, `PUT /api/v1/reports/{id}/favorite` | copy, favorite |
| `GET /api/v1/reports/sources`, `GET /api/v1/reports/roles`, `GET /api/v1/reports/groups` | fields per set, roles and groups to share with |
| `POST /api/v1/reports/query` | aggregate |
| `POST /api/v1/reports/table` | a page of a [grouped table](#grouped-tables) with joined sets |
| `POST /api/v1/reports/rows` | rows of an own source, for tables |
| `POST /api/v1/reports/sheet` | rows to an Excel workbook |
| `GET /api/v1/reports/ai`, `POST /api/v1/reports/generate` | whether AI is available, a definition from a prompt (not saved) |
| `GET /api/v1/reports/dashboard`, `PUT /api/v1/reports/dashboard`, `PUT /api/v1/reports/dashboard/organisation` | the dashboard report shown to you, choose yours or the tenant's (`{ "reportId": null }` clears) |
