using Bunit;
using Coworkee.Client.Blazor.Components;
using Coworkee.Client.Blazor.Navigation;
using Coworkee.Contracts.Realtime;
using Coworkee.Contracts.Settings;
using Microsoft.Extensions.DependencyInjection;
using MudBlazor;
using NSubstitute;

namespace Coworkee.Client.Blazor.Tests;

public sealed class NavMenuConfigTests : ClientTestBase
{
    private static readonly Guid Team = Guid.CreateVersion7();
    private readonly FakeProvider _reports = new();
    private Guid[] _lineage = [];

    public NavMenuConfigTests()
    {
        Services.AddSingleton<INavigationContributor>(new LayoutCustomizationTests.StaticNavigation(
            new CoworkeeNavItem("Roles", "/admin/roles", Icons.Material.Outlined.Shield, Group: "Admin"),
            new CoworkeeNavItem("Users", "/admin/users", Icons.Material.Outlined.Person, Group: "Admin"),
            new CoworkeeNavItem("Secret", "/admin/secret", Icons.Material.Outlined.Lock, Group: "Admin", Visible: _ => Task.FromResult(false)),
            new CoworkeeNavItem("Tenants", "/admin/tenants", Icons.Material.Outlined.Domain, Group: "Other")));
        Services.AddSingleton<INavigationTargetProvider>(_reports);
        Api.GetMyGroupLineageAsync(Arg.Any<CancellationToken>()).Returns(_ => _lineage);
        AddAuthorization().SetAuthorized("Ada");
    }

    private async Task<IRenderedComponent<CoworkeeNavMenu>> RenderMenuAsync(IEnumerable<NavItemSetting>? setting = null)
    {
        await SetSettingAsync(setting);
        var menu = Render<CoworkeeNavMenu>();
        menu.WaitForAssertion(() => menu.FindAll("[data-nav]").ShouldNotBeEmpty());
        return menu;
    }

    private async Task SetSettingAsync(IEnumerable<NavItemSetting>? setting)
    {
        Api.GetClientSettingsAsync(Arg.Any<CancellationToken>()).Returns(new Dictionary<string, string?>
        {
            [NavigationSettings.Items] = setting is null ? null : NavigationItems.Serialize(setting),
        });
        await Services.GetRequiredService<Theming.ThemeService>().LoadAsync();
    }

    private static string[] Links(IRenderedComponent<CoworkeeNavMenu> menu) => [.. menu.FindAll("[data-nav]").Select(e => e.GetAttribute("data-nav")!)];

    [Fact]
    public async Task Setting_reorders_and_renames_links()
    {
        var menu = await RenderMenuAsync([
            new("/admin/users", "Admin", "People"),
            new("/admin/roles", "Admin"),
        ]);

        Links(menu).Where(l => l.StartsWith("/admin/") && l != "/admin/tenants").ToArray().ShouldBe(["/admin/users", "/admin/roles"]);
        menu.Markup.ShouldContain("People");
    }

    [Fact]
    public async Task Hidden_and_not_visible_links_are_gone()
    {
        var menu = await RenderMenuAsync([
            new("/admin/roles", "Admin", Hidden: true),
            new("/admin/users", "Admin", Groups: [Team]),
        ]);

        Links(menu).ShouldNotContain("/admin/roles");
        Links(menu).ShouldNotContain("/admin/users");
        Links(menu).ShouldContain("/admin/tenants");
    }

    [Fact]
    public async Task Code_permission_still_applies_under_a_setting()
    {
        var menu = await RenderMenuAsync([new("/admin/secret", "Admin"), new("/admin/users", "Admin")]);

        Links(menu).ShouldNotContain("/admin/secret");
        Links(menu).ShouldContain("/admin/users");
    }

    [Fact]
    public async Task Empty_section_does_not_render()
    {
        var menu = await RenderMenuAsync([new("/admin/tenants", "Other", Hidden: true)]);

        menu.FindAll("[data-nav-group='Other']").ShouldBeEmpty();
        menu.FindAll("[data-nav-group='Admin']").ShouldNotBeEmpty();
    }

    [Fact]
    public async Task Report_entry_only_when_openable()
    {
        var id = Guid.CreateVersion7().ToString();
        _reports.Openable.Add(id);
        var menu = await RenderMenuAsync([new($"report:{id}", "Admin", "Sales", Target: $"report:{id}")]);

        Links(menu).ShouldContain($"/r/{id}");
        menu.Markup.ShouldContain("Sales");
    }

    [Fact]
    public async Task Missing_report_entry_is_dropped()
    {
        var gone = Guid.CreateVersion7().ToString();
        var menu = await RenderMenuAsync([
            new($"report:{gone}", "Admin", "Sales", Target: $"report:{gone}"),
            new("page:1", "Admin", "Landing", Target: "page:1"),
        ]);

        Links(menu).ShouldNotContain($"/r/{gone}");
        menu.Markup.ShouldNotContain("Sales");
        menu.Markup.ShouldNotContain("Landing");
    }

