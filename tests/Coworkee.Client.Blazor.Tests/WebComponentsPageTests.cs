using System.Security.Claims;
using System.Text.Json;
using System.Text.Json.Serialization;
using Bunit;
using Bunit.TestDoubles;
using Coworkee.Client.Blazor.Components.Widgets;
using Coworkee.Client.Blazor.Pages.Developer;
using Coworkee.Client.Blazor.Security;
using Coworkee.Contracts.Identity;
using Coworkee.Contracts.Realtime;
using Coworkee.Contracts.Settings;
using Coworkee.Contracts.Widgets;
using Microsoft.Extensions.DependencyInjection;
using MudBlazor;
using MudBlazor.Extensions.Components;
using MudBlazor.Extensions.Components.ObjectEdit;
using NSubstitute;

namespace Coworkee.Client.Blazor.Tests;

/// <summary>
/// The page Web components of the developer portal: cards from the manifest, a widget's attribute editor with live preview, the snippet with only the
/// changed attributes, the event log and the widget origins for those who manage settings.
/// </summary>
public sealed class WebComponentsPageTests : ClientTestBase
{
    private const string BaseUrl = "https://api.example.com/widgets";
    private static readonly SettingScope[] Global = [SettingScope.Global];

    private static readonly WidgetDto Test = new("cw-test", "Test list", "Tracking", "Rows of a set.", "Anonymous", "None",
    [
        Parameter("Group", "group", "string"),
        Parameter("PageSize", "page-size", "number", 10),
        Parameter("Dense", "dense", "boolean", false),
        Parameter("Title", "title", "string"),
        Parameter("Columns", "columns", "json"),
        new("Sort", "sort", "enum", false, "The column to sort by", JsonSerializer.SerializeToElement("Name"), ["Name", "Price"], [0, 1]),
    ],
    [new WidgetEventDto("row-selected", [Parameter("Id", "id", "string")])],
    ["cw-test__row"]);

    private static readonly WidgetDto Map = new("cw-map", "Map", "Tracking", null, "ApiKey, Login", "None", [], [], []);

    private static readonly WidgetDto SignIn = new("cw-sign-in", "Sign-in button", null, null, "Anonymous", "None", [], [], []);

    private readonly IApiKeysApi _keys = Substitute.For<IApiKeysApi>();
    private readonly BunitAuthorizationContext _authorization;
    // the real clock unless a test takes its own before the first render
    private TimeProvider _clock = TimeProvider.System;

    public WebComponentsPageTests()
    {
        Api.GetWidgetsAsync(Arg.Any<CancellationToken>())
            .Returns(new WidgetsInfoDto(BaseUrl, new WidgetManifestDto([], [], "cw-overlay", [Test, Map, SignIn]), new Dictionary<string, string>()));
        _keys.GetMineAsync(Arg.Any<CancellationToken>()).Returns([]);
        Services.AddSingleton(_keys);
        // a clock that asks _clock each time: the first render (the popover provider above) may resolve the singleton before a test takes its own clock
        Services.AddSingleton<TimeProvider>(new SwitchableClock(() => _clock));
        // the real pages, so links follow Replace and Disable
        Services.AddSingleton(sp => new Navigation.CoworkeePages(Navigation.LibraryPages.All, sp.GetRequiredService<CoworkeeClientOptions>()));
        Api.GetSettingDefinitionsAsync(false, Arg.Any<CancellationToken>()).Returns(
        [
            new SettingGroupDto(WidgetSettingNames.Group, "Web components",
            [
                new(WidgetSettingNames.Origins, "Web component origins", null, SettingType.Text, null, Global, null),
                new(WidgetSettingNames.OnlyListedOrigins, "Only listed origins", null, SettingType.Bool, "false", Global, null),
                new(WidgetSettingNames.AllowedIpRanges, "Allowed IP ranges", null, SettingType.Text, null, Global, null),
            ], "/developer/web-components"),
        ]);
        Api.GetSettingsAsync(SettingScope.Global, Arg.Any<CancellationToken>()).Returns([new SettingValueDto(WidgetSettingNames.Origins, "https://shop.example.com", true)]);
        _authorization = AddAuthorization();
        Render<MudPopoverProvider>();
    }

    [Fact]
    public void The_list_shows_cards_from_the_manifest_grouped()
    {
        var page = Render<WebComponents>();

        page.WaitForAssertion(() => page.FindAll("section[data-group]").Select(s => s.GetAttribute("data-group")).ShouldBe(["Tracking", ""]));
        page.FindAll("[data-group='Tracking'] [data-tag]").Select(c => c.GetAttribute("data-tag")).ShouldBe(["cw-test", "cw-map"]);
        page.Find("[data-group='']").TextContent.ShouldContain("Other");
        page.FindAll("[data-auth='Anonymous']").Select(c => c.Closest("[data-tag]")!.GetAttribute("data-tag")).ShouldBe(["cw-test", "cw-sign-in"]);
        page.Find("[data-tag='cw-map']").TextContent.ShouldContain("Publishable key");
        page.Find("[data-tag='cw-map']").TextContent.ShouldContain("Sign-in");
        page.Find("[data-tag='cw-test'] a").GetAttribute("href").ShouldBe("/developer/web-components/cw-test");
        page.Find("[data-testid='wc-loader'] code").TextContent.ShouldBe($"<script src=\"{BaseUrl}/cw.js\"></script>");
    }

