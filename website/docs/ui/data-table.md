# Data tables

`CoworkeeDataTable<T>` is a MudBlazor data grid on top of an [OData set](../web/odata.md). The server pages, sorts, filters and counts; the table adds search, facets, export, selection and the create, edit and delete buttons with their permissions.

```razor
<CoworkeeDataTable T="ProductDto" EntitySet="Products" Expand="Brand" SearchFields="SearchFields" MultiSelection="true" ExportFileName="products"
                   CreatePermission="@CatalogPermissions.Products.Create" EditPermission="@CatalogPermissions.Products.Edit" DeletePermission="@CatalogPermissions.Products.Delete"
                   OnCreate="CreateAsync" OnEdit="EditAsync" OnDelete="DeleteAsync" DescribeItem="p => p.Name">
    <Columns>
        <PropertyColumn Property="p => p.Name" />
        <PropertyColumn Property="p => p.Brand!.Name" Title="Brand" />
        <PropertyColumn Property="p => p.Rate" Format="0.00" />
    </Columns>
</CoworkeeDataTable>
```

![Products with the brand facet open](../assets/screenshots/products.png){ .shot }

| Parameter | |
|---|---|
| `EntitySet` | name of the OData set |
| `Columns` | MudBlazor columns; nested properties are sorted as `Brand/Name` |
| `Expand` | navigation properties to load, e.g. `"Brand"` |
| `Filter` | a fixed OData filter on top of the user's choices |
| `SearchFields` | OData paths the search box looks in (case insensitive `contains`, e.g. `Brand/Name`); without them, the fields the set declares on the server are used, see [search fields](#search-fields) |
| `Searchable` | `false` hides the search box, also when the set declares search fields (default `true`) |
| `Facets` | show the facet menus (default `true`) |
| `MultiSelection` | check boxes and a *Delete n* button |
| `OnCreate`, `OnEdit`, `OnDelete` | callbacks; the table reloads after each of them |
| `CreatePermission`, `EditPermission`, `DeletePermission` | hide the buttons without the permission |
| `DescribeItem` | text for the delete confirmation |
| `CreateText` | label of the create button (`New`); pass a text key, the table translates it |
| `Exportable`, `ExportFileName` | Excel, CSV and JSON export of the current view (filter, sort, visible columns) with a progress dialog (rows, percent, cancel); large ones run as a background job, see [import and export](../web/import-export.md#progress-stream-and-one-time-download) |
| `Importable`, `ImportPermission` | an *Import* button that opens the [import wizard](../web/import-export.md) |
| `ToolBarContent` | extra buttons in the tool bar |
| `SearchPlaceholder`, `NoRecordsText` | placeholder of the search box (`Search`) and text of an empty list (`Nothing found.`) |
| `PageSize` | rows per page (25); in endless mode rows load in chunks of at least 50 |
| `PageMode` | `FromSettings` (default), `Pager` or `EndlessScroll`, see [pages or endless scrolling](#pages-or-endless-scrolling) |
| `FillHeight`, `Height` | the rows scroll inside the table, at most `Height` high (any CSS length, default `EndlessHeight`), see [pages or endless scrolling](#pages-or-endless-scrolling); `FillHeight="false"` lets the page scroll the whole table |
| `EndlessHeight` | height of the scrolling rows in endless mode, any CSS length (`calc(100vh - 300px)`); `Height` takes precedence |
| `Groupable`, `ReorderableColumns`, `ResizableColumns`, `DensityToggle` | grouping, moving columns by drag and drop, resizing columns and the density button (all `true`) |
| `DataSource` | rows from somewhere else than the OData set, see below |
| `ColumnFilters` | a filter in every column header, see [column filters](#column-filters) (default `options.DataTable.ColumnFilters`, `true`) |
| `FacetLayout` | `Bar` (pills above the rows, default) or `Panel` (a side panel with every facet open), see [facets](#facets) |
| `FacetSettings` | what the page overrides per facet: view, *any of / all of*, exclusion, hiding |
| `PageFacets` | facet groups of the page itself, shown and chosen with the server's (see [Facets of the page](#facets-of-the-page)) |
| `History`, `ItemId` | a history action per row and a *Deleted records* button, see [record history](../modules/auditing.md#record-history-and-restore); `ItemId` picks the id (default the `Id` property) |
| `AdvancedFilter` | the *Advanced filter* button with the [query builder](query-builder.md) (default `options.DataTable.AdvancedFilter`, `true`) |
| `QueryFields` | the fields of the query builder; by default the property columns and the reference facets |
| `SavedViews`, `ColumnChooser`, `UrlState`, `StateKey` | the views menu, the column menu, the state in the address bar (all `true`) and the name of its parameter (default the set name in lower case), see [columns, grouping and views](#columns-grouping-and-views) |
| `RowHref`, `OnRowClick` | open a row by clicking it, see [row links](#row-links) |
| `RowClassFunc` | extra CSS classes per row, e.g. `cw-row-error`, see [row classes](#row-classes) |
| `RowActions` | `false` drops the action column (open, edit, delete, history); rows still open on click, see [row links](#row-links) |
| `Toolbar`, `ColumnChooserContent`, `ViewMenuContent`, `SearchText`, `Sort`, `FacetsLoaded`, `TotalCountChanged`, `ColumnFilterSort`, `ItemTemplate`, `View` | for a page with its own list look, see [a list look of your own](#a-list-look-of-your-own) |
| `ChildRowContent` | content under a row, opened by a toggle in front of it |
| `RealtimeTopic` | the topic that reloads the table; by default `type:{T without Dto}` (`BrandDto` follows `Brand`), `""` turns it off; tables over a `DataSource` do not listen |
| `SelectedItemsChanged`, `OnLoaded` | the selection has changed; a page of rows has arrived |

The table reloads by itself when its `[Realtime]` entity changes (see [Realtime](../modules/realtime.md#entity-changes)). `ReloadAsync()` reloads from outside, for example from a `RealtimeSubscription`. `Selection` exposes the facet choices, `CurrentFilter` the OData filter the table sends (fixed filter, facets, column filters, advanced filter and search).

For sets marked as [client entities](client-entities.md) the table filters, searches, sorts and counts in the browser once the rows have arrived. A switch in its tool bar shows where the search runs and lets the user choose. While the browser answers, the search box waits only 90 ms after the last key instead of 300 ms, so the rows keep up with the typing.

### Search fields

One declaration per set applies to `$search`, the search box of every table of the set and the [global search](../web/global-search.md):

```csharp
services.AddODataEntity<Product>("Products", CatalogPermissions.Products.View, o => o.SearchFields(p => p.Name, p => p.Barcode, p => p.Brand!.Name));
services.AddGlobalSearch<Product>(s => s.Subtitle(p => p.Barcode).Page("/catalog/products")); // no Fields: the ones above
```

A table without `SearchFields` asks the server once per session for the fields of its set (`GET /api/v1/search/fields`) and shows the search box if there are any. The fields come from the entity's `ISearchable`, otherwise from `SearchFields` of `AddODataEntity`, otherwise from the `Fields` of `AddGlobalSearch`. Fields the user may not read (`HideUnless`, hidden, narrowed navigations) are left out, and so are fields that are not a property path (a concatenation).

A set that declares nothing gets no search box, as before (`$search` still looks in every text property). `SearchFields` on the page takes precedence, and `Searchable="false"` removes the box.

## Facets

Facets come from the server (`[ProvideFacet]` on the entity, see [OData and facets](../web/odata.md#facets)) with their values, counts and the OData filter of each value. The table shows each facet in a view that fits its values:

| View | for | default for |
|---|---|---|
| `Checkbox` | a list with counts, a search above long lists and *show more* | text and references |
| `Chips` | chips with counts | enums and flags with up to 8 values |
| `Select` | a dropdown, compact for long lists | |
| `Buttons` | a segmented row, with *All* first for a single choice | radio facets with up to 4 values |
| `Swatches` | colored dots, the color from `[FacetColor]`, a `color` meta value or the value itself | |
| `Tree` | values split at a separator ("image/png" below "image") | |
| `Toggle` | all, yes or no | `bool` |
| `Range` | a histogram over a two-thumb range slider (`MudExRangeSlider`, arrow keys, Page Up/Down, Home and End move a thumb) with *from* and *to* fields; the filter applies once the thumbs stop moving | numbers with `FacetType.Range` |
| `Dates` | presets (today, this week, last 30 days, ...), a histogram of days, months or years and a custom range, typed or slid between the first and the last day | dates |

![Sales orders with the facet panel](../assets/screenshots/facets-panel.png){ .shot }

Enum values show their `[Display(Name)]`, else their `[Description]`, else the member name in words (`InTransit` reads *In transit*), translated like every other text. The URL, saved views and the OData filter keep the member name, so a new label never breaks a link.

### How values combine

| `FacetCombine` | meaning | OData |
|---|---|---|
| `Any` (default) | rows with any of the chosen values | `(Status eq 'Open' or Status eq 'Shipped')` |
| `All` | rows with all chosen values, for values that can hold together such as `[Flags]` enums | `(Options has 'Express' and Options has 'Insured')` |
| `Single` | one value at a time | `Color eq 'Red'` |

With `AllowExclude` a value can also be excluded: the &#8856; button in lists, a right click on chips. Excluded values join with `not`: `(Status eq 'Open' and not (Status eq 'Cancelled'))`. Groups always join with `and`.

Counts follow the choices in the other groups but ignore the group's own choice, the way shop filters do: after picking *Open*, *Shipped* still shows how many rows it would add. For this the table sends the choice separately from the rest of the filter, in the `Coworkee-Facets` header. [Client entities](client-entities.md) count the same way in the browser. *All of* groups do include their own choice in the count, since every further value narrows the result.

The facets come in a request of their own (`$top=0`, no `$count`, no `$expand`), so the rows appear without waiting for them. The table requests them when the filter, the search, the facet choice or the group selection changes, and after `ReloadAsync()` (a change of the rows, a live update), but not for another page or sort order. A newer filter cancels the previous request. If a facet request fails, the rows are not affected, and the next load asks for the facets again. How the server counts them, and which groups stay database queries, is described in [OData and facets](../web/odata.md#how-facets-are-counted).

### Configuring a facet

On the server, next to `[ProvideFacet]`:

```csharp
[ProvideFacet(Label = "Status")]
[FacetBehavior(View = FacetView.Chips, AllowExclude = true, Switchable = true)]
public SalesOrderStatus Status { get; set; }

[ProvideFacet(Label = "Options")]
[FacetBehavior(Combine = FacetCombine.All, Switchable = true)]
public SalesOrderOptions Options { get; set; }   // [Flags] enum: each flag is a value

[ProvideFacet(Label = "Total", Type = FacetType.Range)]
[FacetBehavior(Buckets = 16)]
public decimal Total { get; set; }
```

or without changing the entity:

```csharp
services.ConfigureFacet<SalesOrder>(o => o.Region, f => { f.View = FacetView.Select; f.AllowExclude = true; });
```

With `Switchable`, users can switch between *any of* and *all of* (where a row can have several values) and between the views that fit (the tune menu of a facet). Their choice is part of saved views. If nothing is set, `MultiSelect = false` on `[ProvideFacet]` means `Single` and `GroupOperator = And` means `All`. `TreeSeparator` splits values for the `Tree` view (`"Europe / Germany"`), `Buckets` sets the number of bars in a number histogram (12).

The page can override all of this:

```razor
<CoworkeeDataTable T="SalesOrderDto" EntitySet="SalesOrders" FacetLayout="FacetLayout.Panel" FacetSettings="FacetSettings" ...>

@code {
    private static readonly Dictionary<string, FacetSettings> FacetSettings = new()
    {
        ["region"] = new() { View = FacetView.Select, AllowExclude = true },
        ["customer"] = new() { Hidden = true },
    };
}
```

The keys are the facet keys: the property name in camel case (`orderDate`).

#### Facets of the page

Some values cannot be faceted by the server, for example those behind a collection, such as the roles of a user. The page supplies such facets itself: `PageFacets` takes `FacetGroupDto`s whose options have their own OData filter. They appear as pills next to the server's facets, combine in the same way and show the same chips, and their filter is part of `CurrentFilter`. The server does not count them; with a negative `Count` no number is shown.

```razor
<CoworkeeDataTable T="UserRow" EntitySet="Users" PageFacets="_facets" ...>

@code {
    private IReadOnlyList<FacetGroupDto> _facets = [];

    protected override async Task OnInitializedAsync() => _facets =
    [
        new("Roles", "Roles", "Roles", FacetKind.CheckboxList, FacetOperator.Or,
            [.. (await Api.GetRolesAsync()).Select(r => new FacetOptionDto(JsonSerializer.SerializeToElement(r.Id), r.Name, true, -1, $"Roles/any(x: x/RoleId eq {r.Id})"))],
            true, 1000) { Combine = FacetCombine.Any },
    ];
}
```

`CoworkeeUserSelection` uses it for its facets *Roles* and *Groups* ([User selections](../fundamentals/event-targets.md#user-selections)).

**Ranges**: number facets with `FacetType.Range` and date facets get their smallest and largest value and a histogram. Its bars are options with their own filter, so client entities can recount them locally. The chosen range is one value, `(Total ge 40 and Total le 100)`. Date presets stay relative: a saved view with *last 7 days* means the last 7 days whenever it opens.

### Flags and other value displays

`[CountryCode]` marks a property that holds a country (`"DE"`, `"DEU"`, `"Germany"`, `"Deutschland"`): its facet options, chosen-facet chips and table cells show the country's flag before the text. The flags ship with the library (flag-icons, MIT), so no CDN is needed.

```csharp
[ProvideFacet(Label = "Country")]
[CountryCode]                         // = [FacetDisplay("country")]
public string CountryIsoAlpha2Code { get; set; } = "";
```

The attribute also works on client DTOs: a `PropertyColumn` of a marked property uses the display's renderer unless the page gives it a `CellTemplate`. If an entity cannot have the attribute, set the display of its facet in code with `services.ConfigureFacet<T>(x => x.Country, f => f.Display = FacetDisplayAttribute.Country)` ([Facets without attributes](../web/odata.md#facets-without-attributes)). A generated DTO gets the attribute from its generation config (`Property(x => x.Country).Attribute("[CountryCode]")`).

For any other display your app chooses a name: mark the property with `[FacetDisplay("port")]` (the facet sends it to the client as `display`) and register a renderer for that name on the client:

```csharp
builder.Services.AddCoworkeeClient(baseAddress, o => o.ValueRenderers.Add(new PortRenderer()));

public sealed class PortRenderer : IFacetValueRenderer
{
    public string Display => "port";

    // Value: the option's value (or the cell's value), Label: what it reads as; chosen-facet chips pass only the label
    public RenderFragment Render(FacetValueContext context) => builder =>
    {
        // a UN/LOCODE label such as "DEHAM Hamburg" starts with the country
        if (CountryCodes.Resolve(context.Label.Length >= 2 ? context.Label[..2] : null) is { } code)
        {
            builder.AddContent(0, FlagImages.Image(code, 14, "", "margin-inline-end:6px"));
        }
        builder.AddContent(1, context.Label);
    };
}
```

`ValueRenderers.Add("country", ...)` replaces the built-in flag renderer. On pages, `<CountryFlag Code="DE" Size="16" />` and `<LanguageFlag Culture="de-AT" />` show a single flag.

### Facets elsewhere

The facet components work without the table, e.g. beside a chart or in a report:

```razor
<FacetPanel Groups="_groups" Selection="_selection" />           @* or <FacetBar ... /> *@

@code {
    private readonly FacetSelection _selection = new();
    private IReadOnlyList<FacetGroupDto> _groups = [];

    protected override async Task OnInitializedAsync()
    {
        _selection.Changed += () => InvokeAsync(LoadAsync);
        await LoadAsync();
    }

    private async Task LoadAsync()
    {
        var page = await OData.QueryAsync<OrderDto>("SalesOrders", new ODataQuery
        {
            Filter = _selection.ToFilter(), Top = 0, Facets = true, FacetContext = _selection.Context(null, _groups),
        });
        _groups = page.Facets;
        StateHasChanged();
    }
}
```

`FacetGroupView` shows one group (render `FacetStyles` once), `FacetSelection` holds the choice and writes the OData filter (`ToFilter()`, `GroupFilter(key)`), `Facets.View(group)` and `Facets.Combine(group)` tell you which view a group uses and how its values combine.

## Column filters

As in QuickGrid, every column can be filtered: the filter icon in the header (or *Filter* in the column menu) opens a small editor that fits the column's type. A filled icon shows that the column is filtered, and every filter appears as a chip above the table. The &times; of a chip removes that filter, *Clear all* removes all filters and facets.

| Column type | Editor | OData |
|---|---|---|
| text | *contains*, *starts with*, *equals* and a value | `contains(tolower(Name),'dri')`, `startswith(...)`, `Name eq 'Drill'` |
| numbers | *=*, *>*, *<*, *between* (a range slider between the smallest and largest value) | `Rate gt 3`, `Rate ge 3 and Rate le 10` |
| dates | *is*, *after*, *before*, *between* (whole days, a date range slider between the first and last day) | `Added ge 2026-02-01T00:00:00+01:00 and Added lt ...` |
| enums, yes/no | check boxes, several are alternatives | `(Kind eq 'Hand' or Kind eq 'Power')` |
| a column with a facet | the facet's options with their counts; a date or number range facet brings its histogram and slider | the facet's own filter |

**Facets and column filters are the same thing.** When the set has a facet on the column's property, the column filter shows that facet's options and counts, and ticking one there or in the facet menu is the same choice (same chip, same URL). A column on a navigation property uses the facet of its key: `Brand.Name` uses a facet on `BrandId`. The table gets the bounds of the *between* sliders from the server with two one-row queries ordered by the column (`$orderby=Price asc&$top=1`), within its own `Filter`.

The filters are added to the table's OData filter with `and`, so the server evaluates them. For [client entities](client-entities.md) the browser can do it too, because the filters only use what both understand (`eq`, `ne`, `gt`, `ge`, `lt`, `le`, `and`, `or`, `not`, `contains`, `startswith`, `endswith`, `tolower`). They are part of the table's state, so saved views, shared links and the address bar keep them.

### Turning them off and on

Column filters are on by default. Each level can change that:

```razor
@* the whole table *@
<CoworkeeDataTable T="ProductDto" EntitySet="Products" ColumnFilters="false" ...>
    <Columns>
        @* only this column, although the table has them off *@
        <PropertyColumn Property="p => p.Name" Filterable="true" />
        @* never this column *@
        <PropertyColumn Property="p => p.Description" Filterable="false" />
        @* only some operators *@
        <PropertyColumn Property="p => p.Barcode" FilterOperators="@(new() { FilterOperator.String.Equal })" />
    </Columns>
</CoworkeeDataTable>
```

Template columns have no property and cannot be filtered. You can also set this for the whole app, per type:

```csharp
builder.Services.AddCoworkeeClient(new Uri(builder.HostEnvironment.BaseAddress), options =>
{
    options.DataTable.ColumnFilters = true;   // default of every table
    options.DataTable.FilterOperators<DateTime>(FilterOperator.DateTime.After, FilterOperator.DateTime.Before, DataTableFilters.Between);
    options.DataTable.FilterOperators<Guid>(); // no operators: Guid columns are not filterable
});
```

The column's `Filterable`/`FilterOperators` come first, then the options for the type, then the defaults above.

### Your own editor

`FilterTemplate` on a column replaces the editor. It gets MudBlazor's `FilterContext`; add filter definitions with the column and one of MudBlazor's `FilterOperator`s and the table turns them into OData:

```razor
<PropertyColumn Property="p => p.Rate" Title="Rate">
    <FilterTemplate>
        <MudButton OnClick="@(() => context.Actions.ApplyFilterAsync(new FilterDefinition<ProductDto>
            { Id = Guid.NewGuid(), Column = context.FilterDefinition!.Column, Operator = FilterOperator.Number.GreaterThanOrEqual, Value = 4m }))">
            Rate 4 and up
        </MudButton>
    </FilterTemplate>
</PropertyColumn>
```

With `DataTableFilters.ToOData(...)` you turn such conditions into OData text yourself, e.g. for an `ITableDataSource`.

**Limits**: one editor per column (two filters for *between*); the filter applies to the property of the column, not to what a `CellTemplate` shows. Dates are filtered by whole days in the browser's time zone.

## Advanced filter

*Advanced filter* opens the [query builder](query-builder.md) above the rows: nested *all / any* groups of conditions on every property column, with operators and value editors that fit the type (enum values as choices, dates with *today*, *this week* or *in the last n days*, lists for *is any of*). The table combines this filter with the others, shows it as a chip and keeps it in the URL, saved views and shared links.

![Advanced filter](../assets/screenshots/advanced-filter.png){ .shot }

The fields are the property columns plus every reference facet that is no column (e.g. *Customer* as a choice of its facet values). `QueryFields` replaces them, for example to add a lookup that searches a referenced set:

```razor
<CoworkeeDataTable T="SalesOrderDto" EntitySet="SalesOrders" QueryFields="Fields" ...>

@code {
    private IReadOnlyList<QueryField> Fields => [
        new("Number", L["Number"], QueryFieldType.Text),
        new("Total", L["Total"], QueryFieldType.Number),
        new("CustomerId", L["Customer"], QueryFieldType.Guid) { Lookup = SearchCustomersAsync },
    ];
}
```

`Advanced` exposes the query (a `QueryGroup`); `options.DataTable.AdvancedFilter = false` hides the button in every table.

## Columns, grouping and views

Everything the user arranges is part of the table's state and can be saved, shared and reset.

- **Columns**: the column menu shows and hides columns (with *All*, *None* and a search) and reorders them by drag and drop. Column headers can be dragged to another place too, and their right edge resizes the column.
- **Grouping**: drag a column header onto the zone above the headers, use *Group* in the column's own menu or tick columns in the group menu. With several columns the groups are nested in the order of the chips; the &times; of a chip removes its level. Group rows show the value and the number of rows. They open and close one by one or all at once, and show the aggregates of the columns (`AggregateDefinition`, e.g. an average) below each group.
- **Sorting**: click several headers to sort by more than one column.
- **Density**: the density button switches between compact and comfortable rows; without a choice the theme decides.
- **Views**: the bookmark menu saves the current state under a name: search, facets (with the views users picked), column filters, the advanced filter, column order, visibility and widths, grouping, sorting, page size and density. A click brings it back, the save button overwrites it with the current state, the star makes it the default that opens with the table. *Reset* returns to the declared columns without filters.
- **Sharing**: the link button copies an address that opens the table exactly as it is, including the layout. The address bar itself keeps search, facets, column filters and the advanced filter (`?products=...`), so you can reload and bookmark a filtered list. `UrlState="false"` turns that off, `StateKey` names the parameter when a page shows two tables of one set. It also works the other way round: when a link or the assistant changes `?products=...` on the open page, the table applies the new search and filters and keeps its layout.

```razor
<CoworkeeDataTable T="ProductDto" EntitySet="Products" Expand="Brand" ...>
    <Columns>
        <PropertyColumn Property="p => p.Name" />
        <PropertyColumn Property="p => p.Brand!.Name" Title="Brand" />
        <PropertyColumn Property="p => p.Rate" Format="0.00" AggregateDefinition="AverageRate" />
    </Columns>
</CoworkeeDataTable>

@code {
    private static readonly AggregateDefinition<ProductDto> AverageRate = new() { Type = AggregateType.Avg, DisplayFormat = "Ø {value}", NumberFormat = "0.00" };
}
```

Columns are identified by their property (`Brand.Name`), template columns by their `Title`; columns without either (select, actions) stay where they are. Template columns can only be grouped with `Groupable="true"` and a `GroupBy`.

**Columns through navigations** (`p => p.Brand!.Name`, `o => o.OrderStatus.Code`, also deeper: `o => o.Supplier!.Organization!.Country!.Code`) need no stand-in object in the DTO. If any navigation on the way is null, the cell stays empty, even with a value type at the end (`o => o.Customer.Rating` shows nothing, not `0`). When the loaded page is grouped, the row goes into *(empty)*.

For this the table gives every `PropertyColumn` with a dotted path a null-safe cell, sort and group function, at every depth and also in the rows of open groups, unless the column sets its own `SortBy` or `GroupBy`. MudBlazor alone sorts and groups its rows through the plain expression, and the null checks of its cells only guard the last step. A path through two navigations therefore threw in every cell where the first one was null. A `CellTemplate` or `Editable="false"` did not help, because the grid reads the value for editing in any case.

The OData paths the table sends (`$orderby=Brand/Name`, `$apply=groupby((Brand/Name))`) do not change, and the server sorts and groups null navigations itself. Expressions that are not a plain member path (`p => p.Brand.Name.ToUpper()`) keep MudBlazor's behaviour.

**Groups of the whole result**: when grouped, the table lists every group of the filtered result with its row count. The groups are closed and sorted by value (descending when the grouping column is sorted descending), and values look the way their facet shows them (an enum's translated text). A single request counts them (`$apply=groupby`, or the browser's copy of a [client entity](client-entities.md)); no rows load until a group is opened.

An open group shows the groups of the next grouping column, and on the last level its rows. They are filtered to the group and sorted like the table without the grouping columns. Each group has its own pager, or scrolls inside itself in endless mode (as high as its rows, at most `EndlessHeight`). The rows keep the table's columns, row actions, row links, child rows, selection, order, hidden columns and widths.

Open groups stay open while filters, search or live updates reload the counts, and close when the grouping columns change. The total below the groups counts the whole result.

A table over a `DataSource`, or an `IODataClient` that does not implement `GroupAsync`, groups the loaded page instead. It sorts by the grouping columns first, so a group continues on the next page; group counts and aggregates only cover the loaded page. Decorators of `IODataClient` have to forward `GroupAsync` to the client they wrap.

**Where views are kept**: in the user setting `Table.Views` of the [settings module](../modules/settings.md), so they follow the user to every device. Without a signed-in user or without the settings module they stay in the browser's local storage. Replace `ITableViewStore` in DI to keep them somewhere else:

```csharp
builder.Services.AddScoped<ITableViewStore, MyTableViews>();
```

`CurrentState` returns the state as a `DataTableState` (only what differs from the declared layout), e.g. to build your own links; `DataTableState.Encode()` gives the value for the query parameter.

## Pages or endless scrolling

With `PageMode="FromSettings"` (the default) a table follows the setting **Table rows** (`DataTable.DefaultPageMode`): `Pager` (default) or `EndlessScroll`. Administrators set it for everyone under *Settings → System*, each user can override it under *My settings*; open tables switch as soon as it is saved. `PageMode="Pager"` or `PageMode="EndlessScroll"` fixes it for one table.

With pages, and when grouped, the rows scroll inside the table (`FillHeight`, default `true`). The table is at most `Height` high (default `EndlessHeight`, `calc(100vh - 300px)`). The column headers and the group zone stay at the top, the horizontal scrollbar stays at the bottom of the visible rows, and the pager or the total is right below them. So nobody has to scroll to the end of the page and back to use a wide or grouped list.

Below 960 px the page scrolls the table as before. Set `Height` to the space the page leaves for the table (e.g. `Height="600px"` or `Height="calc(100vh - 220px)"`), or use `FillHeight="false"` to let the page scroll the whole table.

Endless scrolling shows one list with a fixed header (`Height`, else `EndlessHeight`) and the total below it. Only the visible rows are rendered; the rows come in chunks of `PageSize` (at least 50) while scrolling and stay until the query changes, so scrolling back needs no request. The total is loaded separately (see [the total](#the-total)), and so are the facets, as with pages. Sorting, search, facets, column filters, selection, realtime reloads, export (always the whole filtered result) and client entities work as with pages.

When grouped, each open group scrolls on its own (see [groups of the whole result](#columns-grouping-and-views)). Where the table can only group the loaded page (a `DataSource`), it shows pages with the hint *Grouped rows are shown in pages.* and goes back to scrolling when the grouping is removed. A chunk that has started loading is loaded to the end even if the user scrolls on, so scrolling back and forth requests each chunk only once.

```razor
<CoworkeeDataTable T="SalesOrderDto" EntitySet="SalesOrders" PageMode="DataTablePageMode.EndlessScroll" EndlessHeight="70vh" ...>
```

### The total

The rows never wait for the total. A page asks the server without `$count`: on a large set with a selective filter, counting can take far longer than finding the first rows (measured: 0.1 s for 25 rows, 51 s for the same rows with `$count=true`).

- A first page with fewer rows than the page size already gives the total, so nothing is counted.
- Otherwise one request of its own (`$top=0&$count=true`, same filter) counts in the background. Meanwhile the pager shows *1-25 of many*, *next* opens the following page and *last page* is disabled; endless scrolling grows with the chunks that have arrived and shows *50+ rows* below the rows. When the count arrives, the pager or the total shows it without loading the rows again.
- If a user opens a page after the last row (because the rows ended exactly at a page), the table goes back to the last page.
- Sorting and paging keep the count. A new filter, search or facet choice cancels a count that is still running and starts its own. A reload (save, delete, a realtime change) counts again and keeps showing the old total until the new one arrives.
- `TotalCount` and `TotalCountChanged` only ever hold real totals: they change when the count (or a short page) has produced one.
- A [client entity](client-entities.md) that answers in the browser counts together with the rows, as before. Cards show their first page at once, and *Load more* stays until the total is reached. Groups are counted with their own request, as before. Exports do not ask for a count.

You don't have to configure this; every table works this way.

## Row links

`RowHref` makes each row lead somewhere, `OnRowClick` runs code instead. A click on the row opens it; clicks on its buttons and its checkbox do not. Every such row gets an open button in the action column, which keyboard users reach with Tab and Enter. With `RowHref` it is a real link (middle click, open in a new tab). `RowActions="false"` removes the action column, but a click on the row still works.

```razor
<CoworkeeDataTable T="EmployeeDto" EntitySet="Employees" RowHref="@(e => $"/people/{e.Id}")">
```

```razor
<CoworkeeDataTable T="EmployeeDto" EntitySet="Employees" OnRowClick="OpenAsync">
```

When a table has both, `RowHref` is used where it returns a link; rows for which it returns `null` call `OnRowClick`.

## Row classes

`RowClassFunc` gives a row extra CSS classes; `null` gives none. The library comes with `cw-row-error`: a tint and a bar at the start of the row in the theme's error colour, readable in light and dark mode. The request log marks rejected requests with it:

```razor
<CoworkeeDataTable T="RequestLogDto" EntitySet="RequestLog" RowClassFunc="@(e => e.StatusCode == 429 ? "cw-row-error" : null)">
```

Classes of your own work the same way; style them on `tr.your-class > td`. Clickable rows keep their `cw-clickable` class next to them.

## Export

The export button of the tool bar (`Exportable`, on by default) offers the current view as Excel, CSV and JSON: filter, search, facets, sort order and the visible property columns of the row itself, with the column titles as headers. Columns through a navigation such as `Brand.Name` are left out. `ExportFileName` is the name of the file, also when the server writes it.

For an OData set the server writes the file. A dialog shows the phase, the rows and the percentage with a *Cancel* button and saves the file through a one-time link. A large export is handed to the background, and a notification tells the user when it can be downloaded. Too many exports at once (`429`), an invalid query, a timeout or a lost connection are shown as errors. *Schedule export* (permission `DataTransfer.ExportSchedules`) mails the same view on a schedule. See [import and export](../web/import-export.md#progress-stream-and-one-time-download).

`ExportProgressDialog.ShowAsync(dialogs, title, entitySet, query, fileName)` opens the same dialog from a button of your own. You build the query with `ExportQueries.Of(format, odataQuery, columns, fileName)`; columns are field names or `(Field, Header)` pairs, escaped with `ExportColumns.Format`. CSV exports, both from the server and from a `DataSource`, escape values that spreadsheet programs would run as formulas.

## The assistant and the table

The [assistant](../modules/ai.md#guiding-the-user) can read and change every table on the user's behalf (`read_page`, `set_table_state`) and point at its parts (`highlight`). For this the search field, *New*, export, views and columns have the anchors `table:<key>:search|new|export|views|columns` (`data-guide`), and each facet has `facet:<key>:<group>`. Each row has the class `cw-guide-row-<id>` under `data-guide-table="<key>"` (anchor `row:<key>:<id>`). `<key>` is `StateKey`, or the entity set in lower case if there is none.

`OnCreateWith` receives the values of the assistant's `open_create`: "show me how to add a drill" opens the create dialog with *Drill* filled in, and the user saves it. Keys are properties of the row type (never `Id`), values have at most 500 characters. The *New* button calls it without values when `OnCreate` is not set.

```razor
<CoworkeeDataTable T="ProductDto" EntitySet="Products" OnCreateWith="CreateAsync" CreatePermission="@CatalogPermissions.Manage" ... />

@code {
    private Task CreateAsync(IReadOnlyDictionary<string, string> values) =>
        ProductDialog.ShowAsync(Dialogs, new ProductForm { Name = values.GetValueOrDefault("Name") ?? string.Empty });
}
```

## Edit dialogs

For plain models a generated dialog is enough:

```csharp
if (await Dialogs.ShowEditAsync("Edit brand", model) is { } saved)
{
    await Snackbar.RunAsync(() => Api.SaveBrandAsync(id, saved), "Brand saved");
}
```

Edit dialogs are full height side sheets that slide in from the side the user clicked on, with two columns on wide screens.

![Edit side sheet](../assets/screenshots/edit-sheet.png){ .shot }

Pass `meta => ...` to configure the `MudExObjectEditForm` (labels, order, editors). With a save function the dialog stays open and shows the messages of the API when saving fails:

```csharp
await Dialogs.ShowEditAsync(L["New product"], model, saved => Api.SaveProductAsync(id, saved), meta =>
{
    meta.Property(p => p.BrandId).WithLabel(L["Brand"])
        .RenderWith<ODataPicker, Guid>(p => p.Value)
        .WithAdditionalAttribute(nameof(ODataPicker.EntitySet), "Brands");
    meta.Property(p => p.ImageDataUrl).WithLabel(L["Image"]).RenderWith<ImageDataUrlEdit, string?>(p => p.Value);
});
```

| Editor | for |
|---|---|
| `ODataPicker` | a foreign key: searches an OData entity set by a text property |
| `OptionalODataPicker` | an optional foreign key (`Guid?`): like `ODataPicker`, clearing it gives null |
| `ImageDataUrlEdit` | a picture kept as data URL |

`TextProperty` of both pickers (default `Name`) takes several properties separated by commas: `.WithAdditionalAttribute(nameof(ODataPicker.TextProperty), "FirstName,LastName")` shows *Eva Schulz*, selects only these columns, sorts by them and finds a row when every typed word appears in one of them (*eva sch*).

### Chip lists

In an `ObjectEdit` meta, `ChipListMeta.RenderAsChips` renders an `IReadOnlyList<string>` property as chips over the full width of the form, with MudEx's `MudExTagField<string>`. A chip is added with Enter, a space, comma or line break, by pasting (a pasted list is split into chips) or when the user leaves the field. The &times; of a chip removes it. In the action you configure the tag field, e.g. `SearchFunc` (suggestions), `ValidateChip` (error text of an invalid value, `null` for a valid one) and `IsChipClosable` (chips that cannot be removed):

```csharp
meta.Property(f => f.Scopes).RenderAsChips(e =>
{
    e.Label = L["Scopes"];
    e.SearchFunc = (text, _) => Task.FromResult(known.Where(s => s.Contains(text, StringComparison.OrdinalIgnoreCase)));
    e.ValidateChip = s => ScopePattern().IsMatch(s) ? null : L["Letters, digits and . _ : - only"];
    e.IsChipClosable = s => s != "openid";
});
```

The property has to be an `IReadOnlyList<string>`. The configuring action sets component parameters directly, so the call has to be between `#pragma warning disable BL0005` and `restore`.

`ShowSideSheetAsync<TDialog>` opens your own dialog component the same way, `ConfirmAsync` asks before something that cannot be undone.

## A list look of your own

The table's tool bar, menus and action column are its default look. A page that needs another one (its own filter bar above the rows, a layout dialog, header menus that sort and filter, cards) keeps the table for rows, paging, queries and state and replaces only these parts. Every parameter below is optional; without them the table looks and behaves as before.

**Own column chooser.** `ColumnChooserContent` replaces the column menu in the tool bar; its context is the table. `LayoutColumns` lists the named columns in their order (`Key`, `Title`, `Visible`), `SetColumnsAsync(keys)` shows these columns in this order and hides the rest. A dialog with a live preview renders a second table of the same set (`Toolbar="false"`, `SavedViews="false"`, `UrlState="false"`, a small `PageSize`) and passes its columns on when the user clicks *Apply*:

```razor
<CoworkeeDataTable T="ShipmentDto" EntitySet="Shipments">
    <ColumnChooserContent>
        <MudButton OnClick="() => ChooseColumnsAsync(context)">@L["Columns"]</MudButton>
    </ColumnChooserContent>
    <Columns>...</Columns>
</CoworkeeDataTable>

@code {
    private async Task ChooseColumnsAsync(CoworkeeDataTable<ShipmentDto> table)
    {
        // the dialog shows table.LayoutColumns as pills and returns the visible keys in their order
        if (await LayoutDialog.ShowAsync(Dialogs, table.LayoutColumns) is { } visible)
        {
            await table.SetColumnsAsync(visible);
        }
    }
}
```

**Own views menu.** `ViewMenuContent` replaces the bookmark menu; `CurrentState` reads the whole state (search, facets, filters, columns, sort), `ApplyStateAsync(state)` restores one, also from code (before the first render it is applied once the grid exists). This is how you use layouts that are kept elsewhere, e.g. in the app's own settings; *Restore defaults* is `ApplyStateAsync(DataTableState.Empty)`.

```razor
<ViewMenuContent>
    <LayoutSelect Layouts="_layouts" Current="context.CurrentState" OnSelect="layout => context.ApplyStateAsync(layout.State)" />
</ViewMenuContent>
```

**Columns by drag and drop.** `ReorderableColumns` (on by default) lets users drag a column header to another place; the new order is part of `CurrentState` (`ColumnOrder`) like every other layout change, so views and `ApplyStateAsync` keep it.

**Own filter bar.** `Toolbar="false"` removes the tool bar and the filter chips above the rows. The page renders search, sort and facets itself and binds them: `@bind-SearchText` (the table also reports a text it set itself: its box, a view, the address), `@bind-Sort` (a list of `DataTableSort`; a header click reports back), `FacetGroups` with `Selection` for a `FacetBar` or `FacetPanel`, `FacetsLoaded` when new counts arrived and `TotalCount` / `TotalCountChanged` for "15,258 shipments":

```razor
<MudTextField @bind-Value="_search" Placeholder="@L["Search"]" DebounceInterval="500" />
<MudSelect T="DataTableSort" Value="_sort.FirstOrDefault()" ValueChanged="s => _sort = [s]">...</MudSelect>
@if (_table is not null)
{
    <FacetBar Groups="_table.FacetGroups" Selection="_table.Selection" />
}
<MudText>@L["{0:N0} shipments", _count]</MudText>

<CoworkeeDataTable T="ShipmentDto" EntitySet="Shipments" @ref="_table" Toolbar="false" @bind-SearchText="_search" @bind-Sort="_sort"
                   FacetsLoaded="_ => StateHasChanged()" TotalCountChanged="c => _count = c">
```

**Header menus with sort and facets.** `ColumnFilterSort="true"` puts *Sort* (*Ascending*, *Descending*) on top of every column filter. A column with a facet already lists the facet's values with their counts in its filter, from the server or from the browser's copy of a [client entity](client-entities.md) (see [column filters](#column-filters)). The header menu then sorts and filters in one place.

**No action column.** `RowActions="false"` drops the column with the open, edit, delete and history buttons. Rows with `RowHref` or `OnRowClick` still open on click, but they lose the keyboard link of the open button. Give the row or its first cell a link of its own where keyboard users need one.

**Cards.** `ItemTemplate` renders one card per row and `View` switches between `Table` (default) and `Cards`. The cards use the table's query (filter, search, facets, sort) in pages of `PageSize`. The first page loads as soon as the view switches (also from endless scrolling), the next one when the end of the cards scrolls into view (or by *Load more*). A click on a card opens it like a row. The grid stays hidden behind the cards, so columns and sort keep their state when the page switches back. The cards sit in a responsive grid; `--cw-card-width` (default `320px`) sets the smallest width of a card.

```razor
<MudToggleGroup T="DataTableView" @bind-Value="_view">...</MudToggleGroup>
<CoworkeeDataTable T="ShipmentDto" EntitySet="Shipments" View="_view" PageSize="20" RowHref="@(s => $"/shipments/{s.Id}")">
    <ItemTemplate>
        <ShipmentCard Shipment="context" />
    </ItemTemplate>
    <Columns>...</Columns>
</CoworkeeDataTable>
```

## Tool bar items

A package can put a component into the tool bar of every table over an OData set: register `new DataTableToolbarItem(typeof(MyComponent))` in DI. The component gets the table as parameter `Table` (`IDataTable`: `EntitySet`, `Expand`, `CurrentQuery`, `ReloadAsync()`). The [client entity switch](client-entities.md#the-switch-in-the-table) is added this way.

## Other data sources

By default the table queries `EntitySet` through OData. `DataSource` takes any `ITableDataSource<T>` instead, for example rows kept in the browser:

```csharp
public sealed class LocalProducts(ProductStore store) : ITableDataSource<ProductDto>
{
    public Task<ODataPage<ProductDto>> QueryAsync(ODataQuery query, CancellationToken cancellationToken = default) =>
        Task.FromResult(store.Query(query));
}
```

The query contains the OData text the table builds (filter from search and facets, order, `Top`/`Skip`), so the source has to answer that subset of OData. `EntitySet` still names the views and the URL parameter.

The facets come from the source too. The table sends a second query with `Top = 0`, `Count = false` and `Facets = true`; the facet choice is in `FacetContext`, separate from the rest of the filter (see [facets](#facets)). If a source calls an endpoint of its own, it sends the context along (header `Coworkee-Facets`, `FacetContextDto.Encode()`), and the endpoint passes it to `IODataQueries.QueryAsync<T>(route, set, query, facets: true, facetContext, ct)`. Each facet group is then counted without its own choice, as on the OData route. Without the context every group is counted with the whole filter. See [queries in code](../web/odata.md#queries-in-code).

CSV and JSON export use the source (every public property of a simple type, not only the visible columns); Excel export, scheduled exports and import stay with OData sets.
