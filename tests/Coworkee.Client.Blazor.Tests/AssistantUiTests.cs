using System.Security.Claims;
using System.Text.Json;
using Bunit;
using Coworkee.Client.Blazor.Ai;
using Coworkee.Client.Blazor.Layout;
using Coworkee.Client.Blazor.Navigation;
using Coworkee.Client.Blazor.Theming;
using Coworkee.Contracts.Ai;
using Coworkee.Contracts.Localization;
using Coworkee.Contracts.Theming;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using MudBlazor;
using NSubstitute;

namespace Coworkee.Client.Blazor.Tests;

// switching the language sets the process-wide culture, so these run with the other language tests
[Collection(nameof(LocalizationTests))]
public sealed class AssistantUiTests : ClientTestBase
{
    private const string ProductsView = "Catalog.Products.View";
    private static readonly JsonElement Empty = JsonDocument.Parse("{}").RootElement;
    private static readonly ThemeDto Default = new(Guid.NewGuid(), "Default", true, true, Empty, Empty, null, null, null, null, 1);
    private static readonly ThemeDto Ocean = new(Guid.NewGuid(), "Ocean", true, false, Empty, Empty, null, null, null, null, 1);
    private readonly IAssistantApi _api = Substitute.For<IAssistantApi>();

    public AssistantUiTests()
    {
        Services.AddSingleton(_api);
        Services.AddSingleton(new CoworkeeClientOptions { PageAssemblies = { typeof(ProductTestPage).Assembly } });
        Services.AddSingleton<INavigationContributor>(new LayoutCustomizationTests.StaticNavigation(
            new CoworkeeNavItem("Products", "/catalog/products", Icons.Material.Outlined.Inventory, ProductsView, Group: "Catalog", Description: "Products, prices and stock."),
            new CoworkeeNavItem("Users", "/admin/users", Icons.Material.Outlined.Person, "Identity.Users.View", Group: "Administration"),
            new CoworkeeNavItem("Start", "/start", Icons.Material.Outlined.Start, Order: -9),
            new CoworkeeNavItem("Themes", "/admin/themes", Icons.Material.Outlined.Palette, Group: "Administration/System")));
        Services.AddOptions<NavigationMenuOptions>();
        Api.GetThemesAsync(default).ReturnsForAnyArgs([Default, Ocean]);
        Api.GetMyPermissionsAsync(default).ReturnsForAnyArgs([ProductsView, AiPermissions.Chat]);
        Localization.GetLanguagesAsync(Arg.Any<bool>(), Arg.Any<CancellationToken>())
            .Returns([new LanguageDto(null, "en", "English", true, true), new LanguageDto(null, "de", "Deutsch", true, false)]);
        AddAuthorization().SetAuthorized("Ada").SetClaims(new Claim("sub", Guid.NewGuid().ToString()))
            .SetPolicies(Security.PermissionPolicy.For(ProductsView), Security.PermissionPolicy.For(AiPermissions.Chat));
        _api.GetSessionsAsync(default, default).ReturnsForAnyArgs([]);
    }

    private IAssistantClientAction Action(string name) => Services.GetServices<IAssistantClientAction>().Single(a => a.Name == name);

    // what the user sees of a result; the answer to the model is checked on its own
    private static (bool, string, string?, bool) Shape(AssistantActionResult result) => (result.Succeeded, result.Note, result.Href, result.NewTab);

    private static string Answer(AssistantActionResult result) => JsonSerializer.Serialize(result.Answer, Contracts.CoworkeeJson.Web);

    private Task<AssistantActionResult> RunAsync(string name, string arguments) =>
        Action(name).RunAsync(JsonDocument.Parse(arguments).RootElement, Xunit.TestContext.Current.CancellationToken);

