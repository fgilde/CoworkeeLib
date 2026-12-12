using System.Text.Json;
using Coworkee.Client.Blazor.Data;
using Coworkee.Client.Blazor.Localization;
using Coworkee.Contracts.Data;

namespace Coworkee.Client.Blazor.Ai;

/// <summary>
/// <c>set_table_state</c>: changes what an open list shows (search, facets, sort, columns, a saved view) as the user would in its tool bar. Facet values
/// are matched against the options the server sent (label or value, any case); their OData comes from those options, never from the model.
/// </summary>
internal sealed class AssistantSetTableStateAction(AssistantSurface surface, ITableViewStore views, CoworkeeLocalizer l) : IAssistantClientAction
{
    private const int MaxValues = 30;
    private const int MaxText = 200;

    public string Name => "set_table_state";

    public string Description =>
        "Changes what a list on the open page shows, as the user would in its tool bar: search text, facet values (group and values by the labels read_page or "
        + "list_facets give), sort, visible columns or a saved view. Groups you name replace their values, the others stay unless clear is true. "
        + "Answers applied with the new total (null while it is still counted), or which group or value was not found with the available ones.";

    public bool Answers => true;

    public JsonElement Parameters { get; } = AssistantArguments.Schema(
        """
        {"type":"object","properties":{
        "table":{"type":"string","description":"Data set or key of the list; leave out when the page has one list"},
        "search":{"type":"string","description":"Search text; empty clears it"},
        "facets":{"type":"array","items":{"type":"object","properties":{"group":{"type":"string"},"values":{"type":"array","items":{"type":"string"}},"exclude":{"type":"boolean"}},"required":["group","values"]}},
        "sort":{"type":"array","items":{"type":"object","properties":{"field":{"type":"string"},"descending":{"type":"boolean"}},"required":["field"]}},
        "columns":{"type":"array","items":{"type":"string"},"description":"The columns to show, in this order"},
        "view":{"type":"string","description":"Name of a saved view to start from"},
        "clear":{"type":"boolean","description":"Start from no search, facets and filters"}}}
        """);

    public async Task<AssistantActionResult> RunAsync(JsonElement arguments, CancellationToken cancellationToken)
    {
        var wantsFacets = arguments.ValueKind == JsonValueKind.Object && arguments.TryGetProperty("facets", out var asked) && asked.ValueKind == JsonValueKind.Array
            && asked.GetArrayLength() > 0;
        var table = await FindAsync(surface, AssistantArguments.String(arguments, "table"), wantsFacets, cancellationToken);
        if (table is null)
        {
            return new AssistantActionResult(false, l["No list to change on this page"], Answer: new NoTable("no_table", [.. surface.Tables.Select(t => t.EntitySet)]));
        }

        var state = table.State;
        var missing = new List<string>();
        var available = new List<string>();
        if (AssistantArguments.String(arguments, "view") is { } name)
        {
            var saved = await views.GetAsync(table.EntitySet);
            if (saved.FirstOrDefault(v => Same(v.Name, name)) is { } view)
            {
                state = view.State;
            }
            else
            {
                missing.Add(Clip(name));
                available.AddRange(saved.Select(v => v.Name));
            }
        }

        if (arguments.TryGetProperty("clear", out var clear) && clear.ValueKind == JsonValueKind.True)
        {
            state = state with { Search = null, Facets = [], ColumnFilters = null, Advanced = null };
        }

        if (arguments.TryGetProperty("search", out var search) && search.ValueKind == JsonValueKind.String)
        {
            state = state with { Search = search.GetString() is { Length: > 0 } text ? Clip(text) : null };
        }

        if (arguments.TryGetProperty("facets", out var facets) && facets.ValueKind == JsonValueKind.Array)
        {
            state = state with { Facets = Facets(state.Facets, facets, table.Facets, missing, available) };
        }

        if (arguments.TryGetProperty("sort", out var sort) && sort.ValueKind == JsonValueKind.Array)
        {
            state = state with { Sort = Sort(sort, table, missing, available) };
        }

        List<string>? columns = null;
        if (arguments.TryGetProperty("columns", out var shown) && shown.ValueKind == JsonValueKind.Array)
        {
            columns = [];
            foreach (var text in Strings(shown))
            {
                if (Column(table, text) is { } key)
                {
                    columns.Add(key);
                }
                else
                {
                    missing.Add(text);
                    available.AddRange(table.Columns.Select(c => c.Title));
                }
            }
        }

        if (missing.Count > 0)
        {
            return new AssistantActionResult(false, l["Not found in the list: {0}", string.Join(", ", missing)],
                Answer: new NotFound("not_found", missing, [.. available.Distinct(StringComparer.Ordinal).Take(AssistantReadPageAction.MaxOptions)]));
        }

        var total = await table.ApplyAsync(state);
        if (columns is { Count: > 0 })
        {
            await table.SetColumnsAsync(columns);
        }

        return new AssistantActionResult(true, total is { } rows ? l["Changed the list: {0} rows", rows] : l["Changed the list"], Answer: new Applied("applied", total));
    }

