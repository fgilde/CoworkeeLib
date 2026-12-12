using System.Text.Json;
using Bunit;
using Coworkee.Client.Blazor.Ai;
using Coworkee.Client.Blazor.Components.Data;
using Coworkee.Client.Blazor.Data;
using Coworkee.Contracts.Data;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Gadget = Coworkee.Client.Blazor.Tests.DataTableStateTests.Gadget;

namespace Coworkee.Client.Blazor.Tests;

// the assistant reads and changes the open list: read_page, set_table_state
public sealed class AssistantSurfaceTests : ClientTestBase
{
    private static readonly FacetOptionDto Air = new(JsonSerializer.SerializeToElement("AIR"), "Air", true, 3, "TransportMode eq 'AIR'");
    private static readonly FacetOptionDto Sea = new(JsonSerializer.SerializeToElement("SEA"), "Sea", true, 5, "TransportMode eq 'SEA'");
    private static readonly FacetGroupDto Mode = new("TransportMode", "Transport mode", "TransportMode", FacetKind.CheckboxList, FacetOperator.Or, [Air, Sea], true, 0);
    private static readonly FacetGroupDto Added = new("Added", "Added", "Added", FacetKind.DateRange, FacetOperator.And, [], false, 1);
    private readonly ITableViewStore _views = Substitute.For<ITableViewStore>();

    public AssistantSurfaceTests()
    {
        var odata = new FakeODataClient().With("Gadgets", new Gadget(Guid.CreateVersion7(), "Drill", "Tools"), new Gadget(Guid.CreateVersion7(), "Lamp", "Light")).WithFacets(Mode, Added);
        Services.AddSingleton<IODataClient>(odata);
        Services.AddSingleton(_views);
        _views.GetAsync("Gadgets").Returns([new SavedTableView("Mine", new DataTableState("lamp", [], []))]);
        AddAuthorization().SetAuthorized("Ada");
    }

    private static CancellationToken Ct => Xunit.TestContext.Current.CancellationToken;

    private async Task<JsonElement> RunAsync(string name, string arguments)
    {
        var action = Services.GetServices<IAssistantClientAction>().Single(a => a.Name == name);
        action.Answers.ShouldBeTrue();
        var result = await action.RunAsync(JsonDocument.Parse(arguments).RootElement, Ct);
        return JsonSerializer.SerializeToElement(result.Answer, Contracts.CoworkeeJson.Web);
    }

    private IRenderedComponent<CoworkeeDataTable<Gadget>> RenderTable()
    {
        var table = Render<CoworkeeDataTable<Gadget>>(p => p.Add(t => t.EntitySet, "Gadgets").Add(t => t.SearchFields, ["Name"]).Add(t => t.Columns, DataTableStateTests.Columns()));
        table.WaitForAssertion(() => table.Instance.FacetGroups.Count.ShouldBe(2));
        return table;
    }

    private static IEnumerable<string> Labels(JsonElement list) => list.EnumerateArray().Select(e => e.GetString()!);

    [Fact]
    public async Task Read_page_lists_the_open_table_with_its_state_and_facets()
    {
        RenderTable();

        var page = await RunAsync("read_page", "{}");

        var table = page.GetProperty("tables").EnumerateArray().Single();
        table.GetProperty("entitySet").GetString().ShouldBe("Gadgets");
        table.GetProperty("key").GetString().ShouldBe("gadgets");
        table.GetProperty("total").GetInt64().ShouldBe(2);
        table.GetProperty("selected").GetInt32().ShouldBe(0);
        var group = table.GetProperty("facetGroups").EnumerateArray().First();
        (group.GetProperty("key").GetString(), group.GetProperty("label").GetString()).ShouldBe(("TransportMode", "Transport mode"));
        group.GetProperty("options").EnumerateArray().Select(o => (o.GetProperty("label").GetString(), o.GetProperty("count").GetInt32())).ShouldBe([("Air", 3), ("Sea", 5)]);
        table.GetProperty("columns").EnumerateArray().Select(c => c.GetProperty("key").GetString()).ShouldBe(["Name", "Category"]);
        // counts and labels only: no row values
        page.GetRawText().ShouldNotContain("Drill");
        page.GetProperty("record").ValueKind.ShouldBe(JsonValueKind.Null);
    }

