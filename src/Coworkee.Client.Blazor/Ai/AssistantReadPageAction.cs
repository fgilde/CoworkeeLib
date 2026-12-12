using System.Text.Json;
using Coworkee.Client.Blazor.Localization;
using Microsoft.AspNetCore.Components;

namespace Coworkee.Client.Blazor.Ai;

/// <summary>
/// <c>read_page</c>: what the user is looking at, from what the page already loaded: address, title, its lists (state, total, ticked rows, facets
/// with counts, columns) and the record of a detail page. No row values: rows are read with query_data, under the user's rights.
/// </summary>
internal sealed class AssistantReadPageAction(NavigationManager nav, AssistantSurface surface, AssistantPageCatalog catalog, GuideSpotlight spotlight, CoworkeeLocalizer l) : IAssistantClientAction
{
    internal const int MaxAnchors = 50;
    internal const int MaxTables = 5;
    internal const int MaxFacetGroups = 20;
    internal const int MaxOptions = 30;
    private const int MaxColumns = 30;

    public string Name => "read_page";

    public string Description =>
        "Reads what the user is looking at: the address and title of the open page, its lists (data set, search, chosen facets, sort, total, ticked rows, "
        + "the facets with their values and counts, the columns), the record a detail page shows, its tabs and the places highlight can show (anchors). "
        + "Use it before set_table_state and for \"these\" or \"this one\".";

    public bool Answers => true;

    public JsonElement Parameters { get; } = AssistantArguments.Schema("""{"type":"object","properties":{}}""");

    public async Task<AssistantActionResult> RunAsync(JsonElement arguments, CancellationToken cancellationToken)
    {
        var address = "/" + nav.ToBaseRelativePath(nav.Uri);
        var title = (await catalog.ResolveAsync(address, cancellationToken)).Title;
        var tables = surface.Tables.Take(MaxTables).Select(t =>
        {
            var state = t.State;
            return new TableAnswer(
                t.EntitySet, t.Key, state.Search,
                [.. state.Facets.Select(f => new FacetAnswer(f.GroupLabel, f.Label, f.Exclude))],
                state.Sort?.Select(s => new SortAnswer(s.Column, s.Descending)).ToList(),
                t.Total, t.Selected,
                [.. t.Facets.Take(MaxFacetGroups).Select(g => new FacetGroupAnswer(g.Key, g.Label, [.. g.Options.Take(MaxOptions).Select(o => new OptionAnswer(o.Label, o.Count))]))],
                [.. t.Columns.Take(MaxColumns).Select(c => new ColumnAnswer(c.Key, c.Title, c.Visible))]);
        }).ToList();
        var record = surface.Record is { } shown ? new RecordAnswer(shown.EntitySet, shown.Id) : null;
        var tabs = surface.Tabs.Select(t => new TabsAnswer(t.Host, t.Active(), t.Tabs)).ToList();
        IReadOnlyList<GuideAnchorInfo> anchors;
        try
        {
            anchors = [.. (await spotlight.AnchorsAsync(cancellationToken)).Take(MaxAnchors)];
        }
        catch (Microsoft.JSInterop.JSException)
        {
            anchors = [];
        }

        var creates = surface.Creates.Select(c => new CreateAnswer(c.Key, c.Title)).ToList();
        return new AssistantActionResult(true, l["Read the page {0}", title ?? address], Answer: new PageAnswer(address, title, tables, record, tabs, anchors, creates));
    }

    private sealed record PageAnswer(
        string Address, string? Title, IReadOnlyList<TableAnswer> Tables, RecordAnswer? Record, IReadOnlyList<TabsAnswer> Tabs, IReadOnlyList<GuideAnchorInfo> Anchors,
        IReadOnlyList<CreateAnswer> Creates);

    // the page's own create dialogs (open_create table=<key>)
    private sealed record CreateAnswer(string Key, string Title);

    private sealed record TabsAnswer(string Host, string? Active, IReadOnlyList<AssistantTab> Tabs);

    private sealed record TableAnswer(
        string EntitySet, string Key, string? Search, IReadOnlyList<FacetAnswer> Facets, IReadOnlyList<SortAnswer>? Sort, long Total, int Selected,
        IReadOnlyList<FacetGroupAnswer> FacetGroups, IReadOnlyList<ColumnAnswer> Columns);

    private sealed record FacetAnswer(string Group, string Value, bool Exclude);

    private sealed record SortAnswer(string Field, bool Descending);

    private sealed record FacetGroupAnswer(string Key, string Label, IReadOnlyList<OptionAnswer> Options);

    private sealed record OptionAnswer(string Label, int Count);

    private sealed record ColumnAnswer(string Key, string Title, bool Visible);

    private sealed record RecordAnswer(string EntitySet, string Id);
}