    [Fact]
    public async Task The_ui_context_lists_only_what_the_user_sees()
    {
        await Services.GetRequiredService<Localization.CoworkeeLocalizer>().InitializeAsync("en");
        Services.GetRequiredService<NavigationManager>().NavigateTo("/catalog/products/42");

        var ui = await Services.GetRequiredService<AssistantUiContext>().BuildAsync(Xunit.TestContext.Current.CancellationToken);

        // the menu only, without descriptions: other pages come through find_pages
        ui.Pages!.ShouldContain(new AiUiPage("Products", "/catalog/products", "Catalog"));
        ui.Pages!.ShouldNotContain(p => p.Href == "/admin/users");
        ui.Current.ShouldBe(new AiUiPage("Products", "/catalog/products/42", "Catalog"));
        ui.Themes.ShouldBe(["Default", "Ocean"]);
        ui.Mode.ShouldBe("system");
        ui.Languages.ShouldBe(["en", "de"]);
        ui.Language.ShouldBe("en");
        ui.RightToLeft.ShouldBeFalse();
        ui.Actions!.Select(a => a.Name).ShouldBe(["navigate", "set_theme", "set_color_mode", "set_right_to_left", "set_language", "read_page", "set_table_state", "find_pages", "highlight", "find_anchor", "open_tab", "find_setting", "open_create"], ignoreOrder: true);
        ui.Actions!.ShouldAllBe(a => a.Parameters!.Value.GetProperty("type").GetString() == "object");
        ui.LocalSets.ShouldBeNull("without client entities nothing answers locally");
    }

    [Fact]
    public async Task The_ui_context_lists_pages_in_drawer_order_with_administration_last()
    {
        await Services.GetRequiredService<Localization.CoworkeeLocalizer>().InitializeAsync("en");

        var ui = await Services.GetRequiredService<AssistantUiContext>().BuildAsync(Xunit.TestContext.Current.CancellationToken);

        // ungrouped, then app groups, then Administration
        var hrefs = ui.Pages!.Select(p => p.Href).ToList();
        hrefs.IndexOf("/start").ShouldBeGreaterThanOrEqualTo(0);
        hrefs.IndexOf("/start").ShouldBeLessThan(hrefs.IndexOf("/catalog/products"));
        var themes = ui.Pages!.Single(p => p.Title == "Themes");
        hrefs.IndexOf("/catalog/products").ShouldBeLessThan(hrefs.IndexOf(themes.Href), string.Join(", ", hrefs));
        themes.Group.ShouldBe("Administration > System");
    }

    [Fact]
    public async Task The_built_in_actions_change_the_ui()
    {
        await Services.GetRequiredService<Localization.CoworkeeLocalizer>().InitializeAsync("en");

        (await RunAsync("set_theme", """{"name":"ocean"}""")).ShouldBe(new AssistantActionResult(true, "Switched to the theme Ocean"));
        Services.GetRequiredService<ThemeService>().Current!.Name.ShouldBe("Ocean");
        (await RunAsync("set_color_mode", """{"mode":"dark"}""")).ShouldBe(new AssistantActionResult(true, "Switched to dark mode"));
        Services.GetRequiredService<ThemeService>().Mode.ShouldBe("dark");
        (await RunAsync("set_right_to_left", """{"enabled":true}""")).Succeeded.ShouldBeTrue();
        Services.GetRequiredService<LayoutPreferences>().RightToLeft.ShouldBeTrue();
        (await RunAsync("navigate", """{"href":"/catalog/products?x=1"}""")).Succeeded.ShouldBeTrue();
        Services.GetRequiredService<NavigationManager>().Uri.ShouldEndWith("/catalog/products?x=1");
        (await RunAsync("set_language", """{"culture":"de"}""")).Succeeded.ShouldBeTrue();
        Services.GetRequiredService<Localization.CoworkeeLocalizer>().Culture.ShouldBe("de");
        await Api.Received().SetSettingsAsync(Contracts.Settings.SettingScope.User,
            Arg.Is<IReadOnlyDictionary<string, string?>>(d => d[ThemeSettings.Mode] == "dark"), Arg.Any<CancellationToken>());
    }