    // the manifest carries the English texts of the registration; the list and the detail page show them in the user's language
    [Fact]
    public async Task Titles_descriptions_and_groups_show_in_the_language_of_the_user()
    {
        Localization.GetTextsAsync("en", Arg.Any<CancellationToken>()).Returns(new Contracts.Localization.TextsDto("en", new Dictionary<string, string>
        {
            ["Test list"] = "Testliste", ["Rows of a set."] = "Zeilen einer Menge.", ["Tracking"] = "Sendungsverfolgung",
        }));
        await Services.GetRequiredService<Localization.CoworkeeLocalizer>().UseAsync("en");

        var list = Render<WebComponents>();
        list.WaitForAssertion(() => list.Find("[data-tag='cw-test']").TextContent.ShouldContain("Testliste"));
        list.Find("[data-tag='cw-test']").TextContent.ShouldContain("Zeilen einer Menge.");
        list.Find("[data-group='Tracking'] h2").TextContent.ShouldBe("Sendungsverfolgung");

        var detail = Render<WebComponent>(p => p.Add(c => c.Tag, "cw-test"));
        detail.WaitForAssertion(() => detail.Find("h1").TextContent.ShouldBe("Testliste"));
        detail.Markup.ShouldContain("Zeilen einer Menge.");
    }

    [Fact]
    public async Task Changing_a_property_updates_the_snippet_with_only_changed_attributes()
    {
        var page = Render<WebComponent>(p => p.Add(c => c.Tag, "cw-test"));
        page.WaitForAssertion(() => page.Find("[data-testid='wc-snippet-code'] code").TextContent.ShouldEndWith("<cw-test></cw-test>"));

        await InputByLabel(page.Find("[data-testid='wc-editor']"), "Page size").ChangeAsync(new() { Value = "25" });
        await page.Find("[data-testid='wc-editor'] input[type='checkbox']").ChangeAsync(new() { Value = true });

        page.WaitForAssertion(() =>
        {
            var snippet = page.Find("[data-testid='wc-snippet-code'] code").TextContent;
            snippet.ShouldContain("<cw-test page-size=\"25\" dense></cw-test>");
            snippet.ShouldNotContain("group=");
            // the default theme needs no data-theme
            snippet.ShouldStartWith($"<script src=\"{BaseUrl}/cw.js\"></script>");
        });
    }

    [Fact]
    public void FromAttributes_reads_an_element_back_into_the_same_snippet()
    {
        var attributes = new Dictionary<string, string?>
        {
            ["page-size"] = "25", ["DENSE"] = "", ["title"] = "Ships & boats", ["columns"] = """{"x":1}""", ["sort"] = "price", ["group"] = "search",
        };

        var values = WidgetPropertyEditor.FromAttributes(Test, attributes);

        values["PageSize"].ShouldBe(25d);
        values["Sort"].ShouldBe("Price");
        WidgetSnippet.Tag(Test, values).ShouldBe("""<cw-test group="search" page-size="25" dense title="Ships &amp; boats" columns='{"x":1}' sort="Price"></cw-test>""");
        // nothing set: every parameter at its default, no attribute
        WidgetSnippet.Tag(Test, WidgetPropertyEditor.FromAttributes(Test, new Dictionary<string, string?> { ["page-size"] = "10", ["sort"] = "nope", ["columns"] = "{bad" }))
            .ShouldBe("<cw-test></cw-test>");
    }

    [Fact]
    public void WidgetSnippet_Build_encodes_strings_and_writes_json_attributes()
    {
        var values = new Dictionary<string, object?> { ["Title"] = "<a & b>", ["Columns"] = new Point(1), ["Dense"] = false, ["PageSize"] = 10d };

        var snippet = WidgetSnippet.Build(BaseUrl + "/", Test, values, "pk_abc", "de-DE", "dark");

        snippet.ShouldBe($$"""
            <script src="{{BaseUrl}}/cw.js" data-key="pk_abc" data-culture="de-DE" data-theme="dark"></script>
            <cw-test title="&lt;a &amp; b&gt;" columns='{"x":1}'></cw-test>
            """.ReplaceLineEndings("\n"));
        // a single quote inside JSON cannot end the attribute
        WidgetSnippet.Tag(Test, new Dictionary<string, object?> { ["Columns"] = JsonDocument.Parse("""{"a":"it's"}""").RootElement })
            .ShouldBe("<cw-test columns='{\"a\":\"it&#39;s\"}'></cw-test>");
    }

