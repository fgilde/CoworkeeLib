using Coworkee.Client.Blazor.Navigation;
using Coworkee.Client.Blazor.Security;
using Coworkee.Contracts.Settings;
using Shouldly;

namespace Coworkee.Client.Blazor.Tests;

public sealed class NavigationItemsTests
{
    private const string Id = NavigationGroups.Identity;
    private const string Sys = NavigationGroups.System;

    private static readonly CoworkeeNavItem[] Sample =
    [
        new("Reports", "/reports", "r", Order: 20),
        new("Dashboard", "/dash", "d", Order: 10),
        new("Users", "/admin/users", "u", Group: Id, Order: 2),
        new("Roles", "/admin/roles", "ro", Group: Id, Order: 1),
        new("Languages", "/admin/lang", "l", Group: "Administration/Localization"),
        new("Jobs", "/admin/jobs", "j", Group: Sys),
    ];

    private static (IReadOnlyList<NavSection> Sections, IReadOnlyList<NavEntry> Entries) Arrange(params NavItemSetting[] rows) =>
        NavigationItems.Arrange(Sample, new NavigationMenuOptions(), rows);

    private static string[] Keys(IEnumerable<NavEntry> entries) => entries.Select(e => e.Key).ToArray();

    // a row stored under a link's former address carries its unknown properties to the current one, and an unknown row after it keeps its place
    [Fact]
    public void Carry_follows_the_former_address_of_a_link()
    {
        CoworkeeNavItem[] contributed = [new("Reports", "/reports", "r", FormerHrefs: ["/old-reports"]), new("Dashboard", "/dash", "d")];
        var stored = NavigationItems.Parse("""
            [{"key":"/dash"},
             {"key":"/old-reports","later":true},
             {"key":"/crm/leads","badge":"new"}]
            """);

        var carried = NavigationItems.Carry(contributed, stored, [new NavItemSetting("/dash"), new NavItemSetting("/reports")]);

        carried.Select(r => r.Key).ShouldBe(["/dash", "/reports", "/crm/leads"]);
        carried[1].Extra!["later"].GetBoolean().ShouldBeTrue();
        carried[2].Extra!["badge"].GetString().ShouldBe("new");
    }

    [Fact]
    public void Empty_setting_matches_todays_tree()
    {
        var (sections, entries) = Arrange();

        // the order NavigationEntry.Build gives these items today
        Keys(entries).ShouldBe(["/dash", "/reports", "/admin/roles", "/admin/users", "/admin/jobs", "/admin/lang"]);
        entries.Select(e => e.Section).ShouldBe([null, null, Id, Id, Sys, "Administration/Localization"]);
        entries.Select(e => e.Title).ShouldBe(["Dashboard", "Reports", "Roles", "Users", "Jobs", "Languages"]);
        entries.ShouldAllBe(e => !e.Hidden && e.Rule == null && e.Target == null && e.OpenMode == NavOpenMode.Default);
        sections.Select(s => s.Path).ShouldBe(["Administration", Id, Sys, "Administration/Localization"]);
        sections.Select(s => s.Title).ShouldBe(["Administration", "Identity", "System", "Localization"]);
    }

    [Fact]
    public void A_code_section_whose_links_all_moved_away_does_not_come_back()
    {
        // jobs moved to the top level, the system section has no row: deleted in the editor
        var (sections, _) = Arrange(new NavItemSetting("/admin/jobs"));

        sections.Select(s => s.Path).ShouldBe(["Administration", Id, "Administration/Localization"]);
    }

    [Fact]
    public void A_code_section_nested_elsewhere_lives_only_at_its_new_path()
    {
        var (sections, entries) = Arrange(
            new NavItemSetting(Section: Sys),
            new NavItemSetting(Section: Sys + "/Identity"),
            new NavItemSetting("/admin/roles", Sys + "/Identity"),
            new NavItemSetting("/admin/users", Sys + "/Identity"));

        sections.Select(s => s.Path).ShouldNotContain(Id);
        sections.Select(s => s.Path).ShouldContain(Sys + "/Identity");
        entries.Where(e => e.Key.StartsWith("/admin/r") || e.Key.StartsWith("/admin/u")).ShouldAllBe(e => e.Section == Sys + "/Identity");
    }

    [Fact]
    public void Configured_rows_keep_their_order()
    {
        var (_, entries) = Arrange(new NavItemSetting("/admin/jobs", Sys), new NavItemSetting("/reports"), new NavItemSetting("/dash"));

        Keys(entries).Take(2).ShouldBe(["/reports", "/dash"]);
    }

