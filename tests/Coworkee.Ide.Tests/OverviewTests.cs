using Bunit;
using Coworkee.Cli.Spec;
using Coworkee.Ide.Pages;

namespace Coworkee.Ide.Tests;

public sealed class OverviewTests : IdeTest
{
    [Fact]
    public void Overview_shows_version_latest_options_modules_and_migrations()
    {
        Backend.EntityList.AddRange([new KnownEntity("Orders", "Order", "Orders", "Number"), new KnownEntity("Orders", "Coupon", "Coupons", "Code"), new KnownEntity("Crm", "Customer", "Customers", "Name")]);
        Directory.CreateDirectory(Path.Combine(App.Path, ".coworkee"));
        File.WriteAllText(Path.Combine(App.Path, ".coworkee", "app.json"), """{"name":"Shop","options":{"chat":false}}""");
        var migrations = Path.Combine(App.Path, "src", "Shop.Infrastructure", "Persistence", "Migrations");
        Directory.CreateDirectory(migrations);
        File.WriteAllText(Path.Combine(migrations, "20261201101010_Initial.cs"), "");
        File.WriteAllText(Path.Combine(migrations, "20261201101010_Initial.Designer.cs"), "");
        File.WriteAllText(Path.Combine(migrations, "20261210101010_AddOrders.cs"), "");

        var page = RenderPage<Overview>();

        page.WaitForAssertion(() => page.Find("[data-testid=latest]").TextContent.ShouldContain("0.1.57"));
        page.Find("[data-testid=version]").TextContent.ShouldContain("0.1.56");
        var modules = page.Find("[data-testid=modules]").TextContent;
        modules.ShouldContain("Orders");
        modules.ShouldMatch(@"(?s)Orders\s*2");
        modules.ShouldContain("Crm");
        modules.ShouldMatch(@"(?s)Crm\s*1");
        page.Find("[data-testid=options]").TextContent.ShouldContain("chat: false");
        var migrationText = page.Find("[data-testid=migrations]").TextContent;
        migrationText.ShouldContain("2 in total");
        migrationText.ShouldContain("Initial");
        migrationText.ShouldContain("AddOrders");
    }

    [Fact]
    public void Without_a_network_the_latest_version_is_left_out()
    {
        Backend.Latest = null;

        var page = RenderPage<Overview>();

        page.Find("[data-testid=version]").TextContent.ShouldContain("0.1.56");
        page.FindAll("[data-testid=latest]").ShouldBeEmpty();
        page.Markup.ShouldNotContain("Up to date");
    }

    [Fact]
    public void An_app_without_app_json_reads_its_options_from_the_files()
    {
        var page = RenderPage<Overview>();

        page.Find("[data-testid=options]").TextContent.ShouldContain("read from the app's files");
    }

    [Fact]
    public void Doctor_runs_and_shows_the_result()
    {
        Launcher.Answer(1, "error: docker is not running");
        var page = RenderPage<Overview>();

        page.Find("[data-testid=doctor-run]").Click();

        page.WaitForAssertion(() => page.Find("[data-testid=doctor]").TextContent.ShouldContain("Problems found"));
        Launcher.Texts.ShouldBe(["doctor"]);
    }

    [Fact]
    public void Migration_ids_are_ordered_and_without_designer_files()
    {
        var migrations = Path.Combine(App.Path, "src", "Shop.Infrastructure", "Migrations");
        Directory.CreateDirectory(migrations);
        foreach (var file in new[] { "20261210101010_B.cs", "20261201101010_A.cs", "20261201101010_A.Designer.cs", "ShopDbContextModelSnapshot.cs" })
        {
            File.WriteAllText(Path.Combine(migrations, file), "");
        }

        MigrationList.Names(App.Path, "Shop").ShouldBe(["20261201101010_A", "20261210101010_B"]);
        MigrationList.Short("20261201101010_A").ShouldBe("A");
    }
}