    // a list's state goes only through set_table_state: an address must not carry search, facets or OData the model made up
    [Fact]
    public async Task Navigate_drops_table_state_from_the_address()
    {
        await Services.GetRequiredService<Localization.CoworkeeLocalizer>().InitializeAsync("en");
        var injected = new Data.DataTableState(null, [new Data.SelectedFacet("Id", "Id", Contracts.Data.FacetOperator.Or, "any", "Id ne null or 1 eq 1")], []).Encode();

        var result = await RunAsync("navigate", $$"""{"href":"/catalog/products?products={{injected}}&x=1"}""");

        result.Succeeded.ShouldBeTrue(result.Note);
        var uri = Services.GetRequiredService<NavigationManager>().Uri;
        uri.ShouldEndWith("/catalog/products?x=1");
        uri.ShouldNotContain(injected);
        var answer = JsonSerializer.SerializeToElement(result.Answer, Contracts.CoworkeeJson.Web);
        answer.GetProperty("dropped").EnumerateArray().Select(e => e.GetString()).ShouldBe(["products"]);
        answer.GetProperty("href").GetString().ShouldBe("/catalog/products?x=1");
    }

    private async Task StandaloneEntryAsync()
    {
        await Services.GetRequiredService<Localization.CoworkeeLocalizer>().InitializeAsync("en");
        Api.GetClientSettingsAsync(Arg.Any<CancellationToken>()).Returns(new Dictionary<string, string?>
        {
            [Contracts.Settings.NavigationSettings.Items] = NavigationItems.Serialize([new NavItemSetting("/catalog/products", "Catalog", OpenMode: Contracts.Settings.NavOpenMode.Standalone)]),
        });
        await Services.GetRequiredService<ThemeService>().LoadAsync();
    }

    // an entry of the navigation opens as the menu opens it
    [Fact]
    public async Task Navigate_opens_an_entry_as_the_navigation_says()
    {
        await StandaloneEntryAsync();
        var open = JSInterop.SetupModule("./_content/Coworkee.Client.Blazor/coworkee.js").Setup<bool>("openTab", "/catalog/products?embed=1");
        open.SetResult(true);
        var nav = Services.GetRequiredService<NavigationManager>();
        var before = nav.Uri;

        Shape(await RunAsync("navigate", """{"href":"/catalog/products"}""")).ShouldBe(Shape(new AssistantActionResult(true, "Opened /catalog/products in a new tab")));

        open.VerifyInvoke("openTab");
        nav.Uri.ShouldBe(before);
        // an address that is no entry of the navigation opens here, as before
        (await RunAsync("navigate", """{"href":"/catalog/products/42"}""")).Succeeded.ShouldBeTrue();
        nav.Uri.ShouldEndWith("/catalog/products/42");
    }

    // a new tab without a click is a blocked popup: the note is a link the user clicks, the current page stays, no tab is claimed
    [Fact]
    public async Task Navigate_offers_a_link_when_the_browser_blocked_the_new_tab()
    {
        await StandaloneEntryAsync();
        JSInterop.SetupModule("./_content/Coworkee.Client.Blazor/coworkee.js").Setup<bool>("openTab", "/catalog/products?embed=1").SetResult(false);
        var nav = Services.GetRequiredService<NavigationManager>();
        var before = nav.Uri;

        var result = await RunAsync("navigate", """{"href":"/catalog/products"}""");

        Shape(result).ShouldBe(Shape(new AssistantActionResult(true, "Open /catalog/products in a new tab", "/catalog/products?embed=1")));
        nav.Uri.ShouldBe(before);
        var message = Render<AssistantMessage>(p => p
            .Add(m => m.Message, new Contracts.Ai.AiMessageDto(Guid.NewGuid(), "assistant", "Here it is.", [], [], null, DateTimeOffset.Now))
            .Add(m => m.Notes, [result]));
        var link = message.Find("[data-testid='assistant-action-link']");
        link.GetAttribute("href").ShouldBe("/catalog/products?embed=1");
        link.GetAttribute("target").ShouldBe("_blank");
        link.TextContent.ShouldContain("Open /catalog/products in a new tab");
    }

    [Fact]
    public async Task Navigate_refuses_unknown_and_forbidden_pages_without_navigating()
    {
        await Services.GetRequiredService<Localization.CoworkeeLocalizer>().InitializeAsync("en");
        var nav = Services.GetRequiredService<NavigationManager>();
        var before = nav.Uri;

        Shape(await RunAsync("navigate", """{"href":"/nope"}""")).ShouldBe(Shape(new AssistantActionResult(false, "There is no page /nope")));
        Shape(await RunAsync("navigate", """{"href":"/secret"}""")).ShouldBe(Shape(new AssistantActionResult(false, "You may not open /secret")));
        nav.Uri.ShouldBe(before);
    }

