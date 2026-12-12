using Bunit;
using Coworkee.Ide.Pages;

namespace Coworkee.Ide.Tests;

public sealed class MigrationsTests : IdeTest
{
    public MigrationsTests()
    {
        var folder = Path.Combine(App.Path, "src", "Shop.Infrastructure", "Migrations");
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "20261201101010_Initial.cs"), "");
        File.WriteAllText(Path.Combine(folder, "20261210101010_AddOrders.cs"), "");
    }

    [Fact]
    public void Ef_output_parses_with_build_noise_before_it()
    {
        var rows = MigrationList.ParseEf("Build started...\nwarn: C:/x/y.csproj [C:/x/y.csproj]\nBuild succeeded.\n[{\"id\":\"20261212_AddOrders\",\"name\":\"AddOrders\",\"applied\":false}]");

        rows.ShouldNotBeNull();
        rows.ShouldBe([new MigrationRow("20261212_AddOrders", "AddOrders", false)]);
        MigrationList.ParseEf("[\n  {\"id\":\"1_A\",\"name\":\"A\",\"applied\":true},\n  {\"id\":\"2_B\",\"name\":\"B\",\"applied\":null}\n]")!.Select(r => r.Applied).ShouldBe([null, true]);
        MigrationList.ParseEf("Build FAILED.").ShouldBeNull();
    }

    [Fact]
    public void Without_a_database_the_names_stay_and_a_hint_shows()
    {
        Launcher.Answer(1, "Unable to connect");

        var page = RenderPage<Migrations>();

        page.WaitForAssertion(() => page.Find("[data-testid=migrations-hint]"));
        page.FindAll("[data-testid=migration-row]").Select(r => r.QuerySelector("td")!.TextContent).ShouldBe(["AddOrders", "Initial"]);
        Launcher.Texts[0].ShouldStartWith("ef migrations list --project ");
    }

    [Fact]
    public void The_database_says_which_are_applied()
    {
        Launcher.Handler = (command, line, _) =>
        {
            if (command.Contains("list"))
            {
                line("Build succeeded.");
                line("""[{"id":"20261201101010_Initial","name":"Initial","applied":true},{"id":"20261210101010_AddOrders","name":"AddOrders","applied":false}]""");
            }

            return Task.FromResult(0);
        };

        var page = RenderPage<Migrations>();

        page.WaitForAssertion(() => page.FindAll("[data-testid=migration-row]").Select(r => r.TextContent.Contains("pending", StringComparison.Ordinal)).ShouldBe([true, false]));
        page.FindAll("[data-testid=migrations-hint]").ShouldBeEmpty();
        page.FindAll("[data-testid=model-changes]").ShouldBeEmpty();
    }

    [Fact]
    public void Pending_model_changes_offer_a_migration()
    {
        Launcher.Handler = (command, line, _) =>
        {
            if (command.Contains("has-pending-model-changes"))
            {
                line("Changes have been made to the model since the last migration. Add a new migration.");
                return Task.FromResult(1);
            }

            return Task.FromResult(command.Contains("list") ? 1 : 0);
        };
        var page = RenderPage<Migrations>();

        page.WaitForElement("[data-testid=model-changes-add]").Click();
        page.Find("[data-testid=migration-name]").Input("Pending");
        page.Find("form").Submit();

        page.WaitForAssertion(() => Launcher.Texts.ShouldContain("migrations add Pending"));
    }

    [Fact]
    public void The_name_comes_from_the_query()
    {
        Launcher.Answer(1);
        NavigateTo("/migrations?name=RemoveSales");

        var page = RenderPage<Migrations>();

        page.Find("[data-testid=migration-name]").GetAttribute("value").ShouldBe("RemoveSales");
    }

    [Fact]
    public void A_fresh_clone_offers_the_restore()
    {
        Launcher.Answer(1, "error NETSDK1004: project.assets.json not found");
        var page = RenderPage<Migrations>();

        page.WaitForElement("[data-testid=migrations-restore] button").Click();

        page.WaitForAssertion(() => Launcher.Texts.ShouldContain("restore"));
        Launcher.Texts.Count(t => t.Contains("has-pending-model-changes", StringComparison.Ordinal)).ShouldBe(0);
    }
}