    [Fact]
    public async Task The_preview_frame_url_carries_attributes_theme_culture_key_and_hostile()
    {
        _authorization.SetAuthorized("Ada");
        var key = new ApiKeyDto(Guid.NewGuid(), Guid.NewGuid(), "Shop", null, "pk_abc", ["Products.View"], DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddDays(30),
            null, null, null, ApiKeyKind.Publishable, ["https://shop.example.com"], null, "pk_abc123");
        var personal = key with { Id = Guid.NewGuid(), Name = "Script", Kind = ApiKeyKind.Personal, PublishableKey = null };
        _keys.GetMineAsync(Arg.Any<CancellationToken>()).Returns([key, personal]);
        var page = Render<WebComponent>(p => p.Add(c => c.Tag, "cw-test"));
        page.WaitForAssertion(() => page.Find("iframe[data-testid='widget-preview']"));
        // a key counts as a foreign site sees it
        await page.InvokeAsync(() => page.FindComponent<MudToggleGroup<bool>>().Instance.ValueChanged.InvokeAsync(false));

        await page.InvokeAsync(() => page.FindComponents<MudSelect<Guid?>>().Single().Instance.ValueChanged.InvokeAsync(key.Id));
        await page.InvokeAsync(() => page.FindComponents<MudSelect<string>>().First(s => s.Instance.Label == "Theme").Instance.ValueChanged.InvokeAsync("dark"));
        await page.InvokeAsync(() => page.FindComponents<MudSelect<string>>().First(s => s.Instance.Label == "Language").Instance.ValueChanged.InvokeAsync("de-DE"));
        await InputByLabel(page.Find("[data-testid='wc-editor']"), "Page size").ChangeAsync(new() { Value = "25" });
        await page.FindComponents<MudSwitch<bool>>().Single(s => s.Instance.Label == "Hostile CSS").Find("input").ChangeAsync(new() { Value = true });

        page.WaitForAssertion(() =>
        {
            var source = page.Find("iframe[data-testid='widget-preview']").GetAttribute("src")!;
            source.ShouldStartWith($"{BaseUrl}/frame?");
            source.ShouldContain("tag=cw-test");
            source.ShouldContain("attrs=" + Uri.EscapeDataString("""{"page-size":25}"""));
            source.ShouldContain("culture=de-DE");
            source.ShouldContain("key=pk_abc123");
            source.ShouldContain("theme=dark");
            source.ShouldContain("hostile=1");
            source.ShouldContain("events=row-selected");
        });
        page.Find("iframe[data-testid='widget-preview']").GetAttribute("sandbox").ShouldBe("allow-scripts allow-same-origin allow-popups allow-forms");
        page.Find("[data-testid='wc-snippet-code'] code").TextContent.ShouldStartWith($"<script src=\"{BaseUrl}/cw.js\" data-key=\"pk_abc123\" data-culture=\"de-DE\" data-theme=\"dark\">");
        // only publishable keys are offered
        page.FindComponents<MudSelectItem<Guid?>>().Select(i => i.Instance.Value).ShouldBe([null, key.Id]);
        // the frame's messages count only from the widgets' origin, or "as me" this one
        JSInterop.Invocations.ShouldContain(i => i.Identifier == "listen" && ((string[])i.Arguments[1]!).SequenceEqual(new[] { "https://api.example.com", "http://localhost" }));
    }

    [Fact]
    public async Task Events_from_the_frame_appear_in_the_log()
    {
        var page = Render<WebComponent>(p => p.Add(c => c.Tag, "cw-test"));
        page.WaitForAssertion(() => page.Find("[data-testid='widget-preview']"));
        var frame = page.FindComponent<WidgetPreviewFrame>().Instance;

        await page.InvokeAsync(() => frame.OnFrameEvent("row-selected", """{"id":"7"}"""));

        page.WaitForAssertion(() => page.Find("[data-testid='wc-log'] [data-log='row-selected'] pre").TextContent.ShouldBe("""{"id":"7"}"""));

        // newest first, at most 100
        for (var i = 0; i < WebComponent.LogSize + 5; i++)
        {
            var detail = $$"""{"id":"{{i}}"}""";
            await page.InvokeAsync(() => frame.OnFrameEvent("row-selected", detail));
        }

        page.WaitForAssertion(() => page.FindAll("[data-testid='wc-log'] [data-log]").Count.ShouldBe(WebComponent.LogSize));
        page.Find("[data-testid='wc-log'] [data-log] pre").TextContent.ShouldBe("""{"id":"104"}""");
    }

    [Fact]
    public void A_save_elsewhere_shows_the_new_origins_at_once()
    {
        // the hub takes signed-in users only
        _authorization.SetAuthorized("Ada");
        var panel = Render<WidgetSettingsPanel>();
        panel.WaitForAssertion(() => panel.Find($"[data-widget-setting='{WidgetSettingNames.Origins}'] textarea").GetAttribute("value").ShouldBe("https://shop.example.com"));
        Api.GetSettingsAsync(SettingScope.Global, Arg.Any<CancellationToken>()).Returns(
            [new SettingValueDto(WidgetSettingNames.Origins, "https://shop.example.com\nhttps://blog.example.com", true)]);

        Services.GetRequiredService<FakeRealtimeConnection>().Push(SettingTopics.Global);

        panel.WaitForAssertion(() => panel.Find($"[data-widget-setting='{WidgetSettingNames.Origins}'] textarea").GetAttribute("value")
            .ShouldBe("https://shop.example.com\nhttps://blog.example.com"));
    }

