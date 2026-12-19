using Bunit;
using Coworkee.Client.Blazor.DynamicEntities.Api;
using Coworkee.Client.Blazor.DynamicEntities.Components;
using Coworkee.Client.Blazor.DynamicEntities.Pages;
using Coworkee.Contracts.DynamicEntities;
using Microsoft.Extensions.DependencyInjection;
using MudBlazor;
using NSubstitute;

namespace Coworkee.Client.Blazor.DynamicEntities.Tests;

public sealed class DynamicListTests : DynamicTestBase
{
    private static readonly Guid First = Guid.Parse("6f1b7c1e-3a59-4c43-9d55-0d7c3f0c2a11");

    public DynamicListTests()
    {
        OData.Rows["Moves"] =
        [
            $$"""{"Id":"{{First}}","SchemaVersion":2,"Display":"M-1","Number":"M-1","Volume":7.50000000,"Reference":"R-1","Customer":{"Id":"{{Guid.NewGuid()}}","Display":"Acme"},"Internal":"not-a-column"}""",
        ];
        Render<MudPopoverProvider>();
    }

    private IRenderedComponent<DynamicList> List(string set = "Moves") => Render<DynamicList>(p => p.Add(l => l.Set, set));

    private static string[] Headers(IRenderedComponent<DynamicList> list) =>
        [.. list.FindAll("th.mud-table-cell .sortable-column-header").Select(h => h.TextContent.Trim()).Where(t => t.Length > 0)];

    // a moment as the server may answer it, in an offset that is not the one of this machine
    private static readonly DateTimeOffset Arrival = new(2026, 1, 5, 10, 30, 0, TimeZoneInfo.Local.GetUtcOffset(new DateTime(2026, 1, 5)) + TimeSpan.FromHours(-3));

    private int RowQueries => OData.Queries.Count(q => q.Set == "Moves");

    [Fact]
    public void The_table_shows_the_list_properties_in_schema_order_with_translated_titles()
    {
        var list = List();

        list.WaitForAssertion(() => Headers(list).ShouldBe(["Number", "Volume", "Reference", "Customer", "Price", "Day", "Total", "Secret"]));
        // a property that is no column of the list has none, and the page has the schema's title
        list.Markup.ShouldNotContain("not-a-column");
        list.Find("[data-testid='page-header']").TextContent.ShouldContain("Moves");
        // the record a reference leads to shows by its display, which the query expands
        list.WaitForAssertion(() => list.Markup.ShouldContain("Acme"));
        OData.Queries.First(q => q.Set == "Moves").Query.Expand.ShouldBe("Customer");
        list.Markup.ShouldContain("R-1");
        // a number shows without the zeros of its column's scale (found in the browser: 12.50000000)
        list.Markup.ShouldContain(7.5m.ToString(System.Globalization.CultureInfo.CurrentCulture));
        list.Markup.ShouldNotContain("50000000");
    }

    [Fact]
    public async Task Titles_follow_the_users_language_with_english_as_fallback()
    {
        var l = Services.GetRequiredService<Localization.CoworkeeLocalizer>();
        try
        {
            await l.UseAsync("de");
            var list = List();

            list.WaitForAssertion(() => Headers(list).Take(3).ShouldBe(["Nummer", "Volumen", "Reference"]));
            list.Find("[data-testid='page-header']").TextContent.ShouldContain("Umzüge");
        }
        finally
        {
            await l.UseAsync("en");
        }
    }

    [Fact]
    public async Task A_change_in_another_session_reloads_the_rows()
    {
        var list = List();
        list.WaitForAssertion(() => list.Markup.ShouldContain("R-1"));
        var before = RowQueries;
        OData.Rows["Moves"].Add($$"""{"Id":"{{Guid.NewGuid()}}","SchemaVersion":2,"Number":"M-2","Reference":"R-2"}""");

        Realtime.Push("type:Move");

        await EventuallyAsync(() => RowQueries > before, "the rows were not asked for again");
        list.WaitForAssertion(() => list.Markup.ShouldContain("R-2"));
    }

    [Fact]
    public void A_schema_change_rebuilds_the_columns_without_reload_of_the_page()
    {
        var list = List();
        list.WaitForAssertion(() => Headers(list).ShouldContain("Reference"));
        Headers(list).ShouldNotContain("Weight");

        // published in another session: a new property, and a new title of an old one
        Described[0] = Schemas.Move(more: Schemas.Property(40, "Weight", DynamicPropertyType.Number) with { Order = 9 });
        Realtime.Push(DynamicEntitiesTopics.Schemas);
        list.WaitForAssertion(() => Headers(list).ShouldContain("Weight"));

        // a cosmetic change keeps the row type and the table: only the title follows
        var renamed = Schemas.Move(more: Schemas.Property(40, "Weight", DynamicPropertyType.Number) with { Order = 9, Titles = new Dictionary<string, string> { ["en"] = "Gross weight" } });
        Described[0] = renamed;
        Realtime.Push(DynamicEntitiesTopics.Schemas);
        list.WaitForAssertion(() => Headers(list).ShouldContain("Gross weight"));
    }

