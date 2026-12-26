# Query builder

With `QueryBuilder`, users build a filter visually: nested *all / any* groups of conditions, each with a field, an operator that fits the field's type and a value editor of that type. The component does not depend on where the data lives. The query is a plain model that can be translated to OData `$filter` text and to a LINQ expression, and saved as JSON.

The component, its model and both translators live in `Coworkee.Client.Blazor.Components.Query` and use only MudBlazor, so they work in any Blazor app. The [data table](data-table.md#advanced-filter) uses it as its *Advanced filter*.

![Query builder](../assets/screenshots/advanced-filter.png){ .shot }

```razor
<QueryBuilder Fields="Fields" @bind-Value="_query" Localize="text => L[text]" />

@code {
    private QueryGroup _query = new();

    private static readonly QueryField[] Fields =
    [
        new("Number", "Number", QueryFieldType.Text),
        new("Status", "Status", QueryFieldType.Enum) { Options = [new("Open", "Open"), new("Shipped", "On the way")] },
        new("Total", "Total", QueryFieldType.Number),
        new("OrderDate", "Order date", QueryFieldType.DateTime),
        new("Paid", "Paid", QueryFieldType.Boolean),
        new("Customer.Name", "Customer", QueryFieldType.Text),
        new("CustomerId", "Customer", QueryFieldType.Guid) { Lookup = SearchCustomersAsync },
    ];

    private string? Filter => ODataQueryTranslator.ToFilter(_query, Fields);
}
```

| Parameter | |
|---|---|
| `Fields` | the fields to offer |
| `Value`, `ValueChanged` | the query; the builder changes it in place and raises `ValueChanged` after each edit |
| `Localize` | translates the builder's English texts and operator names |
| `ShowPreview` | the preview as text, OData and JSON (default `true`) |
| `ShowImportExport` | JSON import and download (default `true`) |
| `MaxDepth` | how deep groups nest (3; 0 allows conditions only) |
| `Dense` | compact inputs (default `true`) |
| `Now` | "now" for relative dates; defaults to the local clock |

## Rearranging

Every condition and group has a drag handle, up and down buttons and an actions menu, so everything also works with the keyboard:

- drag a condition onto another to put it in front of it, or onto a group to put it at the end of that group; a group moves with its conditions
- the menu moves a node *into* any other group, *out of* its group, *wraps* it in a new group and *unwraps* a group (only if that does not change the meaning: the group is not negated and has one condition or the same *All* / *Any* as the group around it)
- tick conditions and press *Wrap selected* in their group to put them together in a new group
- you can change the *All* / *Any* switch of a group at any time

Nothing can be moved deeper than `MaxDepth`: the menu leaves out targets that are too deep, and dropping something there does nothing. The *Advanced filter* of the data table uses the same builder.

## Fields

A `QueryField` has a name (the property path, `Customer.Name` or `Customer/Name`), a label and a `QueryFieldType`:

| Type | Operators | Value editor |
|---|---|---|
| `Text` | contains, does not contain, equals, does not equal, starts with, ends with, is any of, is none of, is empty, is not empty | text; a list of entries for *is any of* |
| `Number` | =, &ne;, >, &ge;, <, &le;, between, not between, is any of, is none of | number |
| `Boolean` | is yes, is no | |
| `Date`, `DateTime` | is on, is not on, before, after, on or before, on or after, between, not between, today, this week, this month, this year, in the last n days, in the next n days | date picker, number of days |
| `Enum` | is any of, is none of, is, is not | choice of the `Options` |
| `Guid` | is, is not, is any of, is none of | choice of `Options`, search through `Lookup`, else text |

`Options` turn any field into a choice. `Lookup` searches for choices as the user types (`Func<string?, CancellationToken, Task<IReadOnlyList<QueryOption>>>`), and a rule remembers the labels of the values found that way. `Nullable = true` adds *is empty* and *is not empty*, `Operators` narrows the list of operators, `Category` groups the field picker.

`Flags = true` marks a `[Flags]` enum: *is* and *is any of* then test single flags (`Options has 'Express'`). In a data table the fields come from the columns. If the server has a facet for an enum property, the enum follows that facet: a client type marked `[Flags]` for an enum that is a plain one on the server compares with `eq`.

## Translating

```csharp
string? filter = ODataQueryTranslator.ToFilter(query, fields);              // OData $filter, null when nothing filters
Expression<Func<Order, bool>> predicate = LinqQueryTranslator.ToExpression<Order>(query, fields);
IQueryable<Order> rows = db.Orders.Where(query, fields);                     // EF Core translates it
IEnumerable<Order> local = orders.Where(query, fields);                      // in memory
string text = QueryDescriber.Describe(query, fields, l);                     // "Status is any of Open, On the way and Total is at least 100"
```

Both translators read a query the same way:

- text is compared ignoring case (`contains(tolower(Name),'drill')`, `Name.ToLower().Contains("drill")`) and null text never matches;
- dates are compared by whole days in the offset of `now` (the optional last argument of each translator, the local clock by default): *is on 11 Oct* is `ge 2026-10-11T00:00:00+02:00 and lt 2026-10-12T00:00:00+02:00`, *this week* starts on Monday;
- enums are compared by member name (`Status eq 'Shipped'`), so saved queries still work after an enum has been reordered;
- a missing navigation counts as null (`Customer.Name` of an order without customer);
- incomplete conditions and empty groups are left out, so a query being edited is always valid;
- quotes in values are doubled (`'O''Neil'`).

The tests run every operator through both translators and through the OData engine of [client entities](client-entities.md) and expect the same rows.

## Saving

```csharp
string json = QueryJson.Serialize(query);
QueryGroup? back = QueryJson.Deserialize(json);   // null for text that is no query
```

JSON uses names for enums and leaves empty values out:

```json
{"logic":"Or","children":[{"kind":"rule","field":"Status","operator":"In","values":["Open","Shipped"]},
 {"kind":"group","logic":"And","children":[{"kind":"rule","field":"Total","operator":"GreaterThanOrEqual","value":"100"}]}]}
```

Values are stored as culture-invariant text: numbers with a dot, dates as `yyyy-MM-dd`, enums by member name, so a query reads the same in every language. With the buttons of the preview, users download the query or load one from pasted JSON.

## Model

| Type | |
|---|---|
| `QueryGroup` | `Logic` (`And`, `Or`), `Not`, `Children`; `Rules()` walks all rules, `IsEmpty` |
| `QueryRule` | `Field`, `Operator`, `Value`, `Value2` (upper bound of *between*), `Values` (*is any of*), `Labels` |
| `QueryOperators` | `For(field)`, `NeedsValue`, `IsList`, `IsRange`, `IsComplete`, `Label(op, type)` |
| `QueryDates` | the day range of a date rule |

For a custom layout you can also render the pieces on their own: `QueryGroupEditor`, `QueryRuleEditor` and `QueryValueEditor`.
