using System.Net;
using System.Text;
using System.Text.Json;
using Bunit;
using Coworkee.Contracts.Realtime;
using Coworkee.Contracts.Widgets;
using Coworkee.Widgets.Library;
using Coworkee.Widgets.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.JSInterop;
using NSubstitute;
using LibraryRowSelected = Coworkee.Widgets.Library.RowSelected;

namespace Coworkee.Widgets.Tests;

public sealed class LibraryWidgetTests
{
    private static readonly Action<WidgetRegistry> Widgets = w => w.AddLibraryWidgets();

    private const string Rows = """{"@odata.count":2,"value":[{"Id":7,"Name":"Pen","Price":6.5},{"Id":8,"Name":"Ink","Price":9}]}""";

    [Fact]
    public async Task Data_table_reads_the_set_with_select_filter_and_paging()
    {
        var handler = Json(_ => Rows);
        await using var ctx = new WidgetTestContext(Widgets) { Anonymous = false, Api = Client(handler) };

        var cut = ctx.Render<CwDataTable>(p => p.Add(w => w.Set, "Products").Add(w => w.Columns, "Name, Price").Add(w => w.Filter, "Price gt 5").Add(w => w.Title, "Products"));

        cut.WaitForAssertion(() => cut.FindAll("tr.cw-data-table__row").Count.ShouldBe(2));
        Uri.UnescapeDataString(handler.Requests.Single().RequestUri!.PathAndQuery).ShouldBe("/odata/Products?$select=Name,Price,Id&$filter=Price gt 5&$top=10&$skip=0&$count=true");
        cut.Find(".cw-data-table__title").TextContent.ShouldBe("Products");
        cut.FindAll("th").Select(h => h.TextContent.Trim()).ShouldBe(["Name", "Price"]);
        cut.FindAll("tr.cw-data-table__row")[0].TextContent.ShouldContain("Pen");
        cut.Find(".cw-data-table__pager").ShouldNotBeNull();
    }

    [Fact]
    public async Task Clicking_a_row_emits_row_selected_with_its_key()
    {
        await using var ctx = new WidgetTestContext(Widgets) { Anonymous = false, Api = Client(Json(_ => Rows)) };
        var cut = ctx.Render<CwDataTable>(p => p.Add(w => w.Set, "Products").Add(w => w.Group, "a"));
        cut.WaitForAssertion(() => cut.FindAll("tr.cw-data-table__row").Count.ShouldBe(2));

        cut.FindAll("tr.cw-data-table__row")[1].Click();

        var emit = ctx.JSInterop.VerifyInvoke("cw._emit");
        emit.Arguments[1].ShouldBe("row-selected");
        emit.Arguments[2].ShouldBe("a");
        var detail = (JsonElement)emit.Arguments[3]!;
        (detail.GetProperty("set").GetString(), detail.GetProperty("id").GetString()).ShouldBe(("Products", "8"));
        detail.GetProperty("row").GetProperty("Name").GetString().ShouldBe("Ink");
    }

    [Fact]
    public async Task A_row_click_emits_the_id_even_when_it_is_no_column()
    {
        var handler = Json(_ => Rows);
        await using var ctx = new WidgetTestContext(Widgets) { Anonymous = false, Api = Client(handler) };
        var cut = ctx.Render<CwDataTable>(p => p.Add(w => w.Set, "Products").Add(w => w.Columns, "Name"));
        cut.WaitForAssertion(() => cut.FindAll("tr.cw-data-table__row").Count.ShouldBe(2));
        cut.FindAll("th").Select(h => h.TextContent.Trim()).ShouldBe(["Name"]); // read, not shown

        cut.FindAll("tr.cw-data-table__row")[0].Click();

        ((JsonElement)ctx.JSInterop.VerifyInvoke("cw._emit").Arguments[3]!).GetProperty("id").GetString().ShouldBe("7");
        Uri.UnescapeDataString(handler.Requests.Single().RequestUri!.Query).ShouldContain("$select=Name,Id&");
        CwDataTable.Select("id, Name").ShouldBe("id,Name"); // listed in any case: not twice
        CwDataTable.Select(null).ShouldBe(""); // no columns: every property, the key with them
    }