    [Fact]
    public async Task Rebuilds_on_setting_change_and_group_lineage_change()
    {
        var menu = await RenderMenuAsync([new("/admin/users", "Admin", Groups: [Team])]);
        Links(menu).ShouldNotContain("/admin/users");

        // the administrator drops the group rule
        await SetSettingAsync([new NavItemSetting("/admin/users", "Admin")]);
        menu.WaitForAssertion(() => Links(menu).ShouldContain("/admin/users"));

        // a rule again, then the user joins the group
        await SetSettingAsync([new NavItemSetting("/admin/users", "Admin", Groups: [Team])]);
        menu.WaitForAssertion(() => Links(menu).ShouldNotContain("/admin/users"));
        _lineage = [Team];
        Services.GetRequiredService<FakeRealtimeConnection>().Push(RealtimeTopics.TenantPermissions);
        menu.WaitForAssertion(() => Links(menu).ShouldContain("/admin/users"));
    }

    [Fact]
    public async Task Rebuilds_when_a_target_provider_changes()
    {
        var id = Guid.CreateVersion7().ToString();
        var menu = await RenderMenuAsync([new($"report:{id}", "Admin", "Sales", Target: $"report:{id}")]);
        Links(menu).ShouldNotContain($"/r/{id}");

        _reports.Openable.Add(id);
        _reports.Raise();

        menu.WaitForAssertion(() => Links(menu).ShouldContain($"/r/{id}"));
    }

    [Fact]
    public async Task A_failing_provider_only_loses_its_own_entries()
    {
        _reports.Fail = true;
        var id = Guid.CreateVersion7().ToString();
        var menu = await RenderMenuAsync([new($"report:{id}", "Admin", "Sales", Target: $"report:{id}")]);

        Links(menu).ShouldContain("/admin/users");
        Links(menu).ShouldNotContain($"/r/{id}");
    }

    [Fact]
    public async Task A_standalone_page_opens_in_a_new_tab_without_layout_and_shows_the_sign()
    {
        var menu = await RenderMenuAsync([new("/admin/users", "Admin", OpenMode: NavOpenMode.Standalone)]);
        var open = JSInterop.SetupVoid("open", "/admin/users?embed=1", "_blank", "noopener,noreferrer");

        menu.FindAll("[data-nav-new-tab]").ShouldHaveSingleItem();
        await menu.Find("[data-nav='/admin/users']").ClickAsync(new Microsoft.AspNetCore.Components.Web.MouseEventArgs());

        open.VerifyInvoke("open");
        Services.GetRequiredService<Microsoft.AspNetCore.Components.NavigationManager>().Uri.ShouldNotContain("/admin/users");
    }

    [Fact]
    public async Task A_link_saved_with_new_tab_still_opens_in_a_new_tab_and_another_site_as_it_is()
    {
        await SetSettingAsync(null);
        Api.GetClientSettingsAsync(Arg.Any<CancellationToken>()).Returns(new Dictionary<string, string?>
        {
            [NavigationSettings.Items] = """[{"key":"link:1","section":"Admin","title":"Status","href":"https://status.example.com","newTab":true}]""",
        });
        await Services.GetRequiredService<Theming.ThemeService>().LoadAsync();
        var menu = Render<CoworkeeNavMenu>();
        menu.WaitForAssertion(() => Links(menu).ShouldContain("https://status.example.com"));
        var open = JSInterop.SetupVoid("open", "https://status.example.com", "_blank", "noopener,noreferrer");

        await menu.Find("[data-nav='https://status.example.com']").ClickAsync(new Microsoft.AspNetCore.Components.Web.MouseEventArgs());

        open.VerifyInvoke("open");
    }

    [Fact]
    public async Task Another_site_in_the_layout_goes_to_the_frame_page_by_its_key_and_is_selected_there()
    {
        var menu = await RenderMenuAsync([new("link:1", "Admin", "Grafana", Href: "https://grafana.example.com", OpenMode: NavOpenMode.InLayout), new("link:2", "Admin", "Docs", Href: "/docs")]);

        Links(menu).ShouldContain("/view?entry=link%3A1");
        Links(menu).ShouldContain("/docs");
        menu.FindAll("[data-nav-new-tab]").ShouldBeEmpty();
        var nav = Services.GetRequiredService<Microsoft.AspNetCore.Components.NavigationManager>();

        await menu.Find("[data-nav='/view?entry=link%3A1']").ClickAsync(new Microsoft.AspNetCore.Components.Web.MouseEventArgs());

        nav.Uri.ShouldEndWith("/view?entry=link%3A1");
        // on the frame page the entry is the current one (by its query), not the first entry on /view
        var mini = Render<CoworkeeNavMenu>(p => p.Add(m => m.Mini, true));
        mini.WaitForAssertion(() => mini.Find("button[data-nav='/view?entry=link%3A1']").ClassList.ShouldContain("mud-primary-text"));
        mini.Find("button[data-nav='/docs']").ClassList.ShouldNotContain("mud-primary-text");
    }