    [Fact]
    public void Unnamed_links_follow_their_default_neighbour()
    {
        var (_, entries) = Arrange(new NavItemSetting("/admin/users", Id), new NavItemSetting("/admin/roles", Id));

        // roles and users are named (users first); the rest keep their place after the neighbour before them
        Keys(entries).ShouldBe(["/dash", "/reports", "/admin/users", "/admin/roles", "/admin/jobs", "/admin/lang"]);
    }

    [Fact]
    public void Rows_of_gone_links_are_ignored()
    {
        var (_, entries) = Arrange(new NavItemSetting("/gone"), new NavItemSetting("/dash"));

        Keys(entries).ShouldNotContain("/gone");
        entries.Count.ShouldBe(Sample.Length);
    }

    [Fact]
    public void Section_rows_set_order_icon_title_and_nesting()
    {
        var (sections, entries) = Arrange(
            new NavItemSetting(Section: Sys, Icon: "sys-icon", Title: "Machine"),
            new NavItemSetting(Section: Id),
            new NavItemSetting(Section: Id + "/Deep", Icon: "deep-icon"),
            new NavItemSetting("/admin/roles", Id + "/Deep"));

        sections.Select(s => s.Path).ShouldBe(["Administration", Sys, "Administration/Localization", Id, Id + "/Deep"]);
        sections[1].ShouldBe(new NavSection(Sys, "Machine", "sys-icon"));
        sections[4].ShouldBe(new NavSection(Id + "/Deep", "Deep", "deep-icon"));
        entries.Single(e => e.Key == "/admin/roles").Section.ShouldBe(Id + "/Deep");
    }

    [Fact]
    public void Hidden_rows_are_kept_but_marked()
    {
        var (_, entries) = Arrange(new NavItemSetting("/dash", Hidden: true, Permissions: ["P"], Match: PermissionMatch.All));

        var dash = entries.Single(e => e.Key == "/dash");
        dash.Hidden.ShouldBeTrue();
        dash.Rule!.Permissions.ShouldBe(["P"]);
        dash.Rule.Match.ShouldBe(PermissionMatch.All);

        // hidden in code: never an entry
        NavigationItems.Arrange(Sample, new NavigationMenuOptions().Hide("/dash"), [new NavItemSetting("/dash")]).Entries.ShouldNotContain(e => e.Key == "/dash");
    }

    [Fact]
    public void Own_link_and_target_rows_become_entries()
    {
        var (sections, entries) = Arrange(
            new NavItemSetting("link:1", "Insights", "Help", "fa-solid fa-link", Href: "https://example.com", OpenMode: NavOpenMode.Standalone),
            new NavItemSetting("report:abc", "Insights", "Volumes", Target: "report:abc"));

        var link = entries.Single(e => e.Key == "link:1");
        (link.Title, link.Href, link.OpenMode, link.Section, link.Icon, link.Contributed).ShouldBe(("Help", "https://example.com", NavOpenMode.Standalone, "Insights", "fa-solid fa-link", null));
        var report = entries.Single(e => e.Key == "report:abc");
        (report.Target, report.Href, report.Title).ShouldBe(("report:abc", null, "Volumes"));
        sections.Select(s => s.Path).ShouldContain("Insights");
        NavigationItems.NewLinkKey(["link:1", "link:3"]).ShouldBe("link:2");
    }

    [Fact]
    public void Malformed_json_is_empty()
    {
        NavigationItems.Parse("{nope").ShouldBeEmpty();
        NavigationItems.Parse(null).ShouldBeEmpty();
    }

    [Fact]
    public void Rows_round_trip()
    {
        var rows = new[] { new NavItemSetting("/dash", "S", Match: PermissionMatch.All, Permissions: ["P"]) };
        NavigationItems.Serialize(NavigationItems.Parse(NavigationItems.Serialize(rows))).ShouldBe(NavigationItems.Serialize(rows));
    }

    [Fact]
    public void The_stored_json_shape_is_read()
    {
        var rows = NavigationItems.Parse("""[{"key":"/dash","hidden":true},{"section":"Insights","icon":"x"},{"key":"/a","match":"All","permissions":["P"]}]""");

        rows.Count.ShouldBe(3);
        (rows[0].Key, rows[0].Hidden).ShouldBe(("/dash", true));
        (rows[1].Key, rows[1].Section, rows[1].Icon).ShouldBe((null, "Insights", "x"));
        rows[2].Match.ShouldBe(PermissionMatch.All);
        rows[2].Permissions.ShouldBe(["P"]);
    }