    [Fact]
    public async Task An_origin_the_server_would_refuse_blocks_saving()
    {
        var panel = Render<WidgetSettingsPanel>();
        panel.WaitForAssertion(() => panel.Find($"[data-widget-setting='{WidgetSettingNames.Origins}'] textarea"));

        await panel.Find($"[data-widget-setting='{WidgetSettingNames.Origins}'] textarea").ChangeAsync(new() { Value = "https://shop.example.com\nshop" });

        panel.WaitForAssertion(() => panel.Find("[data-testid='widget-setting-problem']").TextContent.ShouldContain("shop is not a site address"));
        panel.Find("[data-testid='widget-settings-save']").HasAttribute("disabled").ShouldBeTrue();

        await panel.Find($"[data-widget-setting='{WidgetSettingNames.Origins}'] textarea").ChangeAsync(new() { Value = "https://shop.example.com\nhttps://blog.example.com" });
        await panel.Find("[data-testid='widget-settings-save']").ClickAsync(new());

        await Api.Received(1).SetSettingsAsync(SettingScope.Global,
            Arg.Is<IReadOnlyDictionary<string, string?>>(c => c.Count == 1 && c[WidgetSettingNames.Origins] == "https://shop.example.com\nhttps://blog.example.com"),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public void The_origins_panel_needs_the_settings_permission()
    {
        _authorization.SetAuthorized("Ada");
        var page = Render<WebComponents>();
        page.WaitForAssertion(() => page.Find("[data-tag='cw-test']"));
        page.FindAll("[data-testid='wc-origins']").ShouldBeEmpty();
        Api.DidNotReceive().GetSettingDefinitionsAsync(Arg.Any<bool>(), Arg.Any<CancellationToken>());

        _authorization.SetPolicies(PermissionPolicy.For(SettingsPermissions.Manage));
        page = Render<WebComponents>();

        page.WaitForAssertion(() => page.Find("[data-testid='wc-origins'] [data-testid='widget-settings']"));
    }

    [Fact]
    public void A_cleared_value_means_the_default_and_writes_no_attribute()
    {
        var values = new Dictionary<string, object?> { ["PageSize"] = null, ["Sort"] = null, ["Title"] = null, ["Columns"] = JsonDocument.Parse("null").RootElement };

        WidgetSnippet.Tag(Test, values).ShouldBe("<cw-test></cw-test>");
        WidgetSnippet.Attributes(Test, values).ShouldBeEmpty();
    }

    [Fact]
    public void An_unknown_auth_mode_shows_its_name()
    {
        var mode = WebComponents.Modes("Anonymous, Partner").Last();

        mode.Label.ShouldBeNull();
        WebComponents.Label(Services.GetRequiredService<Localization.CoworkeeLocalizer>(), mode).ShouldBe("Partner");
    }

    [Fact]
    public void Links_go_through_the_page_registry()
    {
        var options = Services.GetRequiredService<CoworkeeClientOptions>();
        options.Pages.Replace("web-component", "/tools/components/{Tag}");
        var list = Render<WebComponents>();
        list.WaitForAssertion(() => list.Find("[data-tag='cw-test'] a").GetAttribute("href").ShouldBe("/tools/components/cw-test"));

        // the detail page turned off: the cards link nowhere
        options.Pages.Disable("web-component");
        list = Render<WebComponents>();
        list.WaitForAssertion(() => list.Find("[data-tag='cw-test']"));
        list.FindAll("[data-tag='cw-test'] a").ShouldBeEmpty();
    }

    [Fact]
    public void The_detail_page_hides_links_to_pages_that_are_turned_off()
    {
        _authorization.SetAuthorized("Ada").SetPolicies(PermissionPolicy.For(ApiKeyPermissions.CreatePublishable));
        var page = Render<WebComponent>(p => p.Add(c => c.Tag, "cw-test"));
        page.WaitForAssertion(() => page.Find("[data-testid='wc-create-key']").GetAttribute("href").ShouldBe("/profile/api-keys"));
        page.Find("[data-testid='wc-back']").GetAttribute("href").ShouldBe("/developer/web-components");

        // the API keys live on the profile page
        Services.GetRequiredService<CoworkeeClientOptions>().Pages.Disable("profile").Disable("web-components");
        page = Render<WebComponent>(p => p.Add(c => c.Tag, "cw-test"));

        page.WaitForAssertion(() => page.Find("[data-testid='wc-snippet']"));
        page.FindAll("[data-testid='wc-create-key']").ShouldBeEmpty();
        page.FindAll("[data-testid='wc-back']").ShouldBeEmpty();
    }

    [Fact]
    public async Task The_key_picker_follows_keys_created_and_revoked_elsewhere()
    {
        var me = Guid.NewGuid();
        _authorization.SetAuthorized("Ada").SetClaims(new Claim("sub", me.ToString()));
        var key = new ApiKeyDto(Guid.NewGuid(), me, "Shop", null, "pk_abc", ["Products.View"], DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddDays(30),
            null, null, null, ApiKeyKind.Publishable, ["https://shop.example.com"], null, "pk_abc123");
        var page = Render<WebComponent>(p => p.Add(c => c.Tag, "cw-test"));
        page.WaitForAssertion(() => page.Find("[data-testid='wc-snippet']"));
        page.FindComponents<MudSelectItem<Guid?>>().Select(i => i.Instance.Value).ShouldBe([null]);
        var realtime = Services.GetRequiredService<FakeRealtimeConnection>();

        _keys.GetMineAsync(Arg.Any<CancellationToken>()).Returns([key]);
        realtime.Push(RealtimeTopics.User(me), RealtimeEventTypes.EntityChanged, new EntityChangedPayload("ApiKey", key.Id.ToString(), EntityChangedPayload.Created, []));

        page.WaitForAssertion(() => page.FindComponents<MudSelectItem<Guid?>>().Select(i => i.Instance.Value).ShouldBe([null, key.Id]));
        await page.InvokeAsync(() => page.FindComponents<MudSelect<Guid?>>().Single().Instance.ValueChanged.InvokeAsync(key.Id));
        page.WaitForAssertion(() => page.Find("[data-testid='wc-snippet-code'] code").TextContent.ShouldContain("data-key=\"pk_abc123\""));

        // revoked: gone from the picker and from the snippet; other events of the user's topic change nothing
        _keys.GetMineAsync(Arg.Any<CancellationToken>()).Returns([key with { RevokedAt = DateTimeOffset.UtcNow }]);
        realtime.Push(RealtimeTopics.User(me), RealtimeEventTypes.EntityChanged, new EntityChangedPayload("SettingValue", "x", EntityChangedPayload.Updated, []));
        page.Find("[data-testid='wc-snippet-code'] code").TextContent.ShouldContain("data-key=");
        realtime.Push(RealtimeTopics.User(me), RealtimeEventTypes.EntityChanged, new EntityChangedPayload("ApiKey", key.Id.ToString(), EntityChangedPayload.Updated, ["RevokedAt"]));

        page.WaitForAssertion(() => page.FindComponents<MudSelectItem<Guid?>>().Select(i => i.Instance.Value).ShouldBe([null]));
        page.Find("[data-testid='wc-snippet-code'] code").TextContent.ShouldNotContain("data-key=");
    }

    [Fact]
    public async Task Typing_reloads_the_preview_once_after_a_quiet_moment()
    {
        // the pause runs on a clock of the test: a slow machine (a full run) must not end it before the "not yet" check
        var clock = new Microsoft.Extensions.Time.Testing.FakeTimeProvider();
        _clock = clock;
        var page = Render<WebComponent>(p => p.Add(c => c.Tag, "cw-test"));
        page.WaitForAssertion(() => page.Find("iframe[data-testid='widget-preview']"));
        var first = page.Find("iframe[data-testid='widget-preview']").GetAttribute("src");

        await InputByLabel(page.Find("[data-testid='wc-editor']"), "Page size").ChangeAsync(new() { Value = "2" });
        await InputByLabel(page.Find("[data-testid='wc-editor']"), "Page size").ChangeAsync(new() { Value = "25" });

        // the snippet follows at once, the frame after the pause, with the last value only
        page.Find("[data-testid='wc-snippet-code'] code").TextContent.ShouldContain("page-size=\"25\"");
        clock.Advance(WidgetPreviewFrame.Debounce - TimeSpan.FromMilliseconds(1));
        page.Find("iframe[data-testid='widget-preview']").GetAttribute("src").ShouldBe(first);
        clock.Advance(TimeSpan.FromMilliseconds(1));
        page.WaitForAssertion(() => page.Find("iframe[data-testid='widget-preview']").GetAttribute("src")!.ShouldContain(Uri.EscapeDataString("""{"page-size":25}""")), TimeSpan.FromSeconds(5));
    }

    private sealed class SwitchableClock(Func<TimeProvider> current) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => current().GetUtcNow();

        public override long GetTimestamp() => current().GetTimestamp();

        public override long TimestampFrequency => current().TimestampFrequency;

        public override TimeZoneInfo LocalTimeZone => current().LocalTimeZone;

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period) => current().CreateTimer(callback, state, dueTime, period);
    }

