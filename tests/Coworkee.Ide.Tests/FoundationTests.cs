using Bunit;
using Coworkee.Cli.Spec;
using Coworkee.Ide.Components;

namespace Coworkee.Ide.Tests;

public sealed class FoundationTests : IdeTest
{
    [Fact]
    public async Task A_second_operation_is_refused_while_one_runs()
    {
        var release = new TaskCompletionSource<int>();
        Launcher.Handler = (_, _, _) => release.Task;

        var first = Runner.RunAsync("First", ["coworkee", "doctor"], cancellationToken: Ct);
        (await Runner.RunAsync("Second", ["coworkee", "doctor"], cancellationToken: Ct)).ShouldBeNull();
        release.SetResult(0);

        (await first).ShouldBe(0);
        Launcher.Commands.Count.ShouldBe(1);
    }

    [Fact]
    public async Task Lines_stream_into_the_log_panel()
    {
        var release = new TaskCompletionSource<int>();
        Launcher.Handler = (_, line, _) =>
        {
            line("one");
            line("two");
            line("three");
            return release.Task;
        };
        var panel = RenderPage<LogPanel>(new Dictionary<string, object?> { ["Runner"] = Runner });

        var running = Runner.RunAsync("Doctor", ["coworkee", "doctor"], cancellationToken: Ct);

        panel.WaitForAssertion(() =>
        {
            panel.FindAll(".ide-log-line").Select(l => l.TextContent).ShouldBe(["one", "two", "three"]);
            panel.Find("[data-testid=log-cancel]").TextContent.ShouldBe("Cancel");
        });
        release.SetResult(0);
        await running;
        panel.WaitForAssertion(() => panel.FindAll("[data-testid=log-cancel]").ShouldBeEmpty());
    }

    [Fact]
    public async Task Cancel_stops_the_command()
    {
        Launcher.Handler = async (_, _, cancellationToken) =>
        {
            await Task.Delay(Timeout.Infinite, cancellationToken);
            return 0;
        };

        var running = Runner.RunAsync("Run", ["coworkee", "run"], cancellationToken: Ct);
        Runner.Cancel();

        (await running).ShouldBe(-1);
        Runner.Cancelled.ShouldBeTrue();
        Runner.IsRunning.ShouldBeFalse();
    }

    [Fact]
    public async Task A_generator_run_sends_open_and_reload_for_new_projects()
    {
        var (project, entity) = WritesModule();

        (await Runner.RunAsync("Add module", ["coworkee", "module", "add", "Sales"], new OperationOptions(TrackChanges: true), Ct)).ShouldBe(0);

        Sent.ShouldContain(IdeMessages.Open(entity, null));
        Sent.ShouldContain(l => l.Contains("reloadSolution", StringComparison.Ordinal) && l.Contains(Json(project), StringComparison.Ordinal));
        Runner.Changed.ShouldBe([entity, project], ignoreOrder: true);
    }

    [Fact]
    public async Task Changed_files_are_links_that_open_in_the_ide()
    {
        var (project, entity) = WritesModule();
        var panel = RenderPage<LogPanel>(new Dictionary<string, object?> { ["Runner"] = Runner });

        await Runner.RunAsync("Add module", ["coworkee", "module", "add", "Sales"], new OperationOptions(TrackChanges: true), Ct);

        panel.WaitForAssertion(() => panel.FindAll(".ide-file-link").Select(l => l.TextContent).ShouldBe(["src/Shop.Sales/Domain/Order.cs", "src/Shop.Sales/Shop.Sales.csproj"]));
        // a throttled render can still come and renew the handlers: click until it lands
        panel.WaitForAssertion(() =>
        {
            Protocol.GetStringBuilder().Clear();
            panel.FindAll(".ide-file-link")[0].Click();
            Sent.ShouldBe([IdeMessages.Open(entity, null)]);
        });
        project.ShouldNotBeNull();
    }