    // groups named replace their values; a group by key or label, values by label or value; only options the server sent
    private static IReadOnlyList<SelectedFacet> Facets(
        IReadOnlyList<SelectedFacet> current, JsonElement asked, IReadOnlyList<FacetGroupDto> groups, List<string> missing, List<string> available)
    {
        var chosen = current.ToList();
        foreach (var item in asked.EnumerateArray().Where(i => i.ValueKind == JsonValueKind.Object).Take(AssistantReadPageAction.MaxFacetGroups))
        {
            var name = AssistantArguments.String(item, "group") ?? string.Empty;
            if (groups.FirstOrDefault(g => Same(g.Key, name) || Same(g.Label, name)) is not { } group)
            {
                missing.Add(Clip(name));
                available.AddRange(groups.Select(g => g.Label));
                continue;
            }

            if (group.Type is FacetKind.Range or FacetKind.DateRange)
            {
                missing.Add($"{group.Label} (ranges are not supported)");
                continue;
            }

            var exclude = item.TryGetProperty("exclude", out var flag) && flag.ValueKind == JsonValueKind.True;
            var values = item.TryGetProperty("values", out var list) && list.ValueKind == JsonValueKind.Array ? Strings(list) : [];
            var picked = new List<SelectedFacet>();
            foreach (var value in values)
            {
                if (group.Options.FirstOrDefault(o => Same(o.Label, value) || Same(ValueText(o.Value), value)) is { } option)
                {
                    picked.Add(new SelectedFacet(group.Key, group.Label, group.GroupOperator, option.Label, option.OData)
                    {
                        Exclude = exclude, Display = group.Display, Field = group.Field,
                    });
                }
                else
                {
                    missing.Add(value);
                    available.AddRange(group.Options.Select(o => o.Label));
                }
            }

            chosen.RemoveAll(f => f.GroupKey == group.Key);
            chosen.AddRange(picked);
        }

        return chosen;
    }

    private static List<DataTableSort> Sort(JsonElement asked, IAssistantTable table, List<string> missing, List<string> available)
    {
        var sorts = new List<DataTableSort>();
        foreach (var item in asked.EnumerateArray().Where(i => i.ValueKind == JsonValueKind.Object).Take(5))
        {
            var field = AssistantArguments.String(item, "field") ?? string.Empty;
            if (Column(table, field) is { } key)
            {
                sorts.Add(new DataTableSort(key, item.TryGetProperty("descending", out var down) && down.ValueKind == JsonValueKind.True));
            }
            else
            {
                missing.Add(Clip(field));
                available.AddRange(table.Columns.Select(c => c.Title));
            }
        }

        return sorts;
    }

    private static string? Column(IAssistantTable table, string text) => table.Columns.FirstOrDefault(c => Same(c.Key, text) || Same(c.Title, text))?.Key;

    private static List<string> Strings(JsonElement list) =>
        [.. list.EnumerateArray().Where(v => v.ValueKind == JsonValueKind.String).Select(v => Clip(v.GetString()!)).Take(MaxValues)];

    private static string? ValueText(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.String => value.GetString(),
        JsonValueKind.Number or JsonValueKind.True or JsonValueKind.False => value.GetRawText(),
        _ => null,
    };

    // "Transport mode", "transportMode" and "TRANSPORT_MODE" are one name
    /// <summary>The list the model named (entity set or key, loosely), else the only one on the page.</summary>
    // a page the turn just opened (navigate, then set_table_state) registers its list and loads its facets a moment later
    private static readonly TimeSpan Settle = TimeSpan.FromSeconds(3);

    // ponytail: polls every 50 ms for at most Settle; a registration event if pages ever take longer
    private static async Task<IAssistantTable?> FindAsync(AssistantSurface surface, string? wanted, bool facets, CancellationToken cancellationToken)
    {
        var until = DateTime.UtcNow + Settle;
        while (true)
        {
            var table = Find(surface.Tables, wanted);
            if ((table is not null && (!facets || table.Facets.Count > 0)) || DateTime.UtcNow >= until)
            {
                return table;
            }

            await Task.Delay(50, cancellationToken);
        }
    }

    internal static IAssistantTable? Find(IReadOnlyList<IAssistantTable> tables, string? wanted) => wanted is null
        ? (tables.Count == 1 ? tables[0] : null)
        : tables.FirstOrDefault(t => Same(t.EntitySet, wanted) || Same(t.Key, wanted));

    private static bool Same(string? a, string? b) =>
        a is not null && b is not null && (string.Equals(a, b, StringComparison.OrdinalIgnoreCase) || (Normalize(a) is { Length: > 0 } name && name == Normalize(b)));

    private static string Normalize(string text) => new([.. text.Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant)]);

    private static string Clip(string text) => text.Length > MaxText ? text[..MaxText] : text;

    private sealed record Applied(string Status, long? Total);

    private sealed record NotFound(string Status, IReadOnlyList<string> Missing, IReadOnlyList<string> Available);

    private sealed record NoTable(string Status, IReadOnlyList<string> Tables);
}