    private static readonly WidgetDto Table = new("cw-table", "Table", null, null, "ApiKey, Login", "None",
    [
        Parameter("Set", "set", "string") with { Format = WidgetFormats.ODataSet },
        Parameter("Columns", "columns", "string") with { Format = WidgetFormats.ODataColumns + "set" },
        Parameter("Filter", "filter", "string"),
    ], [], []);

    private static readonly Dictionary<string, IReadOnlyList<string>> Readable = new()
    {
        ["Products"] = ["Id", "Name", "Price"],
        ["Orders"] = ["Id", "Number"],
    };

    // the set from those the user may read, the columns from its properties in picked order; another set clears them; filter stays typed
    [Fact]
    public async Task Set_and_columns_are_picked_from_what_the_user_may_read()
    {
        IReadOnlyDictionary<string, object?> values = new Dictionary<string, object?>();
        var editor = Render<WidgetPropertyEditor>(p => p.Add(e => e.Widget, Table).Add(e => e.Sets, Readable).Add(e => e.ValuesChanged, v => values = v));
        MudExSelect<string> SetPicker() => editor.FindComponents<MudExSelect<string>>().Single(s => !s.Instance.MultiSelection).Instance;
        MudExSelect<string> ColumnPicker() => editor.FindComponents<MudExSelect<string>>().Single(s => s.Instance.MultiSelection).Instance;

        SetPicker().ItemCollection.ShouldBe(["Orders", "Products"]);
        ColumnPicker().Disabled.ShouldBeTrue(); // no set, nothing to pick from
        editor.FindComponents<MudExSelect<string>>().Count.ShouldBe(2); // the filter is free text

        await editor.InvokeAsync(() => SetPicker().ValueChanged.InvokeAsync("Products"));
        values["Set"].ShouldBe("Products");
        editor.WaitForAssertion(() => ColumnPicker().ItemCollection.ShouldBe(["Id", "Name", "Price"]));
        ColumnPicker().Disabled.ShouldBeFalse();

        await editor.InvokeAsync(() => ColumnPicker().SelectedValuesChanged.InvokeAsync(new HashSet<string> { "Price" }));
        await editor.InvokeAsync(() => ColumnPicker().SelectedValuesChanged.InvokeAsync(new HashSet<string> { "Name", "Price" }));
        values["Columns"].ShouldBe("Price,Name"); // in picked order, not the list's
        WidgetSnippet.Tag(Table, values).ShouldBe("""<cw-table set="Products" columns="Price,Name"></cw-table>""");

        await editor.InvokeAsync(() => SetPicker().ValueChanged.InvokeAsync("Orders"));
        values["Columns"].ShouldBeNull(); // the old set's columns would not read
        editor.WaitForAssertion(() => ColumnPicker().ItemCollection.ShouldBe(["Id", "Number"]));
    }

