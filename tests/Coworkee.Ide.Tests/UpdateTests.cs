using Bunit;
using Coworkee.Ide.Pages;

namespace Coworkee.Ide.Tests;

public sealed class UpdateTests : IdeTest
{
    [Fact]
    public void Update_shows_the_dry_run_first_and_updates_on_click()
    {
        Launcher.Answer(0, "Breaking changes in 0.1.57:", "  - the X api moved", "Would set Coworkee 0.1.56 -> 0.1.57 in Directory.Packages.props.");

        var page = RenderPage<Update>();

        page.WaitForAssertion(() => page.Find("[data-testid=plan]").TextContent.ShouldContain("the X api moved"));
        Launcher.Texts.ShouldBe(["update --dry-run"]);
        page.Find(".ide-plan-heading").TextContent.ShouldBe("Breaking changes in 0.1.57:");

        Backend.Version = "0.1.57";
        page.Find("[data-testid=update-run]").Click();

        page.WaitForAssertion(() => page.Find("[data-testid=update-done]"));
        Launcher.Texts.ShouldBe(["update --dry-run", "update"]);
        Sent.ShouldContain(IdeMessages.Version("0.1.57", "0.1.57"));
    }

    [Fact]
    public void A_failed_preview_keeps_the_update_button_off()
    {
        Launcher.Answer(1, "No Coworkee version found on nuget.org.");

        var page = RenderPage<Update>();

        page.WaitForAssertion(() => page.Markup.ShouldContain("The preview failed"));
        page.Find("[data-testid=update-run]").HasAttribute("disabled").ShouldBeTrue();
    }
}