    [Fact]
    public async Task Record_follows_row_selected_of_its_group_only()
    {
        var handler = Json(r => r.RequestUri!.AbsolutePath.EndsWith("(7)", StringComparison.Ordinal) ? """{"Id":7,"Name":"Pen","Price":6.5}""" : "{}");
        await using var ctx = new WidgetTestContext(Widgets) { Anonymous = false, Api = Client(handler) };
        var a = ctx.Render<CwRecord>(p => p.Add(w => w.Set, "Products").Add(w => w.Fields, "Name,Price").Add(w => w.Group, "a"));
        var b = ctx.Render<CwRecord>(p => p.Add(w => w.Set, "Products").Add(w => w.Group, "b"));
        var row = JsonSerializer.SerializeToElement(new { Id = 7 });

        await ctx.PublishAsync(new LibraryRowSelected("Orders", "7", row), "a");
        handler.Requests.ShouldBeEmpty(); // another set
        await ctx.PublishAsync(new LibraryRowSelected("Products", "7", row), "a");

        a.WaitForAssertion(() => a.FindAll(".cw-record__value").Select(v => v.TextContent).ShouldBe(["Pen", 6.5.ToString(System.Globalization.CultureInfo.GetCultureInfo("en"))]));
        a.FindAll(".cw-record__label").Select(l => l.TextContent).ShouldBe(["Name", "Price"]);
        Uri.UnescapeDataString(handler.Requests.Single().RequestUri!.PathAndQuery).ShouldBe("/odata/Products(7)?$select=Name,Price");
        b.FindAll(".cw-record__field").ShouldBeEmpty();
    }

    private const string Product = """{"Id":7,"Name":"Pen","Price":6.5,"Notes":"","Tags":[],"Stock":null,"Color":"blue"}""";

    private async Task<(WidgetTestContext Ctx, IRenderedComponent<CwRecord> Record)> RecordAsync(Action<ComponentParameterCollectionBuilder<CwRecord>> parameters)
    {
        var ctx = new WidgetTestContext(Widgets) { Anonymous = false, Api = Client(Json(_ => Product)) };
        var record = ctx.Render<CwRecord>(p => { p.Add(w => w.Set, "Products").Add(w => w.Id, "7"); parameters(p); });
        record.WaitForAssertion(() => record.FindAll(".cw-record__field").Count.ShouldBeGreaterThan(0));
        return (ctx, record);
    }

    private static string[] Labels(IRenderedComponent<CwRecord> record) => [.. record.FindAll(".cw-record__label").Select(l => l.TextContent)];

    [Fact]
    public async Task Hide_empty_values_leaves_out_null_empty_text_and_empty_lists()
    {
        var (all, shown) = await RecordAsync(_ => { });
        await using var _a = all;
        Labels(shown).ShouldBe(["Id", "Name", "Price", "Notes", "Tags", "Stock", "Color"]);

        var (hidden, record) = await RecordAsync(p => p.Add(w => w.HideEmptyValues, true));
        await using var _b = hidden;
        Labels(record).ShouldBe(["Id", "Name", "Price", "Color"]);
    }

    [Fact]
    public async Task Grid_lays_the_fields_out_as_cards_and_list_stays_the_default()
    {
        var (list, a) = await RecordAsync(_ => { });
        await using var _a = list;
        a.FindAll(".cw-record__grid").ShouldBeEmpty();

        var (grid, b) = await RecordAsync(p => p.Add(w => w.Layout, RecordLayout.Grid).Add(w => w.Fields, "Name,Price"));
        await using var _b = grid;
        b.Find(".cw-record__grid").QuerySelectorAll(".cw-record__field").Length.ShouldBe(2);
        Labels(b).ShouldBe(["Name", "Price"]);
    }