    private static readonly WidgetDto Record = new("cw-record", "Record", null, null, "ApiKey, Login", "None",
    [
        Parameter("Set", "set", "string") with { Format = WidgetFormats.ODataSet },
        Parameter("Groups", "groups", "string") with { Format = WidgetFormats.ODataGroups + "set" },
    ], [], []);

    // groups of columns are built: a name and columns per group, written as "Group A:Name,Price;Group B:Id"; another set clears them
    [Fact]
    public async Task Groups_are_built_from_the_columns_of_the_chosen_set()
    {
        IReadOnlyDictionary<string, object?> values = new Dictionary<string, object?>();
        var editor = Render<WidgetPropertyEditor>(p => p.Add(e => e.Widget, Record).Add(e => e.Sets, Readable).Add(e => e.ValuesChanged, v => values = v));
        WidgetGroupsBuilder Builder() => editor.FindComponent<WidgetGroupsBuilder>().Instance;

        Builder().Disabled.ShouldBeTrue(); // no set, nothing to pick from
        await editor.InvokeAsync(() => editor.FindComponents<MudExSelect<string>>().Single().Instance.ValueChanged.InvokeAsync("Products"));
        editor.WaitForAssertion(() => Builder().Offered.ShouldBe(["Id", "Name", "Price"]));

        // the selects render again after their own awaits: find and click in one turn of the renderer, never on a tree that changed in between
        await editor.InvokeAsync(() => editor.Find("[data-testid='widget-group-add']").Click());
        await InputByLabel(editor.Find("[data-testid='widget-groups']"), "Group name").ChangeAsync(new() { Value = "Main" });
        values["Groups"].ShouldBe("Main"); // a name alone is a group without columns
        var columns = editor.FindComponents<MudSelect<string>>().Single().Instance;
        await editor.InvokeAsync(() => columns.SelectedValuesChanged.InvokeAsync(new HashSet<string> { "Price" }));
        await editor.InvokeAsync(() => columns.SelectedValuesChanged.InvokeAsync(new HashSet<string> { "Name", "Price" }));
        values["Groups"].ShouldBe("Main:Price,Name");

        // the selects render again after their own awaits: find and click in one turn of the renderer, never on a tree that changed in between
        await editor.InvokeAsync(() => editor.Find("[data-testid='widget-group-add']").Click());
        editor.FindAll("[data-testid='widget-group-remove']").Count.ShouldBe(2);
        await editor.InvokeAsync(() => editor.FindAll("[data-testid='widget-group-remove']")[0].Click());
        values["Groups"].ShouldBeNull(); // the blank row is left
        editor.FindAll("[data-testid='widget-group-remove']").Count.ShouldBe(1);

        await editor.InvokeAsync(() => columns.SelectedValuesChanged.InvokeAsync(new HashSet<string> { "Id" }));
    }