    [Theory]
    [InlineData(null, "https://grafana.example.com")]
    [InlineData("/frame", "/frame?entry=link%3A1")]
    public async Task The_frame_link_follows_the_address_of_the_frame_page_and_without_it_the_entry_opens_as_it_is(string? href, string expected)
    {
        var options = new CoworkeeClientOptions();
        if (href is null)
        {
            options.Pages.Disable("view");
        }
        else
        {
            options.Pages.Replace("view", href);
        }

        Services.AddSingleton(new CoworkeePages(LibraryPages.All, options));

        var menu = await RenderMenuAsync([new("link:1", "Admin", "Grafana", Href: "https://grafana.example.com", OpenMode: NavOpenMode.InLayout)]);

        Links(menu).ShouldContain(expected);
    }

    [Fact]
    public async Task A_target_opens_as_its_provider_says_and_follows_it()
    {
        var id = Guid.CreateVersion7().ToString();
        _reports.Openable.Add(id);
        _reports.Standalone.Add(id);
        var menu = await RenderMenuAsync([new($"report:{id}", "Admin", "Sales", Target: $"report:{id}")]);
        menu.FindAll("[data-nav-new-tab]").ShouldHaveSingleItem();

        // the target's own setting changes (a page gets the layout back)
        _reports.Standalone.Clear();
        _reports.Raise();

        menu.WaitForAssertion(() => menu.FindAll("[data-nav-new-tab]").ShouldBeEmpty());
    }

    [Fact]
    public async Task The_mini_menu_shows_the_new_tab_sign_too()
    {
        await SetSettingAsync([new NavItemSetting("/admin/users", "Admin", OpenMode: NavOpenMode.Standalone)]);
        var menu = Render<CoworkeeNavMenu>(p => p.Add(m => m.Mini, true));

        menu.WaitForAssertion(() => menu.FindAll("[data-nav-new-tab]").ShouldNotBeEmpty());
    }

    [Fact]
    public async Task A_hand_edited_script_address_is_never_rendered()
    {
        var menu = await RenderMenuAsync([new("link:1", "Admin", "Bad", Href: "javascript:alert(1)"), new("link:2", "Admin", "Docs", Href: "/docs")]);

        Links(menu).ShouldContain("/docs");
        // case-sensitive: Shouldly ignores case by default, and "Bad" is part of the markup of badges (mud-badge)
        menu.Markup.ShouldNotContain("javascript:", Case.Sensitive);
        menu.FindAll("a").Select(a => a.TextContent.Trim()).ShouldNotContain("Bad");
    }

    [Fact]
    public async Task A_slower_older_build_does_not_overwrite_a_newer_one()
    {
        var id = Guid.CreateVersion7().ToString();
        var first = new TaskCompletionSource();
        _reports.Gate = first.Task;
        await SetSettingAsync([new($"report:{id}", "Admin", "Sales", Target: $"report:{id}")]);
        var menu = Render<CoworkeeNavMenu>();

        // the first build waits for the provider; meanwhile the report is shared and a newer build shows it
        _reports.Openable.Add(id);
        _reports.Raise();
        menu.WaitForAssertion(() => Links(menu).ShouldContain($"/r/{id}"));

        first.SetResult();
        await Task.Delay(300, Xunit.TestContext.Current.CancellationToken);
        menu.WaitForAssertion(() => Links(menu).ShouldContain($"/r/{id}"));
    }

    private sealed class FakeProvider : INavigationTargetProvider
    {
        /// <summary>The next answer is taken at once but given only when this completes.</summary>
        public Task? Gate { get; set; }
        public HashSet<string> Openable { get; } = [];
        public HashSet<string> Standalone { get; } = [];
        public NavOpenMode OpenMode(string id) => Standalone.Contains(id) ? NavOpenMode.Standalone : NavOpenMode.InLayout;
        public bool Fail { get; set; }
        public string Kind => "report";
        public string Label => "Report";
        public string Icon => Icons.Material.Outlined.Assessment;
        public event Action? Changed;
        public void Raise() => Changed?.Invoke();
        public Task<IReadOnlyList<NavigationTarget>> PickableAsync(CancellationToken ct = default) => Task.FromResult<IReadOnlyList<NavigationTarget>>([]);
        public async Task<IReadOnlySet<string>> OpenableAsync(IEnumerable<string> ids, CancellationToken ct = default)
        {
            if (Fail)
            {
                throw new HttpRequestException("down");
            }

            var openable = ids.Where(Openable.Contains).ToHashSet();
            if (Gate is { } gate)
            {
                Gate = null;
                await gate;
            }

            return openable;
        }
        public string Href(string id) => $"/r/{id}";
    }
}