    [Fact]
    public async Task A_failed_run_sends_no_open()
    {
        Launcher.Handler = (_, line, _) =>
        {
            File.WriteAllText(Path.Combine(App.Path, "half.cs"), "x");
            line("error: no module");
            return Task.FromResult(1);
        };
        var panel = RenderPage<LogPanel>(new Dictionary<string, object?> { ["Runner"] = Runner });

        (await Runner.RunAsync("Add module", ["coworkee", "module", "add", "Sales"], new OperationOptions(TrackChanges: true), Ct)).ShouldBe(1);

        Sent.ShouldNotContain(l => l.Contains("\"open\"", StringComparison.Ordinal));
        panel.WaitForAssertion(() =>
        {
            panel.Find(".ide-log-line").ClassList.ShouldContain("mud-error-text");
            panel.Find("[data-testid=log-failed]").TextContent.ShouldContain("Failed");
        });
    }

    [Fact]
    public async Task A_command_that_can_not_start_shows_why()
    {
        Launcher.Handler = (_, _, _) => throw new System.ComponentModel.Win32Exception("The system cannot find the file specified.");

        (await Runner.RunAsync("Doctor", ["coworkee", "doctor"], cancellationToken: Ct)).ShouldBe(-1);

        Runner.Lines.ShouldBe(["The system cannot find the file specified."]);
    }

    [Fact]
    public void The_theme_follows_the_ide_colours()
    {
        var theme = new IdeTheme(true, "#112233", "#000000", "#eeeeee", "Consolas", 13).ToMudTheme();

        theme.PaletteDark.Primary.Value.ShouldBe("#112233ff");
        theme.PaletteDark.Background.Value.ShouldBe("#000000ff");
        theme.PaletteDark.TextPrimary.Value.ShouldBe("#eeeeeeff");
        theme.PaletteDark.PrimaryContrastText.Value.ShouldBe("#ffffffff");
        theme.Typography.Default.FontFamily![0].ShouldBe("Consolas");
        theme.Typography.Button.FontFamily![0].ShouldBe("Consolas");
        theme.Typography.H6.FontFamily![0].ShouldBe("Consolas");
    }

    [Fact]
    public void Changed_files_skip_build_output()
    {
        var before = ChangedFiles.Snapshot(App.Path);
        Directory.CreateDirectory(Path.Combine(App.Path, "src", "bin"));
        File.WriteAllText(Path.Combine(App.Path, "src", "bin", "x.dll"), "x");
        File.WriteAllText(Path.Combine(App.Path, "src", "a.cs"), "a");
        File.Delete(Path.Combine(App.Path, "Shop.slnx"));

        ChangedFiles.Diff(before, ChangedFiles.Snapshot(App.Path)).ShouldBe([Path.Combine(App.Path, "Shop.slnx"), Path.Combine(App.Path, "src", "a.cs")], ignoreOrder: true);
    }

    [Fact]
    public void Output_lines_are_coloured_by_what_they_say()
    {
        OutputLine.Css("not changed src/X.cs: no generated shape").ShouldBe("mud-warning-text");
        OutputLine.Css("error CS1002: ; expected").ShouldBe("mud-error-text");
        OutputLine.Css("Build succeeded. 0 Error(s)").ShouldBe(string.Empty);
        OutputLine.Css("> dotnet ef migrations add X").ShouldBe("ide-log-step");
        OutputLine.Css("changed src/X.cs").ShouldBe(string.Empty);
    }

    private (string Project, string Entity) WritesModule()
    {
        var project = Path.Combine(App.Path, "src", "Shop.Sales", "Shop.Sales.csproj");
        var entity = Path.Combine(App.Path, "src", "Shop.Sales", "Domain", "Order.cs");
        Launcher.Handler = (_, line, _) =>
        {
            Directory.CreateDirectory(Path.GetDirectoryName(entity)!);
            File.WriteAllText(project, "<Project />");
            File.WriteAllText(entity, "class Order;");
            line("Module Sales added.");
            return Task.FromResult(0);
        };
        return (project, entity);
    }

    private static string Json(string path) => System.Text.Json.JsonSerializer.Serialize(path, new System.Text.Json.JsonSerializerOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }).Trim('"');
}