    // a set change drops only the columns the new set does not know; the groups stay
    [Fact]
    public async Task A_set_change_drops_only_the_columns_the_new_set_does_not_know()
    {
        IReadOnlyDictionary<string, object?> values = new Dictionary<string, object?>();
        var editor = Render<WidgetPropertyEditor>(p => p.Add(e => e.Widget, Record).Add(e => e.Sets, Readable)
            .Add(e => e.Values, new Dictionary<string, object?> { ["Set"] = "Products", ["Groups"] = @"Main:Name,Old,Id;Second:Price" }).Add(e => e.ValuesChanged, v => values = v));

        editor.FindAll("[data-testid='widget-group-remove']").Count.ShouldBe(2);
        editor.FindComponent<WidgetGroupsBuilder>().Instance.Offered.ShouldBe(["Id", "Name", "Price", "Old"]); // Old stays offered

        await editor.InvokeAsync(() => editor.FindComponents<MudExSelect<string>>().Single().Instance.ValueChanged.InvokeAsync("Orders"));

        values["Groups"].ShouldBe("Main:Id;Second");
        editor.WaitForAssertion(() => editor.FindAll("[data-testid='widget-group-remove']").Count.ShouldBe(2));
        WidgetFormats.ColumnsOf(WidgetFormats.ODataGroups + "set").ShouldBe("set");
    }

    // no set chosen yet: the groups parameter still gets its builder, disabled, with nothing to pick from
    [Fact]
    public void Without_a_set_the_groups_builder_is_there_but_disabled()
    {
        var editor = Render<WidgetPropertyEditor>(p => p.Add(e => e.Widget, Record).Add(e => e.Sets, Readable));

        var builder = editor.FindComponent<WidgetGroupsBuilder>().Instance;
        (builder.Disabled, builder.Offered.Count).ShouldBe((true, 0));
    }

    // half-filled rows (no name, no columns) stay while the value is what the builder wrote itself
    [Fact]
    public async Task Half_filled_group_rows_survive_a_reset_to_the_value_the_builder_wrote()
    {
        var builder = Render<WidgetGroupsBuilder>(p => p.Add(b => b.Offered, ["Id", "Name"]).Add(b => b.Value, "Main:Id"));
        builder.Find("[data-testid='widget-group-add']").Click();
        builder.FindAll("[data-testid='widget-group-remove']").Count.ShouldBe(2); // the new row has neither name nor columns

        builder.Render(p => p.Add(b => b.Value, "Main:Id")); // the editor hands the same value back

        builder.FindAll("[data-testid='widget-group-remove']").Count.ShouldBe(2);
        builder.Render(p => p.Add(b => b.Value, "Other:Name")); // another value replaces the rows
        builder.FindAll("[data-testid='widget-group-remove']").Count.ShouldBe(1);
    }

    private static readonly WidgetDto Switch = new("cw-language-switch", "Language switch", null, null, "Anonymous", "None",
        [Parameter("Languages", "languages", "string") with { Format = WidgetFormats.Languages }], [], []);

    // the languages switched on in the app, by their own names, in picked order; one switched off since stays chosen; without languages it is typed
    [Fact]
    public async Task Languages_are_picked_from_those_switched_on()
    {
        Localization.GetLanguagesAsync(Arg.Any<bool>(), Arg.Any<CancellationToken>())
            .Returns([new Contracts.Localization.LanguageDto(null, "en", "English", true, true), new Contracts.Localization.LanguageDto(null, "de", "Deutsch", true, false)]);
        await Services.GetRequiredService<Localization.CoworkeeLocalizer>().InitializeAsync(null);
        IReadOnlyDictionary<string, object?> values = new Dictionary<string, object?>();
        var editor = Render<WidgetPropertyEditor>(p => p.Add(e => e.Widget, Switch).Add(e => e.Values, new Dictionary<string, object?> { ["Languages"] = "fr" })
            .Add(e => e.ValuesChanged, v => values = v));
        var picker = editor.FindComponents<MudExSelect<string>>().Single().Instance;

        picker.MultiSelection.ShouldBeTrue();
        picker.ItemCollection.ShouldBe(["en", "de", "fr"]);
        picker.ToStringFunc!("de").ShouldBe("Deutsch");
        await editor.InvokeAsync(() => picker.SelectedValuesChanged.InvokeAsync(new HashSet<string> { "de" }));
        await editor.InvokeAsync(() => picker.SelectedValuesChanged.InvokeAsync(new HashSet<string> { "en", "de" }));
        values["Languages"].ShouldBe("de,en");
        WidgetSnippet.Tag(Switch, values).ShouldBe("""<cw-language-switch languages="de,en"></cw-language-switch>""");
    }

    [Fact]
    public void Without_the_apps_languages_they_are_typed() =>
        Render<WidgetPropertyEditor>(p => p.Add(e => e.Widget, Switch)).FindComponents<MudExSelect<string>>().ShouldBeEmpty();

    // an empty set attribute ("") is no set like none: typing the filter keeps the form (a rebuild would take the focus)
    [Fact]
    public async Task Typing_elsewhere_with_an_empty_set_rebuilds_nothing()
    {
        IReadOnlyDictionary<string, object?> values = new Dictionary<string, object?>();
        var editor = Render<WidgetPropertyEditor>(p => p.Add(e => e.Widget, Table).Add(e => e.Sets, Readable)
            .Add(e => e.Values, new Dictionary<string, object?> { ["Set"] = "", ["Columns"] = "" }).Add(e => e.ValuesChanged, v => values = v));
        var form = editor.FindComponent<MudExObjectEdit<object>>().Instance;

        await InputByLabel(editor.Find("div"), "Filter").ChangeAsync(new() { Value = "Price gt 5" });

        editor.WaitForAssertion(() => values["Filter"].ShouldBe("Price gt 5"));
        editor.FindComponent<MudExObjectEdit<object>>().Instance.ShouldBeSameAs(form);
    }

