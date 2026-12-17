using Bunit;
using Coworkee.Cli.Spec.Assistant;
using Coworkee.Ide.Pages;
using Microsoft.Extensions.DependencyInjection;

namespace Coworkee.Ide.Tests;

/// <summary>The assistant page with fake tools: no real AI tool runs, nothing costs.</summary>
public sealed class AssistantTests : IdeTest
{
    private static readonly InstalledTool Claude = new(AssistantTool.Claude, "claude");
    private static readonly InstalledTool Codex = new(AssistantTool.Codex, "codex");

    private readonly List<AssistantRequest> _requests = [];

    [Fact]
    public void Without_a_tool_the_page_links_how_to_install_one_and_looks_again()
    {
        IReadOnlyList<InstalledTool> installed = [];
        Session(() => installed);

        var page = RenderPage<Assistant>();

        page.Find("[data-testid=assistant-none]").TextContent.ShouldContain("None was found");
        page.FindAll("[data-testid^=assistant-install-]").Select(a => a.GetAttribute("href")).ShouldBe(AssistantTool.All.Select(t => t.InstallUrl));
        page.FindAll("[data-testid=assistant-send]").ShouldBeEmpty();

        installed = [Claude];
        page.Find("[data-testid=assistant-refresh]").Click();

        page.WaitForAssertion(() => page.Find("[data-testid=assistant-tool-name]").TextContent.ShouldBe("Claude Code"));
    }

    [Fact]
    public void One_tool_answers_with_its_tool_calls_and_changed_projects_reload_in_the_ide()
    {
        Session(() => [Claude], (_, request, onEvent, _) =>
        {
            _requests.Add(request);
            onEvent(new AssistantEvent(AssistantEventKind.Session, "s1"));
            onEvent(new AssistantEvent(AssistantEventKind.Action, "add_module", "Sales"));
            onEvent(new AssistantEvent(AssistantEventKind.Text, "Added the module Sales."));
            File.WriteAllText(Path.Combine(App.Path, "Shop.Sales.csproj"), "<Project />");
            return Task.FromResult(0);
        });
        var page = RenderPage<Assistant>();

        page.Find("[data-testid=assistant-tool-name]").TextContent.ShouldBe("Claude Code");
        page.Find("[data-testid=assistant-quota]").TextContent.ShouldBe("Runs Claude Code on your own account and quota.");
        page.FindAll("[data-testid=assistant-tool]").ShouldBeEmpty();
        page.Find("[data-testid=assistant-prompt]").Input("Add a module Sales");
        page.Find("[data-testid=assistant-send]").Click();

        page.WaitForAssertion(() => page.Find("[data-testid=assistant-answer] .ide-chat-text").TextContent.ShouldBe("Added the module Sales."));
        page.Find("[data-testid=assistant-question]").TextContent.ShouldBe("Add a module Sales");
        page.Find("[data-testid=assistant-action]").TextContent.ShouldContain("add_module");
        page.Find("[data-testid=assistant-changed]").TextContent.ShouldBe("1 files changed");
        var request = _requests.ShouldHaveSingleItem();
        request.WorkingDirectory.ShouldBe(App.Path);
        request.McpServer.ShouldBe(["coworkee", "mcp"]);
        request.Server.ShouldBe(["coworkee", "mcp", "--read-only"], "without changes the tool gets only the reading Coworkee tools");
        request.AllowChanges.ShouldBeFalse();
        Sent.ShouldContain(l => l.Contains("Shop.Sales.csproj", StringComparison.Ordinal));
    }

    [Fact]
    public void Several_tools_offer_a_choice_and_the_switch_allows_changes()
    {
        Session(() => [Claude, Codex], (tool, request, _, _) =>
        {
            _requests.Add(request with { Context = tool.Tool.Id });
            return Task.FromResult(0);
        });
        var session = Services.GetRequiredService<AssistantSession>();
        var page = RenderPage<Assistant>();

        page.Find("[data-testid=assistant-tool]");
        session.Tool = Codex;
        page.Find("[data-testid=assistant-changes]").Change(true);
        page.Find("[data-testid=assistant-prompt]").Input("Hi");
        page.Find("[data-testid=assistant-send]").Click();

        page.WaitForAssertion(() => _requests.ShouldHaveSingleItem().Context.ShouldBe("codex"));
        _requests[0].AllowChanges.ShouldBeTrue();
    }

