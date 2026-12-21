using Coworkee.Client.Blazor.Navigation;
using MudBlazor;
using Shouldly;

namespace Coworkee.Client.Blazor.Tests;

public sealed class NavigationEntryTests
{
    private static HashSet<NavigationEntry> Tree(IEnumerable<CoworkeeNavItem> items, NavigationMenuOptions options, string? home)
    {
        var (sections, entries) = NavigationItems.Arrange([.. items], options, []);
        return NavigationEntry.Build(sections, entries, home);
    }

    [Fact]
    public void Group_paths_nest_and_placed_links_move()
    {
        var options = new NavigationMenuOptions().Place("/admin/audit", "Personal", "Audit Trails");
        var tree = Tree(
        [
            new("Users", "/admin/users", Icons.Material.Outlined.Person, Group: NavigationGroups.Administration),
            new("Languages", "/admin/languages", Icons.Material.Outlined.Language, Group: NavigationGroups.Localization),
            new("Audit log", "/admin/audit", Icons.Material.Outlined.History, Group: NavigationGroups.Administration),
        ], options, null);

        var admin = tree.Single(e => e.Text == NavigationGroups.Administration);
        admin.Children!.Select(e => e.Text).ShouldBe(["Users", "Localization"]);
        admin.Children!.Last().Children!.Single().Href.ShouldBe("/admin/languages");
        tree.Single(e => e.Text == "Personal").Children!.Single().Text.ShouldBe("Audit Trails");
    }

    [Fact]
    public void The_admin_pages_sit_in_subgroups_and_the_administration_keeps_its_place()
    {
        var options = new NavigationMenuOptions().OrderGroup("Personal", 0).OrderGroup(NavigationGroups.Administration, 1);
        var tree = Tree([.. new AdminNavigation().Items, new("Account", "/profile", Icons.Material.Outlined.Person, Group: "Personal")], options, null);

        tree.Where(e => e.Children is not null).Select(e => e.Text).ShouldBe(["Personal", NavigationGroups.Administration]);
        var admin = tree.Single(e => e.Text == NavigationGroups.Administration);
        admin.Children!.Select(e => e.Text).ShouldBe(["Identity", "System", "Communication", "Localization", "Monitoring", "User interface"]);
        admin.Children!.Single(e => e.Text == "System").Children!.Select(e => e.Href).ShouldContain("/admin/services");
        admin.Children!.Single(e => e.Text == "User interface").Children!.Select(e => e.Href).ShouldBe(["/admin/themes", "/admin/header", "/admin/navigation", "/admin/dialog-options"]);
        new AdminNavigation().Items.Select(i => i.Href).ShouldNotContain("/admin/jobs");
    }

    [Fact]
    public void The_pdf_tools_have_no_entry_of_their_own_they_open_from_a_pdf()
    {
        new AdminNavigation().Items.ShouldNotContain(i => i.Href.Contains("pdf-tools") || i.Permission == Coworkee.Contracts.Pdf.PdfToolsPermissions.Use);
    }

    [Fact]
    public void Identity_lists_users_then_roles_then_groups()
    {
        var (_, entries) = NavigationItems.Arrange([.. new AdminNavigation().Items], new NavigationMenuOptions(), []);

        entries.Where(e => e.Section == NavigationGroups.Identity).Select(e => e.Key).Take(3).ShouldBe(["/admin/users", "/admin/roles", "/admin/groups"]);
    }

    [Fact]
    public void Sign_in_sits_in_identity_between_the_custom_permissions_and_the_applications()
    {
        var (_, entries) = NavigationItems.Arrange([.. new AdminNavigation().Items], new NavigationMenuOptions(), []);

        entries.Where(e => e.Section == NavigationGroups.Identity).Select(e => e.Key)
            .ShouldBe(["/admin/users", "/admin/roles", "/admin/groups", "/admin/user-fields", "/admin/permissions", "/admin/sign-in", "/admin/clients", "/admin/scopes", "/admin/api-keys"]);
        entries.Where(e => e.Section == NavigationGroups.System).Select(e => e.Key).ShouldNotContain("/admin/sign-in");
    }

    [Fact]
    public void A_navigation_saved_with_sign_in_under_system_keeps_it_there()
    {
        NavItemSetting[] saved = [new("/admin/sign-in", NavigationGroups.System)];

        var (_, entries) = NavigationItems.Arrange([.. new AdminNavigation().Items], new NavigationMenuOptions(), saved);

        entries.Single(e => e.Key == "/admin/sign-in").Section.ShouldBe(NavigationGroups.System);
    }

    [Fact]
    public void A_saved_navigation_keeps_its_own_order_of_groups_and_roles()
    {
        NavItemSetting[] saved = [new("/admin/users", NavigationGroups.Identity), new("/admin/groups", NavigationGroups.Identity), new("/admin/roles", NavigationGroups.Identity)];

        var (_, entries) = NavigationItems.Arrange([.. new AdminNavigation().Items], new NavigationMenuOptions(), saved);

        entries.Select(e => e.Key).Where(saved.Select(r => r.Key).Contains).ShouldBe(["/admin/users", "/admin/groups", "/admin/roles"]);
    }

    [Fact]
    public void Mail_settings_sit_with_the_other_mail_pages_in_communication()
    {
        var tree = Tree([.. new AdminNavigation().Items], new NavigationMenuOptions(), null);

        var admin = tree.Single(e => e.Text == NavigationGroups.Administration);
        admin.Children!.Single(e => e.Text == "Communication").Children!.Select(e => e.Href)
            .ShouldBe(["/admin/mail/templates", "/admin/mail/log", "/admin/mail-settings", "/admin/mail/campaigns", "/admin/notifications/send", "/admin/pdf/templates"]);
        admin.Children!.Single(e => e.Text == "System").Children!.Select(e => e.Href).ShouldNotContain("/admin/mail-settings");
    }
}