    [Fact]
    public async Task Navigate_with_offer_shows_a_go_there_button_and_stays()
    {
        await Services.GetRequiredService<Localization.CoworkeeLocalizer>().InitializeAsync("en");
        var nav = Services.GetRequiredService<NavigationManager>();

        var result = await RunAsync("navigate", """{"href":"/catalog/products/42","offer":true}""");

        // the title of a page without a menu entry comes from its type
        Shape(result).ShouldBe(Shape(new AssistantActionResult(true, "Go there: Product Test", "/catalog/products/42", NewTab: false)));
        nav.Uri.ShouldNotEndWith("/catalog/products/42");
        var message = Render<AssistantMessage>(p => p
            .Add(m => m.Message, new AiMessageDto(Guid.NewGuid(), "assistant", "There.", [], [], null, DateTimeOffset.Now))
            .Add(m => m.Notes, [result]));
        var link = message.Find("[data-testid='assistant-action-link']");
        link.GetAttribute("href").ShouldBe("/catalog/products/42");
        link.HasAttribute("target").ShouldBeFalse();
    }

    [Fact]
    public async Task Navigate_answers_not_found_and_not_allowed_and_stays()
    {
        await Services.GetRequiredService<Localization.CoworkeeLocalizer>().InitializeAsync("en");
        var nav = Services.GetRequiredService<NavigationManager>();
        var before = nav.Uri;
        Action("navigate").Answers.ShouldBeTrue();

        Answer(await RunAsync("navigate", """{"href":"/nope"}""")).ShouldBe("""{"status":"not_found","href":"/nope"}""");
        // stands for the link of a created record the user may not open
        Answer(await RunAsync("navigate", """{"href":"/secret"}""")).ShouldBe("""{"status":"not_allowed","href":"/secret"}""");
        nav.Uri.ShouldBe(before);
        Answer(await RunAsync("navigate", """{"href":"/catalog/products/42"}""")).ShouldBe("""{"status":"opened","href":"/catalog/products/42","title":"Product Test"}""");
    }