    [Fact]
    public async Task Groups_and_tabs_show_a_group_each_with_the_rest_as_other()
    {
        var groups = " Main : name , PRICE ; Gone:Nope; Misc : Color ;;noColon; :Id";
        var (g, panels) = await RecordAsync(p => p.Add(w => w.Layout, RecordLayout.Groups).Add(w => w.Groups, groups));
        await using var _a = g;
        panels.FindAll(".cw-record__group .mud-expand-panel-header").Select(h => h.TextContent.Trim()).ShouldBe(["Main", "Misc", "Other"]);
        Labels(panels).ShouldBe(["Name", "Price", "Color", "Id", "Notes", "Tags", "Stock"]); // unknown columns dropped, no group Gone

        var (t, tabs) = await RecordAsync(p => p.Add(w => w.Layout, RecordLayout.Tabs).Add(w => w.Groups, groups).Add(w => w.HideEmptyValues, true));
        await using var _b = t;
        tabs.FindAll(".mud-tab").Select(h => h.TextContent.Trim()).ShouldBe(["Main", "Misc", "Other"]);
        Labels(tabs).ShouldBe(["Name", "Price"]); // only the active tab renders; empty values are hidden before grouping
    }

    [Fact]
    public async Task Groups_without_a_groups_attribute_fall_back_to_one_group_and_respect_the_columns()
    {
        var (ctx, record) = await RecordAsync(p => p.Add(w => w.Layout, RecordLayout.Tabs).Add(w => w.Fields, "Price,Name"));
        await using var _ = ctx;
        record.FindAll(".mud-tab").Select(h => h.TextContent.Trim()).ShouldBe(["Details"]);
        Labels(record).ShouldBe(["Price", "Name"]);
    }

    private static string[] Flat(List<(string Name, List<string> Fields)> groups) => [.. groups.Select(g => g.Name + "=" + string.Join('+', g.Fields))];

    [Fact]
    public void Groups_are_parsed_leniently_and_split_by_the_fields_shown()
    {
        string[] Parsed(string? text) => [.. WidgetFormats.ParseGroups(text).Select(g => g.Name + "=" + string.Join('+', g.Columns))];
        Parsed(" A : x , y ;; B:z ; bad ; :q ;C:").ShouldBe(["A=x+y", "B=z", "bad=", "C="]); // no colon: a group without columns, no name: left out
        Parsed("A:x;a:y;B:z;A:w").ShouldBe(["A=x+y+w", "B=z"]); // the same name in any case merges
        Parsed(null).ShouldBeEmpty();
        Flat(RecordGroups.Split(["Name", "Price"], "A:price,Nope;B:Nope", "Details", "Other")).ShouldBe(["A=Price", "Other=Name"]);
        Flat(RecordGroups.Split(["Name"], null, "Details", "Other")).ShouldBe(["Details=Name"]);
        RecordGroups.Split([], "A:x", "Details", "Other").ShouldBeEmpty();
    }

    [Fact]
    public void Group_texts_round_trip_with_escaped_separators()
    {
        (string Name, IEnumerable<string> Columns)[] groups = [(@"A:b;c,d\e", ["x,y", "p:q", "r;s", @"t\u"]), ("Plain", ["Name"]), ("Empty", [])];
        var text = WidgetFormats.FormatGroups(groups);
        text.ShouldBe(@"A\:b\;c\,d\\e:x\,y,p\:q,r\;s,t\\u;Plain:Name;Empty");
        var parsed = WidgetFormats.ParseGroups(text);
        parsed.Select(g => g.Name).ShouldBe([@"A:b;c,d\e", "Plain", "Empty"]);
        parsed[0].Columns.ShouldBe(["x,y", "p:q", "r;s", @"t\u"]);
        WidgetFormats.FormatGroups(parsed.Select(g => (g.Name, (IEnumerable<string>)g.Columns))).ShouldBe(text); // lossless

        WidgetFormats.ParseGroups(@"My\;Group : a\,b , c").Select(g => g.Name + "=" + string.Join('|', g.Columns)).ShouldBe(["My;Group=a,b|c"]); // by hand
        WidgetFormats.FormatGroups([(" ", ["z"])]).ShouldBeNull();
        WidgetFormats.FormatGroups([]).ShouldBeNull();
    }