    [Fact]
    public void Without_view_the_page_shows_not_allowed_and_queries_nothing()
    {
        // the server describes only what the user may view
        Described.RemoveAt(0);

        var list = List();

        list.WaitForAssertion(() => list.Find("[data-testid='not-allowed']"));
        list.FindAll("[data-testid='data-table']").ShouldBeEmpty();
        OData.Queries.ShouldBeEmpty();

        // granted in another session: the page appears by itself
        Described.Insert(0, Schemas.Move());
        Realtime.Push(DynamicEntitiesTopics.Schemas);
        list.WaitForAssertion(() => list.Find("[data-testid='data-table']"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Create_edit_and_delete_buttons_follow_the_permissions(bool granted)
    {
        if (!granted)
        {
            Granted.RemoveWhere(p => p != DynamicEntitiesPermissions.View("Move"));
            Grant();
        }

        var list = List();

        list.WaitForAssertion(() => list.Markup.ShouldContain("R-1"));
        list.WaitForAssertion(() => (list.FindAll("[data-testid='create']").Count, list.FindAll("[data-testid='edit-row']").Count, list.FindAll("[data-testid='delete-row']").Count)
            .ShouldBe(granted ? (1, 1, 1) : (0, 0, 0)));
        // the row leads to its page
        list.Find("[data-testid='open-row']").GetAttribute("href").ShouldBe($"/data/Moves/{First}");
    }

    [Fact]
    public void A_table_under_its_owner_shows_only_the_owners_records_and_keeps_its_own_state()
    {
        var owner = Guid.NewGuid();

        var table = Render<DynamicTable>(p => p.Add(t => t.Set, "Move").Add(t => t.OwnerId, owner).Add(t => t.OwnerProperty, "Customer"));

        table.WaitForAssertion(() => OData.Queries.ShouldContain(q => q.Set == "Moves" && q.Query.Filter != null && q.Query.Filter.Contains($"OwnerId eq {owner}")));
        table.Find("[data-guide-table]").GetAttribute("data-guide-table").ShouldBe("moves-customer");
    }

    [Fact]
    public async Task Delete_asks_the_api_for_each_record_and_a_set_nobody_has_says_so()
    {
        var list = List();
        list.WaitForAssertion(() => list.Find("[data-testid='delete-row']"));
        var table = list.FindComponent<DynamicTable>();
        var grid = table.FindComponents<Microsoft.AspNetCore.Components.IComponent>().Select(c => c.Instance).Single(c => c.GetType().Name.StartsWith("CoworkeeDataTable", StringComparison.Ordinal));
        var delete = (Delegate)grid.GetType().GetProperty("OnDelete")!.GetValue(grid)!;
        var rows = Array.CreateInstance(grid.GetType().GetGenericArguments()[0], 1);
        rows.SetValue(Client.Row((await Client.SetAsync("Moves"))!, new DynamicRecordDto(First, 2, 1, null, null, new Dictionary<string, System.Text.Json.JsonElement>(), [])), 0);

        await list.InvokeAsync(() => (Task)delete.DynamicInvoke(rows)!);

        await Api.Received(1).DeleteRecordAsync("Moves", First, Arg.Any<CancellationToken>());
        Render<DynamicTable>(p => p.Add(t => t.Set, "Nothing")).WaitForAssertion(() => Render<DynamicTable>(p => p.Add(t => t.Set, "Nothing")).Find("[data-testid='dynamic-no-set']"));
    }

    [Fact]
    public void A_reference_to_a_set_of_the_apps_code_shows_the_title_the_lookup_has_for_its_key()
    {
        var (ada, bob) = (Guid.NewGuid(), Guid.NewGuid());
        Described[0] = Schemas.Move(DynamicGroupingStyle.Line, Schemas.Property(11, "Responsible", DynamicPropertyType.Reference) with { Order = 9, Reference = new DynamicReference("Users") });
        OData.Rows["Moves"] =
        [
            $$"""{"Id":"{{First}}","SchemaVersion":2,"Number":"M-1","ResponsibleId":"{{ada}}"}""",
            $$"""{"Id":"{{Guid.NewGuid()}}","SchemaVersion":2,"Number":"M-2","ResponsibleId":"{{bob}}"}""",
            $$"""{"Id":"{{Guid.NewGuid()}}","SchemaVersion":2,"Number":"M-3","ResponsibleId":"{{ada}}"}""",
        ];
        Api.LookupAsync("Users", Arg.Any<IReadOnlyCollection<Guid>?>(), null, null, Arg.Any<CancellationToken>())
            .Returns(call => call.Arg<IReadOnlyCollection<Guid>?>()!.Where(id => id == ada).Select(id => new ReferenceTitleDto(id, "Ada Admin")).ToList());

        var list = List();

        // the keys of the page in one call; a record the user may not see has no text
        list.WaitForAssertion(() => Headers(list).ShouldContain("Responsible"));
        list.WaitForAssertion(() => list.FindComponents<ReferenceTitle>().Select(t => t.Markup.Trim()).ShouldBe(["Ada Admin", "", "Ada Admin"]));
        Api.ReceivedCalls().Count(c => c.GetMethodInfo().Name == nameof(IDynamicEntitiesApi.LookupAsync)).ShouldBe(1);
    }

    [Fact]
    public async Task Titles_go_out_at_most_200_keys_a_call_and_a_failed_call_is_asked_again()
    {
        var titles = new ReferenceTitles(Api);
        Guid[] keys = [.. Enumerable.Range(0, 201).Select(_ => Guid.NewGuid())];
        Api.LookupAsync("Users", Arg.Any<IReadOnlyCollection<Guid>?>(), null, null, Arg.Any<CancellationToken>())
            .Returns(call => call.Arg<IReadOnlyCollection<Guid>?>()!.Select(id => new ReferenceTitleDto(id, "T")).ToList());

        // as the cells of one render ask: on the renderer's dispatcher, one after the other
        var asked = await Renderer.Dispatcher.InvokeAsync(() => keys.Select(id => titles.OfAsync("Users", id)).ToArray());
        (await Task.WhenAll(asked)).ShouldAllBe(t => t == "T");
        Api.ReceivedCalls().Where(c => c.GetMethodInfo().Name == nameof(IDynamicEntitiesApi.LookupAsync))
            .Select(c => ((IReadOnlyCollection<Guid>)c.GetArguments()[1]!).Count).ShouldBe([200, 1]);

        var other = Guid.NewGuid();
        Api.LookupAsync("Users", Arg.Any<IReadOnlyCollection<Guid>?>(), null, null, Arg.Any<CancellationToken>()).Returns<IReadOnlyList<ReferenceTitleDto>>(_ => throw new HttpRequestException());
        (await titles.OfAsync("Users", other)).ShouldBeNull();
        Api.LookupAsync("Users", Arg.Any<IReadOnlyCollection<Guid>?>(), null, null, Arg.Any<CancellationToken>()).Returns([new ReferenceTitleDto(other, "Back")]);
        (await titles.OfAsync("Users", other)).ShouldBe("Back");
    }

    [Fact]
    public async Task A_reference_to_a_set_of_the_apps_code_is_picked_through_the_lookup()
    {
        var (ada, bob, chosen) = (Guid.NewGuid(), Guid.NewGuid(), (Guid?)null);
        Api.LookupAsync("Users", Arg.Any<IReadOnlyCollection<Guid>?>(), null, null, Arg.Any<CancellationToken>()).Returns([new ReferenceTitleDto(ada, "Ada Admin")]);
        Api.LookupAsync("Users", null, "bo", null, Arg.Any<CancellationToken>()).Returns([new ReferenceTitleDto(bob, "Bob Builder")]);

        var picker = Render<ReferencePicker>(p => p.Add(r => r.Target, "Users").Add(r => r.Value, ada).Add(r => r.ValueChanged, id => chosen = id));

        // the stored key shows as the title of its record; typing asks the lookup, choosing gives the key
        var field = picker.FindComponent<MudAutocomplete<ReferenceTitleDto>>();
        picker.WaitForAssertion(() => field.Instance.Value.ShouldBe(new ReferenceTitleDto(ada, "Ada Admin")));
        var found = (await field.Instance.SearchFunc!("bo", Xunit.TestContext.Current.CancellationToken)).ShouldHaveSingleItem();
        await picker.InvokeAsync(() => field.Instance.ValueChanged.InvokeAsync(found));
        chosen.ShouldBe(bob);
    }

    [Fact]
    public async Task A_record_behind_the_current_version_is_raised_from_its_row()
    {
        var (old, owned, job) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        OData.Rows["Moves"].Add($$"""{"Id":"{{old}}","SchemaVersion":1,"Number":"M-2"}""");
        OData.Rows["Moves"].Add($$"""{"Id":"{{owned}}","SchemaVersion":1,"Number":"M-3","OwnerId":"{{Guid.NewGuid()}}"}""");
        var dialogs = Render<MudDialogProvider>();
        Api.PreviewRaiseAsync("Moves", old, null, Arg.Any<CancellationToken>()).Returns(new RaisePreviewDto(1, 2, ["Reference"], ["Note"], ["Total"], [], []));
        Api.RaiseAsync("Moves", old, null, Arg.Any<CancellationToken>()).Returns(job);
        Api.GetJobAsync(job, Arg.Any<CancellationToken>()).Returns(new DynamicSchemaJobDto(job, DynamicSchemaJobKind.Raise, "Move", DynamicSchemaJobStatus.Completed, 1, 1, 0, null, DateTimeOffset.UtcNow, null, null));

        var list = List();

        // only the record that is behind and belongs to nobody
        list.WaitForAssertion(() => list.FindAll("[data-testid='raise-version']").Count.ShouldBe(1));
        // the click ends with the job: it is not awaited before the question is answered
        var raised = list.Find("[data-testid='raise-version']").ClickAsync(new());
        dialogs.WaitForAssertion(() => dialogs.Markup.ShouldContain("Appears: Reference. Disappears: Note. Computed from now on, a stored value stays: Total."));
        await dialogs.FindAll("button").First(b => b.TextContent.Trim() == "Raise version").ClickAsync(new());
        await raised;

        await EventuallyAsync(() => Services.GetRequiredService<ISnackbar>().ShownSnackbars.Any(s => s.Message.ToString() == "The version was raised."), "the job is followed to its end");
        await Api.Received(1).RaiseAsync("Moves", old, null, Arg.Any<CancellationToken>());

        // what the version refuses is told and nothing is started
        Api.PreviewRaiseAsync("Moves", old, null, Arg.Any<CancellationToken>())
            .Returns(new RaisePreviewDto(1, 2, [], [], [], [new("dynamic.required", "A value is required.", "Reference")], []));
        (await Services.GetRequiredService<DynamicRaise>().RunAsync("Moves", old)).ShouldBeFalse();
        Services.GetRequiredService<ISnackbar>().ShownSnackbars.ShouldContain(s => s.Message.ToString() == "The record does not fit version 2: Reference (A value is required.)");
        await Api.Received(1).RaiseAsync("Moves", old, null, Arg.Any<CancellationToken>());
    }

    [Fact]
    public void Without_edit_no_row_offers_to_raise_its_version()
    {
        OData.Rows["Moves"].Add($$"""{"Id":"{{Guid.NewGuid()}}","SchemaVersion":1,"Number":"M-2"}""");
        Granted.Remove(DynamicEntitiesPermissions.Edit("Move"));
        Grant();

        var list = List();

        list.WaitForAssertion(() => list.FindAll("tbody tr").Count.ShouldBe(2));
        list.FindAll("[data-testid='raise-version']").ShouldBeEmpty();
    }

    [Fact]
    public void Money_shows_with_its_currency_and_a_moment_in_the_time_of_the_browser_as_the_edit_dialog_shows_it()
    {
        Described[0] = Schemas.Move(DynamicGroupingStyle.Line, Schemas.Property(11, "Arrival", DynamicPropertyType.DateTime) with { Order = 9 });
        OData.Rows["Moves"] = [$$"""{"Id":"{{First}}","SchemaVersion":2,"Number":"M-1","Price":12.5,"PriceCurrency":"EUR","Arrival":"{{Arrival:O}}"}"""];

        var list = List();

        list.WaitForAssertion(() => list.Markup.ShouldContain($"{12.5m.ToString("N2", System.Globalization.CultureInfo.CurrentCulture)} EUR"));
        var cells = list.FindAll("td").Select(c => c.TextContent.Trim()).ToList();
        cells.ShouldContain(Arrival.LocalDateTime.ToString("g", System.Globalization.CultureInfo.CurrentCulture));
        cells.ShouldNotContain(Arrival.DateTime.ToString("g", System.Globalization.CultureInfo.CurrentCulture));
    }

    [Fact]
    public void A_column_of_a_newer_version_shows_after_a_reload_with_a_stored_layout_and_a_hidden_column_stays_hidden()
    {
        // the layout the user left before the publish: another order, Reference hidden
        var stored = new Data.DataTableState(null, [], ["Reference"]) { ColumnOrder = ["Volume", "Number", "Reference", "CustomerTitle", "Price", "Day", "Total", "Secret"] };
        Services.GetRequiredService<Microsoft.AspNetCore.Components.NavigationManager>().NavigateTo("/data/Moves?moves=" + Uri.EscapeDataString(stored.Encode()));
        Described[0] = Schemas.Move(more: Schemas.Property(40, "Weight", DynamicPropertyType.Number) with { Order = 9 });

        var list = List();

        list.WaitForAssertion(() => Headers(list).ShouldContain("Weight"));
        Headers(list).ShouldNotContain("Reference");
        Headers(list)[0].ShouldBe("Volume");
    }
}