    [Fact]
    public void A_value_no_longer_offered_stays_chosen_and_without_sets_both_are_typed()
    {
        var values = new Dictionary<string, object?> { ["Set"] = "Gone", ["Columns"] = "Name,Old" };
        var editor = Render<WidgetPropertyEditor>(p => p.Add(e => e.Widget, Table).Add(e => e.Sets, Readable).Add(e => e.Values, values));

        editor.FindComponents<MudExSelect<string>>().Single(s => !s.Instance.MultiSelection).Instance.ItemCollection.ShouldBe(["Gone", "Orders", "Products"]);
        editor.FindComponents<MudExSelect<string>>().Single(s => s.Instance.MultiSelection).Instance.ItemCollection.ShouldBe(["Name", "Old"]);

        Render<WidgetPropertyEditor>(p => p.Add(e => e.Widget, Table)).FindComponents<MudExSelect<string>>().ShouldBeEmpty();

        WidgetPropertyEditor.Ordered("Name,Price", ["Price", "Id", "Name"]).ShouldBe("Name,Price,Id");
        WidgetPropertyEditor.Ordered("Name,Price", ["Price"]).ShouldBe("Price");
        WidgetPropertyEditor.Ordered("Name", []).ShouldBeNull();
        WidgetPropertyEditor.Ordered(null, null).ShouldBeNull();
    }

    // as me: the backend serves the frame on this origin and the widget calls the API through it with the cookie (no token, no key); external: the
    // widgets' origin as a foreign site, also as a link
    [Fact]
    public async Task The_preview_runs_as_me_or_as_a_foreign_site()
    {
        _authorization.SetAuthorized("Ada");
        var key = new ApiKeyDto(Guid.NewGuid(), Guid.NewGuid(), "Shop", null, "pk_abc", ["Products.View"], DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddDays(30),
            null, null, null, ApiKeyKind.Publishable, ["https://shop.example.com"], null, "pk_abc123");
        _keys.GetMineAsync(Arg.Any<CancellationToken>()).Returns([key]);
        var page = Render<WebComponent>(p => p.Add(c => c.Tag, "cw-test"));
        page.WaitForAssertion(() => page.Find("iframe[data-testid='widget-preview']").GetAttribute("src")!.ShouldStartWith("http://localhost/bff/widgets/frame?tag=cw-test"));
        await page.InvokeAsync(() => page.FindComponents<MudSelect<Guid?>>().Single().Instance.ValueChanged.InvokeAsync(key.Id));
        page.WaitForAssertion(() => page.Find("[data-testid='wc-open-external']").GetAttribute("href")!.ShouldContain("key=pk_abc123"));
        page.Find("iframe").GetAttribute("src")!.ShouldNotContain("key="); // as me, never with a key
        page.Find("[data-testid='wc-mode-hint']").TextContent.ShouldContain("runs with your sign-in");
        var external = page.Find("[data-testid='wc-open-external']");
        external.GetAttribute("target").ShouldBe("_blank");
        external.GetAttribute("href")!.ShouldStartWith($"{BaseUrl}/frame?tag=cw-test");

        await page.InvokeAsync(() => page.FindComponent<MudToggleGroup<bool>>().Instance.ValueChanged.InvokeAsync(false));

        page.WaitForAssertion(() => page.Find("iframe[data-testid='widget-preview']").GetAttribute("src")!.ShouldStartWith($"{BaseUrl}/frame?"), TimeSpan.FromSeconds(5));
        page.Find("[data-testid='wc-mode-hint']").TextContent.ShouldContain("without your sign-in");
        page.Find("[data-testid='wc-open-external']").GetAttribute("href").ShouldBe(page.Find("iframe").GetAttribute("src"));
    }

    [Fact]
    public void Signed_out_the_preview_is_external_without_a_mode_switch()
    {
        var page = Render<WebComponent>(p => p.Add(c => c.Tag, "cw-test"));

        page.WaitForAssertion(() => page.Find("iframe[data-testid='widget-preview']").GetAttribute("src")!.ShouldStartWith($"{BaseUrl}/frame?"));
        page.FindAll("[data-testid='wc-mode']").ShouldBeEmpty();
        page.Find("[data-testid='wc-mode-hint']").TextContent.ShouldContain("without your sign-in");
    }

    [Fact]
    public void An_unknown_tag_is_not_found()
    {
        var page = Render<WebComponent>(p => p.Add(c => c.Tag, "cw-nope"));

        page.WaitForAssertion(() => page.Find("[data-testid='not-found']"));
    }

    private static WidgetParameterDto Parameter(string name, string attribute, string type, object? @default = null) =>
        new(name, attribute, type, @default is null, null, @default is null ? null : JsonSerializer.SerializeToElement(@default), null);

    private sealed record Point([property: JsonPropertyName("x")] int X);
}