    [Fact]
    public async Task A_field_typed_in_another_case_still_shows_and_counts_for_hide_empty()
    {
        var (ctx, record) = await RecordAsync(p => p.Add(w => w.Fields, "price,NOTES,color").Add(w => w.HideEmptyValues, true));
        await using var _ = ctx;
        Labels(record).ShouldBe(["Price", "Color"]);
        record.FindAll(".cw-record__value").Select(v => v.TextContent).ShouldBe([6.5.ToString(System.Globalization.CultureInfo.GetCultureInfo("en")), "blue"]);
    }

    [Fact]
    public async Task Grid_and_list_ignore_the_groups()
    {
        foreach (var layout in (RecordLayout[])[RecordLayout.List, RecordLayout.Grid])
        {
            var (ctx, record) = await RecordAsync(p => p.Add(w => w.Layout, layout).Add(w => w.Groups, "G:Price").Add(w => w.Fields, "Name,Price,Color"));
            await using var _ = ctx;
            Labels(record).ShouldBe(["Name", "Price", "Color"]);
            record.FindAll(".cw-record__group, .mud-tab").ShouldBeEmpty();
        }
    }

    [Fact]
    public async Task The_active_tab_stays_on_its_group_when_other_groups_vanish()
    {
        var body = Product;
        await using var ctx = new WidgetTestContext(Widgets) { Anonymous = false, Api = Client(Json(_ => body)) };
        var record = ctx.Render<CwRecord>(p => p.Add(w => w.Set, "Products").Add(w => w.Id, "7").Add(w => w.Layout, RecordLayout.Tabs)
            .Add(w => w.HideEmptyValues, true).Add(w => w.Groups, "A:Notes;B:Name;C:Color"));
        record.WaitForAssertion(() => record.FindAll(".mud-tab").Select(h => h.TextContent.Trim()).ShouldBe(["B", "C", "Other"])); // A has only an empty value
        record.FindAll(".mud-tab")[1].Click(); // C
        record.WaitForAssertion(() => Labels(record).ShouldBe(["Color"]));

        body = """{"Id":7,"Name":"Pen","Notes":"now filled","Color":"blue"}"""; // A appears before C: the index moves
        record.Render(p => p.Add(w => w.Set, "products")); // another query: the row is read again

        record.WaitForAssertion(() => record.FindAll(".mud-tab").Select(h => h.TextContent.Trim()).ShouldBe(["A", "B", "C", "Other"]));
        Labels(record).ShouldBe(["Color"]); // still C
    }

    // the preview's "could not be loaded" for a set typed by hand (Shipments for the set Shipment): the API's 404 and 400 now say what is wrong
    [Fact]
    public async Task An_unknown_set_or_column_is_named_instead_of_a_failed_load()
    {
        var status = HttpStatusCode.NotFound;
        await using var ctx = new WidgetTestContext(Widgets) { Anonymous = false, Api = Client(new StubHandler(_ => new HttpResponseMessage(status))) };

        var table = ctx.Render<CwDataTable>(p => p.Add(w => w.Set, "Shipments"));
        table.WaitForAssertion(() => table.Find(".mud-alert").TextContent.ShouldBe("There is no data set Shipments."));

        status = HttpStatusCode.BadRequest;
        table.Render(p => p.Add(w => w.Columns, "Nmae"));
        table.WaitForAssertion(() => table.Find(".mud-alert").TextContent.ShouldBe("The data set Shipments has no such column, or the filter or order is not valid."));
        var record = ctx.Render<CwRecord>(p => p.Add(w => w.Set, "Shipments").Add(w => w.Id, "7").Add(w => w.Fields, "Nmae"));
        record.WaitForAssertion(() => record.Find(".mud-alert").TextContent.ShouldBe("The data set Shipments has no such column, or the filter or order is not valid."));

        status = HttpStatusCode.InternalServerError;
        table.Render(p => p.Add(w => w.Columns, "Name"));
        table.WaitForAssertion(() => table.Find(".mud-alert").TextContent.ShouldBe("The data could not be loaded."));
    }

