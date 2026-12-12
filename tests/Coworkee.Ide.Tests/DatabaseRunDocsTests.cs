using Bunit;
using Coworkee.Ide.Pages;

namespace Coworkee.Ide.Tests;

public sealed class DatabaseRunDocsTests : IdeTest
{
    [Fact]
    public void Reset_and_restore_ask_first()
    {
        var page = RenderPage<Database>();
        page.Find("[data-testid=db-restore]").HasAttribute("disabled").ShouldBeTrue();

        page.Find("[data-testid=db-reset]").Click();
        page.WaitForElement("[data-testid=confirm-cancel]").Click();
        page.WaitForAssertion(() => page.FindAll("[data-testid=confirm-ok]").ShouldBeEmpty());
        Launcher.Texts.ShouldBeEmpty();

        page.Find("[data-testid=db-reset]").Click();
        page.WaitForElement("[data-testid=confirm-ok]").Click();
        page.WaitForAssertion(() => Launcher.Texts.ShouldBe(["db reset --yes"]));
    }

    [Fact]
    public void Restore_names_the_file_and_backups_offer_themselves()
    {
        var backups = Path.Combine(App.Path, ".data", "backups");
        Directory.CreateDirectory(backups);
        File.WriteAllText(Path.Combine(backups, "shop-20261212.dump"), "x");
        var page = RenderPage<Database>();

        page.Find("[data-testid=db-backup-choice]").Click();
        page.Find("[data-testid=db-restore]").Click();
        page.WaitForElement("[data-testid=confirm-ok]");
        page.Markup.ShouldContain("shop-20261212.dump");
        page.Find("[data-testid=confirm-ok]").Click();

        page.WaitForAssertion(() => Launcher.Texts.ShouldBe([$"db restore {Path.Combine(backups, "shop-20261212.dump")} --yes"]));
    }

    [Fact]
    public void Seed_and_backup_run_without_asking()
    {
        var page = RenderPage<Database>();

        page.Find("[data-testid=db-seed]").Click();
        page.WaitForAssertion(() => Launcher.Texts.ShouldBe(["db seed"]));
        page.Find("[data-testid=db-backup-file]").Change("before.dump");
        page.Find("[data-testid=db-backup]").Click();

        page.WaitForAssertion(() => Launcher.Texts.ShouldBe(["db seed", "db backup before.dump"]));
    }

    [Fact]
    public async Task Run_shows_the_dashboard_link_and_stops()
    {
        var stopped = new TaskCompletionSource();
        Launcher.Handler = async (command, line, cancellationToken) =>
        {
            line("Distributed application started.");
            line("Login to the dashboard at https://localhost:17000/login?t=abc");
            try
            {
                await Task.Delay(Timeout.Infinite, cancellationToken);
            }
            finally
            {
                stopped.SetResult();
            }

            return 0;
        };
        var page = RenderPage<Run>();

        page.Find("[data-testid=run-start]").Click();

        page.WaitForAssertion(() => page.Find("[data-testid=run-dashboard]").GetAttribute("href").ShouldBe("https://localhost:17000/login?t=abc"));
        page.Find("[data-testid=run-dashboard]").GetAttribute("target").ShouldBe("_blank");
        Launcher.Texts.ShouldBe(["run"]);
        page.Find("[data-testid=run-stop]").Click();
        await stopped.Task.WaitAsync(TimeSpan.FromSeconds(10), Ct);
        page.WaitForElement("[data-testid=run-start]");
    }

    [Fact]
    public void An_operation_can_run_while_the_app_runs()
    {
        Launcher.Handler = async (command, _, cancellationToken) =>
        {
            if (command.Contains("run"))
            {
                await Task.Delay(Timeout.Infinite, cancellationToken);
            }

            return 0;
        };
        var page = RenderPage<Run>();
        page.Find("[data-testid=run-start]").Click();
        page.WaitForElement("[data-testid=run-stop]");

        page.Find("[data-testid=run-doctor]").Click();

        page.WaitForAssertion(() => Launcher.Texts.ShouldBe(["run", "doctor"]));
        page.WaitForAssertion(() => Runner.ExitCode.ShouldBe(0));
        AppRunner.IsRunning.ShouldBeTrue();
        AppRunner.Stop();
    }

    [Fact]
    public void Docs_results_link_to_the_site()
    {
        Backend.Hits.Add(new DocsHit("Data tables", "https://framework.coworkee.de/ui/data-table/", "The data table pages, sorts and filters."));
        var page = RenderPage<Docs>();

        page.Find("[data-testid=docs-search]").Input("table");

        page.WaitForAssertion(() => page.FindAll("[data-testid=docs-hit] a").Count.ShouldBe(1), TimeSpan.FromSeconds(5));
        var link = page.Find("[data-testid=docs-hit] a");
        link.GetAttribute("href").ShouldBe("https://framework.coworkee.de/ui/data-table/");
        link.GetAttribute("target").ShouldBe("_blank");
        link.TextContent.ShouldBe("Data tables");

        page.Find("[data-testid=docs-search]").Input("nothing-like-it");
        page.WaitForElement("[data-testid=docs-none]");
    }
}