    [Fact]
    public void Two_contributed_links_on_one_address_are_one_entry()
    {
        CoworkeeNavItem[] items = [new("A", "/x", "i"), new("B", "/X", "i")];

        var (_, entries) = NavigationItems.Arrange(items, new NavigationMenuOptions(), []);

        entries.ShouldHaveSingleItem().Title.ShouldBe("A");
    }

    [Fact]
    public void Rows_of_gone_absolute_addresses_are_ignored()
    {
        var (_, entries) = Arrange(new NavItemSetting("https://example.com/x"), new NavItemSetting("mailto:a@b.c"));

        entries.Count.ShouldBe(Sample.Length);
    }

    [Fact]
    public void A_link_row_without_section_is_top_level()
    {
        var (_, entries) = Arrange(new NavItemSetting("/admin/roles"));

        entries.Single(e => e.Key == "/admin/roles").Section.ShouldBeNull();
    }

    [Fact]
    public void Code_placements_and_icons_are_the_defaults()
    {
        var options = new NavigationMenuOptions().Place("/dash", "Zeta", "Start", 1).OrderGroup("Zeta", -1).IconForGroup("Zeta", "zeta-icon");

        var (sections, entries) = NavigationItems.Arrange(Sample, options, []);

        sections[0].ShouldBe(new NavSection("Zeta", "Zeta", "zeta-icon"));
        entries.Single(e => e.Key == "/dash").ShouldSatisfyAllConditions(e => e.Title.ShouldBe("Start"), e => e.Section.ShouldBe("Zeta"), e => e.Icon.ShouldBe("d"));
        sections.Select(s => s.Path).ShouldBe(["Zeta", "Administration", Id, Sys, "Administration/Localization"]);
    }

    [Fact]
    public void Empty_path_segments_are_skipped()
    {
        var (sections, entries) = Arrange(new NavItemSetting("/dash", "/Insights//Sub/"));

        entries.Single(e => e.Key == "/dash").Section.ShouldBe("Insights/Sub");
        sections.Select(s => s.Path).ShouldContain("Insights");
    }

    [Fact]
    public void Own_links_without_a_safe_address_are_never_entries()
    {
        var (_, entries) = Arrange(
            new NavItemSetting("link:1", Title: "Script", Href: "javascript:alert(1)"),
            new NavItemSetting("link:2", Title: "Other host", Href: "//evil.test"),
            new NavItemSetting("link:3", Title: "None"),
            new NavItemSetting("link:4", Title: "Data", Href: "data:text/html,x"),
            new NavItemSetting("link:5", Title: "Fine", Href: "/docs"));

        Keys(entries).Where(k => k.StartsWith("link:")).ShouldBe(["link:5"]);
    }

    [Fact]
    public void Icons_of_the_setting_that_are_not_plain_shapes_fall_back()
    {
        const string bad = """<path d="M0 0" onclick="alert(1)"/>""";
        var (sections, entries) = Arrange(
            new NavItemSetting(Section: "Insights", Icon: bad),
            new NavItemSetting("/dash", Icon: bad),
            new NavItemSetting("link:1", Icon: bad, Href: "/docs"),
            new NavItemSetting("/reports", Icon: MudBlazor.Icons.Material.Outlined.Link));

        sections.Single(s => s.Path == "Insights").Icon.ShouldBe(new NavigationMenuOptions().GroupIcon("Insights"));
        entries.Single(e => e.Key == "/dash").Icon.ShouldBe("d");
        entries.Single(e => e.Key == "link:1").Icon.ShouldBe(MudBlazor.Icons.Material.Outlined.Link);
        entries.Single(e => e.Key == "/reports").Icon.ShouldBe(MudBlazor.Icons.Material.Outlined.Link);
    }

    [Fact]
    public void Header_link_icons_that_are_not_plain_shapes_fall_back()
    {
        var link = new HeaderLink("Help", """<script>alert(1)</script>""", "/help");

        var arranged = HeaderItems.Arrange(HeaderItems.BuiltIn, [new HeaderItemSetting("link:1", HeaderPlacement.Bar, Link: link)]);

        var item = arranged.Single(a => a.Item.Id == "link:1").Item;
        item.Icon.ShouldBe(MudBlazor.Icons.Material.Outlined.Link);
        item.Link!.Icon.ShouldBe(MudBlazor.Icons.Material.Outlined.Link);
    }