    [Fact]
    public async Task A_401_shows_sign_in_again()
    {
        await using var ctx = new WidgetTestContext(Widgets) { Anonymous = false, Api = Client(new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.Unauthorized))) };
        var table = ctx.Render<CwDataTable>(p => p.Add(w => w.Set, "Products"));
        var record = ctx.Render<CwRecord>(p => p.Add(w => w.Set, "Products").Add(w => w.Id, "7"));

        table.WaitForAssertion(() => table.Markup.ShouldContain("Sign in again"));
        record.WaitForAssertion(() => record.Markup.ShouldContain("Sign in again"));
        table.Find(".cw-access-error button").Click();

        ctx.LoginRequests.ShouldBe(1);
    }

    [Fact]
    public async Task A_refused_key_says_so_and_anonymous_visitors_are_asked_to_sign_in()
    {
        var handler = Json(_ => Rows);
        await using var ctx = new WidgetTestContext(Widgets) { Api = Client(handler) };
        var table = ctx.Render<CwDataTable>(p => p.Add(w => w.Set, "Products"));

        table.WaitForAssertion(() => table.Markup.ShouldContain("Sign in to see this"));
        handler.Requests.ShouldBeEmpty(); // no key, no sign-in: nothing to ask the API

        ctx.Services.GetRequiredService<IWidgetSession>().RefuseKey();
        table.WaitForAssertion(() => table.Markup.ShouldContain("This key no longer works"));
        ctx.Render<CwSignIn>().Markup.ShouldContain("This key no longer works");

        ctx.CompleteLogin("Ann", "t");
        table.WaitForAssertion(() => table.FindAll("tr.cw-data-table__row").Count.ShouldBe(2));
        table.FindAll(".cw-access-error").ShouldBeEmpty();
    }

    [Fact]
    public async Task Sign_in_emits_signed_in_after_the_popup()
    {
        await using var ctx = new WidgetTestContext(Widgets);
        ctx.Services.AddSingleton<IWidgetSession>(sp => new LoaderWidgetSession(sp.GetRequiredService<IJSRuntime>()));
        ctx.JSInterop.Setup<string?>("cw._session", _ => true).SetResult("Ann");
        var login = ctx.JSInterop.Setup<bool>("cw._login", _ => true);
        var cut = ctx.Render<CwSignIn>(p => p.Add(w => w.Text, "Customer login"));
        cut.Find(".cw-sign-in__button").TextContent.Trim().ShouldBe("Customer login");

        cut.Find(".cw-sign-in__button").Click();
        ctx.Emitted.ShouldBeEmpty();
        ctx.JSInterop.Setup<string?>("cw._token", _ => true).SetResult("t");
        login.SetResult(true);

        cut.WaitForAssertion(() => ctx.Emitted.ShouldHaveSingleItem().Name.ShouldBe("signed-in"));
        ctx.Emitted[0].Detail.GetProperty("name").GetString().ShouldBe("Ann");
        cut.WaitForAssertion(() => cut.Markup.ShouldContain("Signed in as Ann"));
    }

    [Fact]
    public async Task Sign_in_that_is_refused_emits_nothing()
    {
        await using var ctx = new WidgetTestContext(Widgets);
        var cut = ctx.Render<CwSignIn>(p => p.Add(w => w.Outlined, true));
        cut.Find(".cw-sign-in__button").ClassList.ShouldContain("mud-button-outlined");

        cut.Find(".cw-sign-in__button").Click();
        ctx.RefuseLogin();

        cut.WaitForAssertion(() => cut.Find(".cw-sign-in__button").HasAttribute("disabled").ShouldBeFalse());
        ctx.Emitted.ShouldBeEmpty();
    }

    [Fact]
    public async Task Sign_out_calls_the_session()
    {
        await using var ctx = new WidgetTestContext(Widgets);
        ctx.CompleteLogin("Ann", "t");
        var cut = ctx.Render<CwSignIn>();
        cut.Markup.ShouldContain("Signed in as Ann");

        cut.Find(".cw-sign-in__button").Click();

        ctx.LogoutRequests.ShouldBe(1);
        cut.WaitForAssertion(() => cut.Find(".cw-sign-in__button").TextContent.Trim().ShouldBe("Sign in"));
    }

    [Fact]
    public async Task Realtime_is_used_only_when_signed_in()
    {
        var session = Substitute.For<IWidgetSession>();
        await using (var realtime = new LoaderWidgetRealtime(session, new WidgetConfig("http://localhost/", "pk_test", "en", "light")))
        {
            (await realtime.SubscribeAsync(RealtimeTopics.Type("Product"), () => Task.CompletedTask)).ShouldBeNull();
            realtime.Connection.ShouldBeNull();
        }

        LoaderWidgetRealtime.HubUrl("https://api.example/").ShouldBe("https://api.example/hubs/realtime");
        LoaderWidgetRealtime.HubUrl("https://api.example/app/").ShouldBe("https://api.example/app/hubs/realtime");

        // a key without a sign-in: the table neither looks up its set's type nor subscribes
        var handler = Json(r => r.RequestUri!.AbsolutePath == "/api/v1/widgets" ? """{"sets":{"Products":"Product"}}""" : Rows);
        await using var ctx = new WidgetTestContext(Widgets) { Anonymous = false, Api = Client(handler) };
        var cut = ctx.Render<CwDataTable>(p => p.Add(w => w.Set, "Products"));
        cut.WaitForAssertion(() => cut.FindAll("tr.cw-data-table__row").Count.ShouldBe(2));
        ctx.RealtimeSubscriptions.ShouldBeEmpty();
        handler.Requests.ShouldNotContain(r => r.RequestUri!.AbsolutePath == "/api/v1/widgets");
    }

    [Fact]
    public async Task Data_table_reloads_on_its_sets_topic()
    {
        var handler = Json(r => r.RequestUri!.AbsolutePath == "/api/v1/widgets" ? """{"sets":{"Products":"Product"}}""" : Rows);
        await using var ctx = new WidgetTestContext(Widgets) { Api = Client(handler) };
        ctx.CompleteLogin("Ann", "t");
        var products = ctx.Render<CwDataTable>(p => p.Add(w => w.Set, "Products"));
        products.WaitForAssertion(() => ctx.RealtimeSubscriptions.ShouldBe([RealtimeTopics.Type("Product")]));
        var reads = Reads(handler, "Products");

        await ctx.PushAsync(RealtimeTopics.Type("Product"));

        products.WaitForAssertion(() => Reads(handler, "Products").ShouldBe(reads + 1));

        var orders = ctx.Render<CwDataTable>(p => p.Add(w => w.Set, "Orders"));
        orders.WaitForAssertion(() => Reads(handler, "Orders").ShouldBe(1));
        ctx.RealtimeSubscriptions.ShouldBe([RealtimeTopics.Type("Product")]); // no entry for Orders: no topic

        await products.Instance.DisposeAsync();
        ctx.RealtimeSubscriptions.ShouldBeEmpty();
    }

    [Fact]
    public async Task Realtime_ends_on_sign_out_and_follows_the_next_sign_in()
    {
        var handler = Json(r => r.RequestUri!.AbsolutePath == "/api/v1/widgets" ? """{"sets":{"Products":"Product"}}""" : Rows);
        await using var ctx = new WidgetTestContext(Widgets) { Api = Client(handler) };
        ctx.CompleteLogin("Ann", "t");
        var table = ctx.Render<CwDataTable>(p => p.Add(w => w.Set, "Products"));
        var record = ctx.Render<CwRecord>(p => p.Add(w => w.Set, "Products").Add(w => w.Id, "7"));
        table.WaitForAssertion(() => ctx.RealtimeSubscriptions.Count.ShouldBe(2));

        await table.InvokeAsync(() => ctx.Services.GetRequiredService<IWidgetSession>().LogoutAsync());

        ctx.RealtimeSubscriptions.ShouldBeEmpty();
        ctx.CompleteLogin("Bob", "t2");
        // each widget subscribes again, once: what it held before ended with the sign-out
        table.WaitForAssertion(() => ctx.RealtimeSubscriptions.ShouldBe([RealtimeTopics.Type("Product"), RealtimeTopics.Type("Product")]));
        var reads = Reads(handler, "Products");
        await ctx.PushAsync(RealtimeTopics.Type("Product"));
        table.WaitForAssertion(() => Reads(handler, "Products").ShouldBe(reads + 1));
    }

    [Fact]
    public async Task Another_user_signing_in_reloads_the_table_and_the_record()
    {
        var handler = Json(r => r.RequestUri!.AbsolutePath switch
        {
            "/api/v1/widgets" => """{"sets":{"Products":"Product"}}""",
            "/odata/Products(7)" => """{"Id":7,"Name":"Pen"}""",
            _ => Rows,
        });
        await using var ctx = new WidgetTestContext(Widgets) { Api = Client(handler) };
        ctx.CompleteLogin("Ann", "a");
        var table = ctx.Render<CwDataTable>(p => p.Add(w => w.Set, "Products"));
        var record = ctx.Render<CwRecord>(p => p.Add(w => w.Set, "Products").Add(w => w.Id, "7"));
        table.WaitForAssertion(() => (Reads(handler, "Products"), Reads(handler, "Products(7)")).ShouldBe((1, 1)));
        table.WaitForAssertion(() => ctx.RealtimeSubscriptions.Count.ShouldBe(2));

        ctx.CompleteLogin("Bob", "b"); // no sign-out in between: Bob must not see Ann's rows

        table.WaitForAssertion(() => (Reads(handler, "Products"), Reads(handler, "Products(7)")).ShouldBe((2, 2)));
        table.WaitForAssertion(() => ctx.RealtimeSubscriptions.Count.ShouldBe(2)); // each widget follows again, once, as Bob
    }

    [Fact]
    public async Task A_widget_holds_only_the_subscriptions_it_has_not_ended()
    {
        var handler = Json(r => r.RequestUri!.AbsolutePath == "/api/v1/widgets" ? """{"sets":{"Products":"Product"}}""" : Rows);
        await using var ctx = new WidgetTestContext(Widgets) { Api = Client(handler) };
        ctx.CompleteLogin("Ann", "a");
        var table = ctx.Render<CwDataTable>(p => p.Add(w => w.Set, "Products"));
        table.WaitForAssertion(() => ctx.RealtimeSubscriptions.Count.ShouldBe(1));

        foreach (var user in (string[])["Bob", "Cid", "Dan"]) ctx.CompleteLogin(user, user);

        table.WaitForAssertion(() => ctx.RealtimeSubscriptions.Count.ShouldBe(1));
        table.Instance.RealtimeCount.ShouldBe(1);
    }

    [Fact]
    public async Task Overlapping_follows_make_one_subscription()
    {
        var sets = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var stub = Json(r => r.RequestUri!.AbsolutePath == "/api/v1/widgets" ? """{"sets":{"Products":"Product"}}""" : Rows);
        var gate = new Gate(sets.Task) { InnerHandler = stub };
        await using var ctx = new WidgetTestContext(Widgets) { Api = new HttpClient(gate) { BaseAddress = new Uri("http://localhost/") } };
        ctx.CompleteLogin("Ann", "t");
        var table = ctx.Render<CwDataTable>(p => p.Add(w => w.Set, "Products"));
        await Eventually.AssertAsync(() => gate.Waiting.ShouldBe(1));

        table.Render(p => p.Add(w => w.Set, "Products").Add(w => w.Filter, "Price gt 5")); // follows again while the first one waits
        sets.SetResult();

        await Eventually.AssertAsync(() => ctx.RealtimeSubscriptions.ShouldBe([RealtimeTopics.Type("Product")]));
        await Task.Delay(50, Xunit.TestContext.Current.CancellationToken);
        ctx.RealtimeSubscriptions.Count.ShouldBe(1);
        gate.Waiting.ShouldBe(1); // the second follow waited for the first instead of asking again
    }

    [Fact]
    public async Task A_table_without_a_set_shows_nothing_and_asks_nothing()
    {
        var handler = Json(_ => Rows);
        await using var ctx = new WidgetTestContext(Widgets) { Anonymous = false, Api = Client(handler) };

        var cut = ctx.Render<CwDataTable>();
        await Task.Delay(50, Xunit.TestContext.Current.CancellationToken);

        cut.FindAll(".mud-table").ShouldBeEmpty();
        handler.Requests.ShouldBeEmpty();
    }

    // holds the set lookup until the test lets it through
    private sealed class Gate(Task open) : DelegatingHandler
    {
        public int Waiting { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (request.RequestUri!.AbsolutePath == "/api/v1/widgets")
            {
                Waiting++;
                await open;
            }

            return await base.SendAsync(request, cancellationToken);
        }
    }

    private static int Reads(StubHandler handler, string set) =>
        handler.Requests.Count(r => r.RequestUri!.AbsolutePath == "/odata/" + set);

    private static StubHandler Json(Func<HttpRequestMessage, string> body) =>
        new(r => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body(r), Encoding.UTF8, "application/json") });

    private static HttpClient Client(StubHandler handler) => new(handler) { BaseAddress = new Uri("http://localhost/") };

    [Fact]
    public void A_column_name_reads_as_words_and_keeps_abbreviations()
    {
        var l = Substitute.For<Microsoft.Extensions.Localization.IStringLocalizer>();
        l[Arg.Any<string>()].Returns(c => new Microsoft.Extensions.Localization.LocalizedString(c.Arg<string>(), c.Arg<string>()));

        string[] names = ["UnitPrice", "OrderID", "Line2Total", "HTMLParser", "Title", "shipDate", "A"];
        names.Select(n => LibraryWidgetData.Label(n, l)).ShouldBe(["Unit price", "OrderID", "Line2 total", "HTMLParser", "Title", "ship date", "A"]);
    }

    [Theory]
    [InlineData("42", "42")]
    [InlineData("1b4e28ba-2fa1-11d2-883f-0016d3cca427", "1b4e28ba-2fa1-11d2-883f-0016d3cca427")]
    [InlineData("{1B4E28BA-2FA1-11D2-883F-0016D3CCA427}", "1b4e28ba-2fa1-11d2-883f-0016d3cca427")]
    [InlineData("O'Neil", "'O%27%27Neil'")]
    public void Keys_go_into_the_address_as_odata_literals(string id, string expected) => LibraryWidgetData.KeyLiteral(id).ShouldBe(expected);

    [Theory]
    [InlineData("129.0000", "en", "129")]
    [InlineData("39.9900", "de", "39,99")]
    [InlineData("4006381334013", "de", "4006381334013")]
    [InlineData("0.125", "en", "0.125")]
    public void Numbers_show_without_the_trailing_zeros_of_their_column_scale(string raw, string culture, string expected)
    {
        using var row = System.Text.Json.JsonDocument.Parse($$"""{"Rate":{{raw}}}""");
        LibraryWidgetData.Format(row.RootElement, "Rate", System.Globalization.CultureInfo.GetCultureInfo(culture), Substitute.For<Microsoft.Extensions.Localization.IStringLocalizer>())
            .ShouldBe(expected);
    }
}