    [Fact]
    public void Cancel_stops_the_run_and_a_new_conversation_starts_over()
    {
        Session(() => [Claude], async (_, request, onEvent, cancellationToken) =>
        {
            _requests.Add(request);
            onEvent(new AssistantEvent(AssistantEventKind.Session, "s1"));
            await Task.Delay(Timeout.Infinite, cancellationToken);
            return 0;
        });
        var page = RenderPage<Assistant>();
        page.Find("[data-testid=assistant-prompt]").Input("Long work");
        page.Find("[data-testid=assistant-send]").Click();

        page.WaitForAssertion(() => page.Find("[data-testid=assistant-cancel]"));
        page.Find("[data-testid=assistant-cancel]").Click();

        page.WaitForAssertion(() => page.Find("[data-testid=assistant-cancelled]"));
        page.Find("[data-testid=assistant-send]");

        page.Find("[data-testid=assistant-new]").Click();
        page.WaitForAssertion(() => page.FindAll("[data-testid=assistant-question]").ShouldBeEmpty());
        Services.GetRequiredService<AssistantSession>().Messages.ShouldBeEmpty();
    }

    [Fact]
    public async Task The_next_turn_continues_the_conversation_until_a_new_one()
    {
        var session = new AssistantSession(Backend, Channel)
        {
            Detect = () => [Claude],
            Run = (_, request, onEvent, _) =>
            {
                _requests.Add(request);
                onEvent(new AssistantEvent(AssistantEventKind.Session, "s1"));
                return Task.FromResult(0);
            },
        };

        (await session.SendAsync("one")).ShouldBeTrue();
        (await session.SendAsync("two")).ShouldBeTrue();
        session.NewConversation();
        (await session.SendAsync("three")).ShouldBeTrue();
        (await session.SendAsync("  ")).ShouldBeFalse();

        _requests.Select(r => r.SessionId).ShouldBe([null, "s1", null]);
    }

    [Fact]
    public async Task Of_runs_sent_at_the_same_moment_from_several_windows_one_starts_and_stays_cancellable()
    {
        var started = 0;
        var session = new AssistantSession(Backend, Channel)
        {
            Detect = () => [Claude],
            Run = async (_, _, _, cancellationToken) =>
            {
                Interlocked.Increment(ref started);
                await Task.Delay(Timeout.Infinite, cancellationToken);
                return 0;
            },
        };
        _ = session.Installed;
        using var go = new ManualResetEventSlim();

        var sends = Enumerable.Range(0, 16).Select(i => Task.Run(() =>
        {
            go.Wait(Xunit.TestContext.Current.CancellationToken);
            return session.SendAsync($"run {i}");
        }, Xunit.TestContext.Current.CancellationToken)).ToList();
        go.Set();
        await Task.Delay(500, Xunit.TestContext.Current.CancellationToken);

        started.ShouldBe(1);
        session.IsRunning.ShouldBeTrue();
        session.Cancel();
        var results = await Task.WhenAll(sends).WaitAsync(TimeSpan.FromSeconds(10), Xunit.TestContext.Current.CancellationToken);

        results.Count(r => r).ShouldBe(1);
        session.IsRunning.ShouldBeFalse();
        session.Messages.Count(m => m.IsUser).ShouldBe(1);
        session.Messages.Single(m => !m.IsUser).Cancelled.ShouldBeTrue();
    }

    private void Session(Func<IReadOnlyList<InstalledTool>> detect, AssistantRun? run = null) =>
        Services.AddSingleton(new AssistantSession(Backend, Channel) { Detect = detect, Run = run ?? ((_, _, _, _) => Task.FromResult(0)) });
}