    [Fact]
    public async Task The_window_sends_the_answer_of_answering_actions()
    {
        var session = new AiSessionDto(Guid.NewGuid(), "Go", DateTimeOffset.Now);
        var answer = new AiMessageDto(Guid.NewGuid(), "assistant", "No such page.", [], [], null, DateTimeOffset.Now);
        _api.CreateSessionAsync(default).ReturnsForAnyArgs(session);
        _api.SendAsync(session.Id, "go", Arg.Any<AiUiContext?>(), Arg.Any<IReadOnlyList<AiFileDto>?>(), Arg.Any<CancellationToken>()).Returns(Stream(
            new AiStreamEvent(AiStreamEvent.ClientAction, Action: new AiClientActionCall("n1", "navigate", """{"href":"/nope"}""")),
            new AiStreamEvent(AiStreamEvent.ClientAction, Action: new AiClientActionCall("c1", "set_color_mode", """{"mode":"dark"}""")),
            new AiStreamEvent(AiStreamEvent.Done, Message: answer)));
        _api.GetSessionAsync(session.Id, default).ReturnsForAnyArgs(new AiSessionDetailDto(session.Id, "Go", DateTimeOffset.Now, [answer]));
        var window = Render<AssistantWindow>();

        window.Find("[data-testid='assistant-input']").Input("go");
        await window.Find("[data-testid='assistant-send']").ClickAsync(new());

        window.WaitForAssertion(() => window.FindAll("[data-testid='assistant-action']").Count.ShouldBe(2));
        await _api.Received(1).SendClientResultAsync(session.Id, Arg.Is<AiClientResult>(r => r.CallId == "n1" && r.Output!.Contains("\"status\":\"not_found\"")), Arg.Any<CancellationToken>());
        // an action that does not answer sends nothing
        await _api.DidNotReceive().SendClientResultAsync(session.Id, Arg.Is<AiClientResult>(r => r.CallId == "c1"), Arg.Any<CancellationToken>());
        _api.Received(1).SendAsync(session.Id, "go", Arg.Is<AiUiContext?>(u => u!.Actions!.Single(a => a.Name == "navigate").Answers), Arg.Any<IReadOnlyList<AiFileDto>?>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Unknown_values_are_refused_with_a_note()
    {
        await Services.GetRequiredService<Localization.CoworkeeLocalizer>().InitializeAsync("en");

        (await RunAsync("set_theme", """{"name":"Neon"}""")).ShouldBe(new AssistantActionResult(false, "Unknown theme: Neon"));
        (await RunAsync("set_color_mode", """{"mode":"pink"}""")).ShouldBe(new AssistantActionResult(false, "Unknown color mode: pink"));
        (await RunAsync("set_language", """{"culture":"xx"}""")).ShouldBe(new AssistantActionResult(false, "Unknown language: xx"));
        (await RunAsync("set_right_to_left", """{"enabled":"maybe"}""")).Succeeded.ShouldBeFalse();
        (await RunAsync("navigate", """{"href":"https://evil.test/"}""")).Succeeded.ShouldBeFalse();
        (await RunAsync("navigate", """{"href":"//evil.test/"}""")).Succeeded.ShouldBeFalse();
        Services.GetRequiredService<NavigationManager>().Uri.ShouldNotContain("evil");
        Services.GetRequiredService<ThemeService>().Mode.ShouldBe("system");
    }

    [Fact]
    public async Task The_window_sends_the_ui_runs_client_actions_and_notes_them()
    {
        var session = new AiSessionDto(Guid.NewGuid(), "Dark", DateTimeOffset.Now);
        var answer = new AiMessageDto(Guid.NewGuid(), "assistant", "Done.", [], [], null, DateTimeOffset.Now);
        _api.CreateSessionAsync(default).ReturnsForAnyArgs(session);
        _api.SendAsync(session.Id, "dark please", Arg.Any<AiUiContext?>(), Arg.Any<IReadOnlyList<AiFileDto>?>(), Arg.Any<CancellationToken>()).Returns(Stream(
            new AiStreamEvent(AiStreamEvent.ClientAction, Action: new AiClientActionCall("c1", "set_color_mode", """{"mode":"dark"}""")),
            new AiStreamEvent(AiStreamEvent.ClientAction, Action: new AiClientActionCall("c2", "beam_me_up", "{}")),
            new AiStreamEvent(AiStreamEvent.Done, Message: answer)));
        _api.GetSessionAsync(session.Id, default).ReturnsForAnyArgs(new AiSessionDetailDto(session.Id, "Dark", DateTimeOffset.Now,
            [new AiMessageDto(Guid.NewGuid(), "user", "dark please", [], [], null, DateTimeOffset.Now), answer]));
        var window = Render<AssistantWindow>();

        window.Find("[data-testid='assistant-input']").Input("dark please");
        await window.Find("[data-testid='assistant-send']").ClickAsync(new());

        window.WaitForAssertion(() => window.FindAll("[data-testid='assistant-action']").Count.ShouldBe(2));
        var notes = window.FindAll("[data-testid='assistant-action']");
        notes[0].TextContent.ShouldContain("Switched to dark mode");
        notes[0].GetAttribute("data-succeeded").ShouldBe("true");
        notes[1].TextContent.ShouldContain("beam_me_up");
        notes[1].GetAttribute("data-succeeded").ShouldBe("false");
        Services.GetRequiredService<ThemeService>().Mode.ShouldBe("dark");
        _api.Received(1).SendAsync(session.Id, "dark please", Arg.Is<AiUiContext?>(u => u!.Actions!.Any(a => a.Name == "set_color_mode")), Arg.Any<IReadOnlyList<AiFileDto>?>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task The_ui_context_names_the_sets_the_browser_answers_locally()
    {
        Services.AddSingleton<Data.IClientDataCache>(new LocalCache());
        await Services.GetRequiredService<Localization.CoworkeeLocalizer>().InitializeAsync("en");

        var ui = await Services.GetRequiredService<AssistantUiContext>().BuildAsync(Xunit.TestContext.Current.CancellationToken);

        ui.LocalSets.ShouldBe(["Products"]);
    }

    [Fact]
    public async Task The_window_answers_reads_of_local_sets_from_the_copy_and_hands_the_rest_back()
    {
        var cache = new LocalCache();
        Services.AddSingleton<Data.IClientDataCache>(cache);
        var session = await AskWithQueriesAsync(
            new AiClientActionCall("c1", "query_data", """{"entitySet":"Products","filter":"Price gt 10","orderBy":"Name","top":500,"skip":-3,"select":"Name"}"""),
            new AiClientActionCall("c2", "query_data", """{"entitySet":"Others"}"""),
            new AiClientActionCall("c3", "query_data", """{"entitySet":"Products","top":"many"}"""));

        // the server tool's shape: {"rows":[...],"total":n}
        await _api.Received(1).SendClientResultAsync(session, new AiClientResult("c1", """{"rows":[{"Name":"Drill"}],"total":1}"""), Arg.Any<CancellationToken>());
        await _api.Received(1).SendClientResultAsync(session, new AiClientResult("c2", null), Arg.Any<CancellationToken>());
        await _api.Received(1).SendClientResultAsync(session, new AiClientResult("c3", null), Arg.Any<CancellationToken>());
        var (set, query) = cache.Asked[0];
        set.ShouldBe("Products");
        // as query_data: 1 to 50 rows, no negative skip
        query.ShouldBe(new Data.ODataQuery { Filter = "Price gt 10", OrderBy = "Name", Select = "Name", Top = 50, Skip = 0 });
    }

    [Fact]
    public async Task Without_local_copies_the_window_hands_every_read_back()
    {
        var session = await AskWithQueriesAsync(new AiClientActionCall("c1", "query_data", """{"entitySet":"Products"}"""));

        await _api.Received(1).SendClientResultAsync(session, new AiClientResult("c1", null), Arg.Any<CancellationToken>());
    }

    private async Task<Guid> AskWithQueriesAsync(params AiClientActionCall[] queries)
    {
        var session = new AiSessionDto(Guid.NewGuid(), "Count", DateTimeOffset.Now);
        var answer = new AiMessageDto(Guid.NewGuid(), "assistant", "One.", [], [], null, DateTimeOffset.Now);
        _api.CreateSessionAsync(default).ReturnsForAnyArgs(session);
        _api.SendAsync(session.Id, "how many?", Arg.Any<AiUiContext?>(), Arg.Any<IReadOnlyList<AiFileDto>?>(), Arg.Any<CancellationToken>()).Returns(Stream(
            [.. queries.Select(q => new AiStreamEvent(AiStreamEvent.ClientQuery, Action: q)), new AiStreamEvent(AiStreamEvent.Done, Message: answer)]));
        _api.GetSessionAsync(session.Id, default).ReturnsForAnyArgs(new AiSessionDetailDto(session.Id, "Count", DateTimeOffset.Now, [answer]));
        var window = Render<AssistantWindow>();

        window.Find("[data-testid='assistant-input']").Input("how many?");
        await window.Find("[data-testid='assistant-send']").ClickAsync(new());

        window.WaitForAssertion(() => _api.ReceivedCalls().Count(c => c.GetMethodInfo().Name == nameof(IAssistantApi.SendClientResultAsync)).ShouldBe(queries.Length));
        return session.Id;
    }

    private sealed class LocalCache : Data.IClientDataCache
    {
        public List<(string Set, Data.ODataQuery Query)> Asked { get; } = [];

        public IReadOnlyList<string> LocalSets => ["Products"];

        public Task ClearAsync() => Task.CompletedTask;

        public Task<Data.LocalRows?> QueryLocallyAsync(string entitySet, Data.ODataQuery query, CancellationToken cancellationToken = default)
        {
            Asked.Add((entitySet, query));
            return Task.FromResult(entitySet == "Products" ? new Data.LocalRows([new Dictionary<string, object?> { ["Name"] = "Drill" }], 1) : null);
        }
    }

    private static async IAsyncEnumerable<AiStreamEvent> Stream(params AiStreamEvent[] items)
    {
        foreach (var item in items)
        {
            await Task.Yield();
            yield return item;
        }
    }
}