    [Fact]
    public async Task Set_table_state_maps_facet_labels_to_the_server_options()
    {
        var table = RenderTable();

        var answer = await RunAsync("set_table_state", """{"facets":[{"group":"transport mode","values":["air"]}]}""");

        answer.GetProperty("status").GetString().ShouldBe("applied");
        answer.GetProperty("total").GetInt64().ShouldBe(2);
        var chosen = table.Instance.CurrentState.Facets.ShouldHaveSingleItem();
        (chosen.GroupKey, chosen.Label, chosen.OData).ShouldBe(("TransportMode", "Air", Air.OData));
        table.WaitForAssertion(() => Services.GetRequiredService<NavigationManager>().Uri.ShouldContain("gadgets="));
        // a value matches by its value too, and a group named again replaces its values
        await RunAsync("set_table_state", """{"facets":[{"group":"TransportMode","values":["SEA"],"exclude":true}]}""");
        var replaced = table.Instance.CurrentState.Facets.ShouldHaveSingleItem();
        (replaced.Label, replaced.Exclude).ShouldBe(("Sea", true));
    }

    [Fact]
    public async Task Set_table_state_answers_applied_at_once_when_the_count_is_slow()
    {
        // full pages without a count: the table counts in the background, and this count never comes
        Services.AddSingleton<IODataClient>(new SlowCount(new FakeODataClient()
            .With("Gadgets", new Gadget(Guid.CreateVersion7(), "Drill", "Tools"), new Gadget(Guid.CreateVersion7(), "Lamp", "Light")).WithFacets(Mode, Added)));
        var table = Render<CoworkeeDataTable<Gadget>>(p => p.Add(t => t.EntitySet, "Gadgets").Add(t => t.SearchFields, ["Name"]).Add(t => t.PageSize, 2)
            .Add(t => t.Columns, DataTableStateTests.Columns()));
        table.WaitForAssertion(() => table.Instance.FacetGroups.Count.ShouldBe(2));
        var timer = System.Diagnostics.Stopwatch.StartNew();

        var answer = await RunAsync("set_table_state", """{"search":"dri"}""");

        answer.GetProperty("status").GetString().ShouldBe("applied");
        answer.GetProperty("total").ValueKind.ShouldBe(JsonValueKind.Null);
        timer.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(4));
        table.Instance.CurrentState.Search.ShouldBe("dri");
    }

    [Fact]
    public async Task A_table_disposed_while_it_loads_never_joins_the_surface()
    {
        // the saved views answer only after the table left the page
        var views = new TaskCompletionSource<IReadOnlyList<SavedTableView>>();
        _views.GetAsync("Gadgets").Returns(views.Task);
        Render<CoworkeeDataTable<Gadget>>(p => p.Add(t => t.EntitySet, "Gadgets").Add(t => t.Columns, DataTableStateTests.Columns()));

        await DisposeComponentsAsync();
        views.SetResult([]);
        await Task.Delay(200, Ct);

        Services.GetRequiredService<AssistantSurface>().Tables.ShouldBeEmpty();
    }

    private sealed class SlowCount(IODataClient inner) : IODataClient
    {
        public async Task<ODataPage<T>> QueryAsync<T>(string entitySet, ODataQuery query, CancellationToken cancellationToken = default)
        {
            if (query is { Top: 0, Count: true })
            {
                await Task.Delay(Timeout.Infinite, cancellationToken);
            }

            var page = await inner.QueryAsync<T>(entitySet, query, cancellationToken);
            return page with { Count = null };
        }
    }

    [Fact]
    public async Task Set_table_state_refuses_unknown_values_and_lists_the_available_ones()
    {
        var table = RenderTable();

        var answer = await RunAsync("set_table_state", """{"facets":[{"group":"Transport mode","values":["Rail"]}]}""");

        answer.GetProperty("status").GetString().ShouldBe("not_found");
        Labels(answer.GetProperty("missing")).ShouldBe(["Rail"]);
        Labels(answer.GetProperty("available")).ShouldBe(["Air", "Sea"]);
        table.Instance.CurrentState.Facets.ShouldBeEmpty();
        (await RunAsync("set_table_state", """{"facets":[{"group":"Colour","values":["Red"]}]}""")).GetProperty("available").EnumerateArray().Select(e => e.GetString())
            .ShouldBe(["Transport mode", "Added"]);
        (await RunAsync("set_table_state", """{"facets":[{"group":"Added","values":["today"]}]}""")).GetProperty("status").GetString().ShouldBe("not_found");
    }

    [Fact]
    public async Task Set_table_state_never_takes_odata_from_the_model()
    {
        var table = RenderTable();

        var answer = await RunAsync("set_table_state", """{"facets":[{"group":"Transport mode","values":["TransportMode eq 'Air' or 1 eq 1"]}]}""");

        answer.GetProperty("status").GetString().ShouldBe("not_found");
        table.Instance.CurrentState.Facets.ShouldBeEmpty();
    }

    [Fact]
    public async Task Set_table_state_clears_sorts_and_applies_a_saved_view()
    {
        var table = RenderTable();
        await RunAsync("set_table_state", """{"search":"dri","facets":[{"group":"Transport mode","values":["Air"]}]}""");
        table.Instance.CurrentState.Search.ShouldBe("dri");

        (await RunAsync("set_table_state", """{"clear":true,"sort":[{"field":"name","descending":true}]}""")).GetProperty("status").GetString().ShouldBe("applied");
        table.WaitForAssertion(() =>
        {
            var state = table.Instance.CurrentState;
            (state.Search, state.Facets.Count).ShouldBe((null, 0));
            state.Sort.ShouldNotBeNull().ShouldHaveSingleItem().ShouldBe(new DataTableSort("Name", true));
        });

        (await RunAsync("set_table_state", """{"view":"mine"}""")).GetProperty("status").GetString().ShouldBe("applied");
        table.Instance.CurrentState.Search.ShouldBe("lamp");
        (await RunAsync("set_table_state", """{"view":"Theirs"}""")).GetProperty("available").EnumerateArray().Select(e => e.GetString()).ShouldBe(["Mine"]);
    }

    [Fact]
    public async Task Read_page_without_a_table_answers_address_and_title()
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo("/somewhere");

        var page = await RunAsync("read_page", "{}");

        page.GetProperty("address").GetString().ShouldBe("/somewhere");
        page.GetProperty("tables").GetArrayLength().ShouldBe(0);
        (await RunAsync("set_table_state", """{"search":"x"}""")).GetProperty("status").GetString().ShouldBe("no_table");
    }

    [Fact]
    public async Task A_disposed_table_leaves_the_surface()
    {
        var surface = Services.GetRequiredService<AssistantSurface>();
        var table = RenderTable();
        surface.Tables.ShouldHaveSingleItem();
        using (surface.ShowRecord("Gadgets", "42"))
        {
            (await RunAsync("read_page", "{}")).GetProperty("record").GetProperty("id").GetString().ShouldBe("42");
        }

        surface.Record.ShouldBeNull();
        table.Instance.Dispose();
        surface.Tables.ShouldBeEmpty();
    }

    [Fact]
    public async Task Open_create_opens_the_tables_create_dialog_prefilled()
    {
        IReadOnlyDictionary<string, string>? received = null;
        var table = Render<CoworkeeDataTable<Gadget>>(p => p.Add(t => t.EntitySet, "Gadgets").Add(t => t.Columns, DataTableStateTests.Columns())
            .Add(t => t.OnCreateWith, values => received = values));

        var answer = await RunAsync("open_create", JsonSerializer.Serialize(new { values = new { name = "Drill", Hack = "x", Id = Guid.Empty.ToString(), Category = new string('x', 501) } }));

        answer.GetProperty("status").GetString().ShouldBe("opened");
        // known writable properties only, in their own spelling; never the key, nothing too long
        table.WaitForAssertion(() => received.ShouldNotBeNull().ShouldBe(new Dictionary<string, string> { ["Name"] = "Drill" }));
    }

    [Fact]
    public async Task Open_create_without_values_support_opens_the_plain_dialog()
    {
        var opened = 0;
        var table = Render<CoworkeeDataTable<Gadget>>(p => p.Add(t => t.EntitySet, "Gadgets").Add(t => t.Columns, DataTableStateTests.Columns()).Add(t => t.OnCreate, () => opened++));

        var answer = await RunAsync("open_create", """{"values":{"Name":"Drill"}}""");

        answer.GetProperty("status").GetString().ShouldBe("opened_without_values");
        table.WaitForAssertion(() => opened.ShouldBe(1));
    }

    [Fact]
    public async Task Open_create_answers_no_create_without_create_or_permission()
    {
        var opened = 0;
        Api.GetMyPermissionsAsync(default).ReturnsForAnyArgs([]);
        Render<CoworkeeDataTable<Gadget>>(p => p.Add(t => t.EntitySet, "Gadgets").Add(t => t.Columns, DataTableStateTests.Columns())
            .Add(t => t.OnCreate, () => opened++).Add(t => t.CreatePermission, "Gadgets.Create"));

        var refused = await RunAsync("open_create", "{}");

        refused.GetProperty("status").GetString().ShouldBe("no_create");
        opened.ShouldBe(0);
    }

    [Fact]
    public async Task Open_create_answers_no_create_for_a_list_that_creates_nothing_and_no_table_without_one()
    {
        (await RunAsync("open_create", "{}")).GetProperty("status").GetString().ShouldBe("no_table");
        Render<CoworkeeDataTable<Gadget>>(p => p.Add(t => t.EntitySet, "Gadgets").Add(t => t.Columns, DataTableStateTests.Columns()));

        (await RunAsync("open_create", "{}")).GetProperty("status").GetString().ShouldBe("no_create");
    }
}
