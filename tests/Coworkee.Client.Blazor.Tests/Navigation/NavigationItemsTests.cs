using Coworkee.Client.Blazor.Navigation;
using Coworkee.Client.Blazor.Security;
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

    [Fact]
    public void Empty_setting_matches_todays_tree()
    {
        var (sections, entries) = Arrange();

        // the order NavigationEntry.Build gives these items today
        Keys(entries).ShouldBe(["/dash", "/reports", "/admin/roles", "/admin/users", "/admin/jobs", "/admin/lang"]);
        entries.Select(e => e.Section).ShouldBe([null, null, Id, Id, Sys, "Administration/Localization"]);
        entries.Select(e => e.Title).ShouldBe(["Dashboard", "Reports", "Roles", "Users", "Jobs", "Languages"]);
        entries.ShouldAllBe(e => !e.Hidden && e.Rule == null && e.Target == null && !e.NewTab);
        sections.Select(s => s.Path).ShouldBe(["Administration", Id, Sys, "Administration/Localization"]);
        sections.Select(s => s.Title).ShouldBe(["Administration", "Identity", "System", "Localization"]);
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
            new NavItemSetting(Section: Id + "/Deep", Icon: "deep"),
            new NavItemSetting("/admin/roles", Id + "/Deep"));

        sections.Select(s => s.Path).ShouldBe(["Administration", Sys, "Administration/Localization", Id, Id + "/Deep"]);
        sections[1].ShouldBe(new NavSection(Sys, "Machine", "sys-icon"));
        sections[4].ShouldBe(new NavSection(Id + "/Deep", "Deep", "deep"));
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
            new NavItemSetting("link:1", "Insights", "Help", "ic", Href: "https://example.com", NewTab: true),
            new NavItemSetting("report:abc", "Insights", "Volumes", Target: "report:abc"));

        var link = entries.Single(e => e.Key == "link:1");
        (link.Title, link.Href, link.NewTab, link.Section, link.Icon, link.Contributed).ShouldBe(("Help", "https://example.com", true, "Insights", "ic", null));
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
        var rows = new[] { new NavItemSetting("/dash", "S", Match: PermissionMatch.All, Permissions: ["P"]) };
        NavigationItems.Serialize(NavigationItems.Parse(NavigationItems.Serialize(rows))).ShouldBe(NavigationItems.Serialize(rows));
    }
}