    [Fact]
    public void A_row_saved_under_a_former_address_still_arranges_the_moved_link_and_saves_under_the_new_one()
    {
        CoworkeeNavItem[] items = [.. Sample, new("API", "/api-docs", "a", ForceLoad: true, FormerHrefs: ["/swagger"])];

        var (_, entries) = NavigationItems.Arrange(items, new NavigationMenuOptions(),
            [new NavItemSetting("/swagger", Sys, "Developer API", Hidden: true, Permissions: ["P"], OpenMode: NavOpenMode.Standalone)]);

        var api = entries.Single(e => e.Contributed?.Href == "/api-docs");
        api.Key.ShouldBe("/api-docs");
        (api.Title, api.Section, api.Hidden, api.OpenMode).ShouldBe(("Developer API", Sys, true, NavOpenMode.Standalone));
        api.Rule!.Permissions.ShouldBe(["P"]);
        entries.Count(e => e.Contributed?.Href == "/api-docs").ShouldBe(1);
    }

    [Fact]
    public void A_link_hidden_or_placed_in_code_under_its_former_address_stays_hidden_or_placed()
    {
        var api = new CoworkeeNavItem("API", "/api-docs", "a", FormerHrefs: ["/swagger"]);

        new NavigationMenuOptions().Hide("/swagger").IsHidden(api).ShouldBeTrue();
        new NavigationMenuOptions().IsHidden(api).ShouldBeFalse();
        new NavigationMenuOptions().Place("/swagger", Sys, "Docs").Arrange(api).ShouldBe(api with { Group = Sys, Title = "Docs" });
        NavigationItems.Arrange([.. Sample, api], new NavigationMenuOptions().Hide("/swagger"), []).Entries.ShouldNotContain(e => e.Key == "/api-docs");
    }

    [Fact]
    public void A_saved_new_tab_reads_as_standalone_and_is_written_as_the_open_mode_only()
    {
        var rows = NavigationItems.Parse("""[{"key":"link:1","title":"Help","href":"https://example.com","newTab":true},{"key":"/dash","newTab":true,"openMode":"InLayout"}]""");

        rows[0].OpenMode.ShouldBe(NavOpenMode.Standalone);
        // an open mode saved next to it wins
        rows[1].OpenMode.ShouldBe(NavOpenMode.InLayout);
        var json = NavigationItems.Serialize(rows);
        json.ShouldNotContain("newTab");
        json.ShouldContain("\"openMode\":\"Standalone\"");
        NavigationItems.Serialize([new NavItemSetting("/dash")]).ShouldNotContain("openMode");
    }

    [Fact]
    public void Default_open_mode_follows_the_target()
    {
        CoworkeeNavItem[] items =
        [
            .. Sample, new("API", "/api", "a", ForceLoad: true), new("Ref", "/ref", "r", ForceLoad: true, OpenMode: NavOpenMode.Standalone),
            new("Status", "https://status.example.com", "s"), new("Board", "https://board.example.com", "b", OpenMode: NavOpenMode.InLayout),
        ];
        var (_, entries) = NavigationItems.Arrange(items, new NavigationMenuOptions(),
        [
            new NavItemSetting("link:1", Title: "Site", Href: "https://example.com"),
            new NavItemSetting("link:2", Title: "Docs", Href: "/docs"),
            new NavItemSetting("page:1", Title: "Page", Target: "page:1"),
            new NavItemSetting("/dash", OpenMode: NavOpenMode.Standalone),
        ]);
        NavOpenMode Opens(string key, NavOpenMode target = NavOpenMode.InLayout) => NavigationItems.Opens(entries.Single(e => e.Key == key), target);

        // app pages and contributed links without a choice in the layout, a declared default as declared
        Opens("/reports").ShouldBe(NavOpenMode.InLayout);
        Opens("/api").ShouldBe(NavOpenMode.InLayout);
        Opens("/ref").ShouldBe(NavOpenMode.Standalone);
        // a contributed link to another site like an own one: in a new tab, unless its code says otherwise
        Opens("https://status.example.com").ShouldBe(NavOpenMode.Standalone);
        Opens("https://board.example.com").ShouldBe(NavOpenMode.InLayout);
        // own links: another site in a new tab, a page of the app in the layout
        Opens("link:1").ShouldBe(NavOpenMode.Standalone);
        Opens("link:2").ShouldBe(NavOpenMode.InLayout);
        // a target as its provider says
        Opens("page:1").ShouldBe(NavOpenMode.InLayout);
        Opens("page:1", NavOpenMode.Standalone).ShouldBe(NavOpenMode.Standalone);
        // the administrator's choice wins
        Opens("/dash").ShouldBe(NavOpenMode.Standalone);
    }

