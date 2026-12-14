using Bunit;
using Coworkee.Ide.Pages;

namespace Coworkee.Ide.Tests;

public sealed class OptionsTests : IdeTest
{
    public OptionsTests()
    {
        Directory.CreateDirectory(Path.Combine(App.Path, ".coworkee"));
        File.WriteAllText(Path.Combine(App.Path, ".coworkee", "app.json"), """{ "name": "Shop", "options": { "reports": false, "languages": "en,de" } }""");
    }

    [Fact]
    public void Toggling_an_option_runs_the_dry_run_then_add()
    {
        var page = RenderPage<Options>();

        page.Find("[data-testid=option-reports]").Change(true);
        page.WaitForElement("[data-testid=confirm-ok]").Click();

        page.WaitForAssertion(() => Launcher.Texts.ShouldBe(["add reports --dry-run", "add reports"]));
    }

    [Fact]
    public void A_refused_option_change_snaps_back()
    {
        Launcher.Answer(1, "error  reports: the file src/Shop.Api/Program.cs was changed");
        var page = RenderPage<Options>();

        page.Find("[data-testid=option-reports]").Change(true);

        page.WaitForAssertion(() => Runner.Lines.ShouldContain("error  reports: the file src/Shop.Api/Program.cs was changed"));
        Launcher.Texts.ShouldBe(["add reports --dry-run"]);
        page.WaitForAssertion(() => page.Find("[data-testid=option-reports]").HasAttribute("checked").ShouldBeFalse());
    }

    [Fact]
    public void Cancelling_the_plan_changes_nothing()
    {
        var page = RenderPage<Options>();

        page.Find("[data-testid=option-reports]").Change(true);
        page.WaitForElement("[data-testid=confirm-cancel]").Click();

        page.WaitForAssertion(() => page.Find("[data-testid=option-reports]").HasAttribute("checked").ShouldBeFalse());
        Launcher.Texts.ShouldBe(["add reports --dry-run"]);
    }

    [Fact]
    public void A_language_chip_adds_or_removes_one_language()
    {
        var page = RenderPage<Options>();

        page.Find("[data-testid=option-chip][data-value=de]").GetAttribute("data-on").ShouldBe("true");
        page.Find("[data-testid=option-chip][data-value=fr]").Click();
        page.WaitForElement("[data-testid=confirm-ok]").Click();
        page.WaitForAssertion(() => Launcher.Texts.ShouldBe(["add languages=fr --dry-run", "add languages=fr"]));
    }

    [Fact]
    public void Options_whose_dependency_is_off_are_disabled()
    {
        var page = RenderPage<Options>();

        page.FindAll("#option-airworksLauncher .mud-disabled").ShouldNotBeEmpty();
        page.FindAll("#option-reports .mud-disabled").ShouldBeEmpty();
        page.Markup.ShouldContain("Needs airworks");
    }

    [Fact]
    public void A_stale_app_json_yields_to_the_packages_of_the_app_and_says_so()
    {
        Directory.CreateDirectory(Path.Combine(App.Path, "src", "Shop.Api"));
        File.WriteAllText(Path.Combine(App.Path, "src", "Shop.Api", "Shop.Api.csproj"), """<Project><ItemGroup><PackageReference Include="Coworkee.Reporting" /></ItemGroup></Project>""");

        var page = RenderPage<Options>();

        page.Find("[data-testid=option-reports]").HasAttribute("checked").ShouldBeTrue();
        page.Markup.ShouldContain("was out of date");
        page.Markup.ShouldContain("Reports");
    }
}
