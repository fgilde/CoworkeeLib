using Bunit;
using Coworkee.Ide.Pages;

namespace Coworkee.Ide.Tests;

public sealed class PermissionsTests : IdeTest
{
    public PermissionsTests()
    {
        Write("src/Shop.Contracts/Sales/SalesPermissions.Orders.cs", """
            namespace Shop.Contracts.Sales;

            public static partial class SalesPermissions
            {
                public static class Orders
                {
                    public const string GroupName = "Sales.Orders";
                    public const string View = "Sales.Orders.View";
                    public const string Create = "Sales.Orders.Create";
                }
            }
            """);
        Write("src/Shop.Sales/Permissions/OrderPermissionDefinitions.cs", """
            using Coworkee.Application.Authorization;
            using Shop.Contracts.Sales;

            namespace Shop.Sales.Permissions;

            internal sealed class OrderPermissionDefinitions : IPermissionDefinitionContributor
            {
                public void Define(PermissionDefinitionContext context) =>
                    context.Group(SalesPermissions.Orders.GroupName, "Sales: Orders")
                        .Add(SalesPermissions.Orders.View, "View orders")
                        .Add(SalesPermissions.Orders.Create, "Create orders", SalesPermissions.Orders.View);
            }
            """);
        Write("src/Shop.Migrations/DemoSeed.cs", """
            namespace Shop.Migrations;

            public static class DemoSeed
            {
                public static void Configure(IdentitySeedOptions seed)
                {
                    seed.Roles.Add(new SeedRole("Sales", "Sales people", [.. Shared, SalesPermissions.Orders.View]));
                    seed.Roles.AddRange(DemoUsers.Roles.Select(r => new SeedRole(r.Name, r.Description, [.. Shared.Union(r.Permissions)])));
                }

                private static string[] Shared => [ReportPermissions.View];
            }
            """);
        Write("src/Shop.Migrations/DemoUsers.cs", """
            namespace Shop.Migrations;

            public static class DemoUsers
            {
                public static readonly DemoRole[] Roles =
                [
                    new("Clerk", null, ["Sales.Orders.Create"]),
                ];
            }
            """);
    }

    [Fact]
    public void Permissions_come_with_group_display_parent_and_roles()
    {
        var rows = PermissionScan.Read(App.Path, "Shop").ToDictionary(r => r.Name);

        rows.Keys.ShouldBe(["Sales.Orders.Create", "Sales.Orders.View", "ReportPermissions.View"]);
        rows["Sales.Orders.Create"].ShouldSatisfyAllConditions(
            r => r.Group.ShouldBe("Sales.Orders"),
            r => r.DisplayName.ShouldBe("Create orders"),
            r => r.Parent.ShouldBe("Sales.Orders.View"),
            r => r.Roles.ShouldBe(["Clerk"]));
        rows["Sales.Orders.View"].Roles.ShouldBe(["Sales"]);
        rows["Sales.Orders.View"].Parent.ShouldBeNull();
        rows["ReportPermissions.View"].Group.ShouldBeNull();
        rows["ReportPermissions.View"].Roles.ShouldBe(["Sales"]);
    }

    [Fact]
    public void An_app_without_permissions_reads_empty()
    {
        using var empty = new TempApp();

        PermissionScan.Read(empty.Path, "Shop").ShouldBeEmpty();
    }

    [Fact]
    public void The_role_filter_shows_the_permissions_of_one_role()
    {
        var page = RenderPage<Permissions>();
        page.FindAll("[data-testid=permission-row]").Count.ShouldBe(3);

        var select = page.FindComponent<MudBlazor.MudSelect<string>>();
        select.InvokeAsync(() => select.Instance.ValueChanged.InvokeAsync("Clerk"));

        page.WaitForAssertion(() => page.FindAll("[data-testid=permission-row]").Select(r => r.TextContent).ShouldBe(["Sales.Orders.Create"]));
    }

    private void Write(string relative, string text)
    {
        var path = Path.Combine(App.Path, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }
}