    [Theory]
    [InlineData("/admin/users", false, "/admin/users?embed=1")]
    [InlineData("/developer?tab=sdks#top", false, "/developer?tab=sdks&embed=1#top")]
    [InlineData("/x?embed=0&a=1", false, "/x?a=1&embed=1")]
    [InlineData("/api-docs?reference", true, "/api-docs?reference")]
    [InlineData("https://example.com/a", false, "https://example.com/a")]
    public void A_new_tab_opens_a_page_of_the_app_without_layout_and_others_as_they_are(string href, bool forceLoad, string expected) =>
        NavigationItems.StandaloneHref(href, forceLoad).ShouldBe(expected);

    [Fact]
    public void Only_server_pages_and_other_sites_in_the_layout_are_framed()
    {
        NavigationItems.InFrame(NavOpenMode.InLayout, "https://example.com", false).ShouldBeTrue();
        NavigationItems.InFrame(NavOpenMode.InLayout, "/api-docs?reference", true).ShouldBeTrue();
        NavigationItems.InFrame(NavOpenMode.InLayout, "/admin/users", false).ShouldBeFalse();
        NavigationItems.InFrame(NavOpenMode.Standalone, "https://example.com", false).ShouldBeFalse();
        NavigationItems.FrameHref("/api-docs?reference").ShouldBe("/view?entry=%2Fapi-docs%3Freference");
    }

    [Fact]
    public void Frame_sources_are_the_origins_of_own_links_to_other_sites_in_the_layout()
    {
        var json = NavigationItems.Serialize(
        [
            new NavItemSetting("link:1", Href: "https://grafana.example.com/d/1", OpenMode: NavOpenMode.InLayout),
            new NavItemSetting("link:2", Href: "https://grafana.example.com/d/2", OpenMode: NavOpenMode.InLayout),
            new NavItemSetting("link:3", Href: "https://other.example.com", OpenMode: NavOpenMode.Standalone),
            new NavItemSetting("link:4", Href: "https://default.example.com"),
            new NavItemSetting("link:5", Href: "/docs", OpenMode: NavOpenMode.InLayout),
            new NavItemSetting("/dash", OpenMode: NavOpenMode.InLayout),
            // a contributed link to another site the administrator set in the layout: its key is its address
            new NavItemSetting("https://status.example.com/page", OpenMode: NavOpenMode.InLayout),
            new NavItemSetting("report:7", Target: "report:7", OpenMode: NavOpenMode.InLayout),
        ]);
        var header = HeaderItems.Serialize(
        [
            new HeaderItemSetting("link:1", HeaderPlacement.Bar, Link: new HeaderLink("Wiki", "i", "https://wiki.example.com:8443/x", OpenMode: NavOpenMode.InLayout)),
            new HeaderItemSetting("link:2", HeaderPlacement.Bar, Link: new HeaderLink("Status", "i", "https://elsewhere.example.com")),
        ]);

        NavigationSettings.FrameSources(json).ShouldBe(["https://grafana.example.com", "https://status.example.com"]);
        NavigationSettings.FrameSources(json, header).ShouldBe(["https://grafana.example.com", "https://status.example.com", "https://wiki.example.com:8443"]);
        NavigationSettings.FrameSources(null, header).ShouldBe(["https://wiki.example.com:8443"]);
        NavigationSettings.FrameSources("not json").ShouldBeEmpty();
        NavigationSettings.FrameSources(null).ShouldBeEmpty();
    }

    // a source of the policy is scheme, ASCII host and port only: nothing of an address can end it or add a directive
    [Theory]
    [InlineData("https://x;sandbox;@evil.example.com/a", "https://evil.example.com")]
    [InlineData("https://user:pw@grafana.example.com:443/d?x=1#f", "https://grafana.example.com")]
    [InlineData("http://grafana.example.com:8080/", "http://grafana.example.com:8080")]
    [InlineData("https://bücher.example/", "https://xn--bcher-kva.example")]
    [InlineData("https://GRAFANA.example.com", "https://grafana.example.com")]
    [InlineData("javascript:alert(1)", null)]
    [InlineData("/docs", null)]
    [InlineData(null, null)]
    public void A_frame_source_is_the_bare_origin(string? address, string? expected) => NavigationSettings.Origin(address).ShouldBe(expected);
}
