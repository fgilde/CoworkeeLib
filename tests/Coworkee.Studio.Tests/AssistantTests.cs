using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Coworkee.Cli.Spec;
using Coworkee.Cli.Spec.Assistant;
using Coworkee.Studio.ViewModels;
using Coworkee.Studio.Views;

namespace Coworkee.Studio.Tests;

/// <summary>The assistant panel with fake tools: no real AI tool runs, nothing costs.</summary>
public sealed class AssistantTests
{
    private static readonly InstalledTool Claude = new(AssistantTool.Claude, "claude");
    private static readonly InstalledTool Codex = new(AssistantTool.Codex, "codex");

    [Fact]
    public Task Without_a_tool_the_panel_says_how_to_get_one() => TestApp.Ui(() =>
    {
        using var folder = new TempFolder();
        var main = Studio.Create(folder);
        var assistant = Fake(main, []);
        var window = new MainWindow { DataContext = main, Width = 1400, Height = 900 };
        window.Show();

        assistant.ToggleCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();

        assistant.IsOpen.ShouldBeTrue();
        assistant.NoTools.ShouldBeTrue();
        assistant.HasTools.ShouldBeFalse();
        assistant.SendCommand.CanExecute(null).ShouldBeFalse();
        var view = window.GetVisualDescendants().OfType<AssistantView>().Single();
        view.GetVisualDescendants().OfType<ScrollViewer>().Single(s => s.Name == "NoTools").IsVisible.ShouldBeTrue();
        view.GetVisualDescendants().OfType<Button>().Where(b => b.Classes.Contains("link")).Select(b => b.Content).ShouldBe(AssistantTool.All.Select(t => t.Name));
        window.Close();
    });

    [Fact]
    public Task One_tool_is_taken_directly_and_the_answer_streams_with_its_tool_calls() => TestApp.Ui(() =>
    {
        using var folder = new TempFolder();
        var main = Studio.Create(folder);
        var requests = new List<AssistantRequest>();
        var assistant = Fake(main, [Claude], (tool, request, onEvent, _) =>
        {
            requests.Add(request);
            onEvent(new AssistantEvent(AssistantEventKind.Session, "s1"));
            onEvent(new AssistantEvent(AssistantEventKind.Action, "list_options", "Modules"));
            onEvent(new AssistantEvent(AssistantEventKind.Text, "Chat is "));
            onEvent(new AssistantEvent(AssistantEventKind.Text, "on."));
            return Task.FromResult(0);
        });
        assistant.IsOpen = true;

        assistant.Tool.ShouldBe(Claude);
        assistant.HasChoice.ShouldBeFalse();
        assistant.QuotaNote.ShouldBe("Runs Claude Code on your own account and quota.");
        assistant.Prompt = "Is chat on?";
        assistant.SendCommand.Execute(null);

        assistant.IsRunning.ShouldBeFalse();
        assistant.Messages.Count.ShouldBe(2);
        assistant.Messages[0].IsUser.ShouldBeTrue();
        var answer = assistant.Messages[1];
        answer.Text.ShouldBe("Chat is on.");
        answer.Actions.ShouldBe([new AssistantAction("list_options", "Modules")]);
        assistant.Prompt.ShouldBeEmpty();
        var request = requests.ShouldHaveSingleItem();
        request.AllowChanges.ShouldBeFalse();
        request.SessionId.ShouldBeNull();
        request.McpServer[^1].ShouldBe("mcp");

        // the next turn continues the conversation (no app is open: never with changes); a new conversation starts over
        assistant.AllowChanges = true;
        assistant.Prompt = "Turn it off.";
        assistant.SendCommand.Execute(null);
        requests[1].SessionId.ShouldBe("s1");
        requests[1].AllowChanges.ShouldBeFalse();
        assistant.NewConversationCommand.Execute(null);
        assistant.Messages.ShouldBeEmpty();
        assistant.Prompt = "Again";
        assistant.SendCommand.Execute(null);
        requests[2].SessionId.ShouldBeNull();
    });

    [Fact]
    public Task Several_tools_can_be_chosen() => TestApp.Ui(() =>
    {
        using var folder = new TempFolder();
        var main = Studio.Create(folder);
        var used = new List<string>();
        var assistant = Fake(main, [Claude, Codex], (tool, _, _, _) =>
        {
            used.Add(tool.Tool.Id);
            return Task.FromResult(0);
        });
        assistant.IsOpen = true;

        assistant.HasChoice.ShouldBeTrue();
        assistant.Tool = Codex;
        assistant.Prompt = "Hi";
        assistant.SendCommand.Execute(null);

        used.ShouldBe(["codex"]);
    });

    [Fact]
    public async Task Cancel_stops_the_run_and_says_so()
    {
        using var folder = new TempFolder();
        var main = await OnUi(() => Studio.Create(folder));
        var started = new TaskCompletionSource();
        var assistant = Fake(main, [Claude], async (_, _, _, cancellationToken) =>
        {
            started.SetResult();
            await Task.Delay(Timeout.Infinite, cancellationToken);
            return 0;
        });
        assistant.IsOpen = true;
        assistant.Prompt = "Long work";

        var sending = assistant.SendAsync();
        await started.Task;
        assistant.IsRunning.ShouldBeTrue();
        assistant.SendCommand.CanExecute(null).ShouldBeFalse();
        assistant.CancelCommand.Execute(null);
        await sending;

        assistant.IsRunning.ShouldBeFalse();
        assistant.Messages[1].Error.ShouldBe("Cancelled.");
        assistant.Messages[1].IsDone.ShouldBeTrue();
        assistant.Stop();
    }

    [Fact]
    public Task After_a_run_on_an_open_app_its_overview_is_read_again() => TestApp.Ui(() =>
    {
        using var folder = new TempFolder();
        var root = App(folder);
        var main = Studio.Create(folder);
        main.ShowApp(root);
        var before = main.Page.ShouldBeOfType<AppOverviewViewModel>();
        AssistantRequest? seen = null;
        var write = false;
        var assistant = Fake(main, [Claude], (_, request, _, _) =>
        {
            seen = request;
            if (write)
            {
                File.WriteAllText(Path.Combine(root, "src", "Shop.AppHost", "Sales.cs"), "// added");
            }

            return Task.FromResult(0);
        });
        assistant.IsOpen = true;
        assistant.ContextText.ShouldBe($"Works in {root}");

        // a turn that changed nothing leaves the overview as it is
        assistant.Prompt = "Which modules are there?";
        assistant.SendCommand.Execute(null);
        main.Page.ShouldBeSameAs(before);

        seen!.AllowChanges.ShouldBeFalse();
        seen.Server[^1].ShouldBe("--read-only");
        write = true;
        assistant.HasApp.ShouldBeTrue();
        assistant.AllowChanges = true;
        assistant.Prompt = "Add a module Sales";
        assistant.SendCommand.Execute(null);

        seen.AllowChanges.ShouldBeTrue();
        seen.Server.ShouldNotContain("--read-only");
        seen.WorkingDirectory.ShouldBe(root);
        seen.Context.ShouldBeNull();
        main.Page.ShouldBeOfType<AppOverviewViewModel>().ShouldNotBeSameAs(before);
        assistant.Messages.Count.ShouldBe(4, "the conversation stays with the same app");
    });

    [Fact]
    public async Task A_run_whose_app_is_no_longer_shown_does_not_bring_it_back()
    {
        using var folder = new TempFolder();
        var root = await OnUi(() => App(folder));
        var main = await OnUi(() => Studio.Create(folder));
        await TestApp.Ui(() => main.ShowApp(root));
        var release = new TaskCompletionSource();
        var assistant = Fake(main, [Claude], async (_, _, _, _) =>
        {
            await release.Task;
            File.WriteAllText(Path.Combine(root, "src", "Shop.AppHost", "Sales.cs"), "// added");
            return 0;
        });
        assistant.IsOpen = true;
        assistant.Prompt = "Add a module Sales";

        var sending = assistant.SendAsync();
        await TestApp.Ui(() => main.ShowApps());
        release.SetResult();
        await sending;

        main.Page.ShouldBeSameAs(main.Apps);
    }

    [Fact]
    public Task Changes_of_the_wizard_are_kept_or_dropped_as_the_user_says() => TestApp.Ui(() =>
    {
        using var folder = new TempFolder();
        var root = App(folder);
        var main = Studio.Create(folder);
        main.OpenApp(root);
        main.GoTo(main.Architecture);
        var assistant = Fake(main, [Claude], (_, _, _, _) =>
        {
            Directory.CreateDirectory(Path.Combine(root, ".coworkee"));
            File.WriteAllText(Path.Combine(root, ".coworkee", "app.json"), """{ "name": "Shop", "branding": { "title": "Shop Deluxe" } }""");
            return Task.FromResult(0);
        });
        assistant.IsOpen = true;
        main.HasUnsavedChanges.ShouldBeFalse();
        main.Option("chat").IsOn = !main.Option("chat").IsOn;
        var chat = main.Option("chat").IsOn;
        main.HasUnsavedChanges.ShouldBeTrue();

        assistant.Prompt = "Call it Shop Deluxe";
        assistant.SendCommand.Execute(null);

        assistant.HasPendingReload.ShouldBeTrue("the wizard holds changes of its own: Studio asks first");
        main.Option("chat").IsOn.ShouldBe(chat);
        assistant.KeepChangesCommand.Execute(null);
        assistant.HasPendingReload.ShouldBeFalse();
        main.Option("chat").IsOn.ShouldBe(chat);
        main.Option("title").Value.ShouldNotBe("Shop Deluxe");

        File.WriteAllText(Path.Combine(root, ".coworkee", "app.json"), """{ "name": "Shop", "branding": { "title": "Shop Deluxe 2" } }""");
        assistant.Prompt = "Again";
        assistant.SendCommand.Execute(null);
        assistant.ReloadAppCommand.Execute(null);
        assistant.HasPendingReload.ShouldBeFalse();
        main.Option("title").Value.ShouldBe("Shop Deluxe");
        main.Current.ShouldBe(main.Architecture);
        main.HasUnsavedChanges.ShouldBeFalse();
    });

    [Fact]
    public Task After_a_run_on_an_app_in_the_wizard_the_wizard_reads_it_again_on_the_same_step() => TestApp.Ui(() =>
    {
        using var folder = new TempFolder();
        var root = App(folder);
        var main = Studio.Create(folder);
        main.OpenApp(root);
        main.GoTo(main.Architecture);
        var assistant = Fake(main, [Claude], (_, _, _, _) =>
        {
            // what coworkee add would have written
            Directory.CreateDirectory(Path.Combine(root, ".coworkee"));
            File.WriteAllText(Path.Combine(root, ".coworkee", "app.json"), """{ "name": "Shop", "branding": { "title": "Shop Deluxe" } }""");
            return Task.FromResult(0);
        });
        assistant.IsOpen = true;

        assistant.Prompt = "Call it Shop Deluxe";
        assistant.SendCommand.Execute(null);

        main.ExistingApp.ShouldBe(root);
        main.Current.ShouldBe(main.Architecture);
        main.Option("title").Value.ShouldBe("Shop Deluxe");
    });

    [Fact]
    public Task While_a_new_app_is_designed_the_spec_goes_to_the_tool_and_the_spec_of_the_answer_comes_back() => TestApp.Ui(() =>
    {
        using var folder = new TempFolder();
        var main = Studio.Create(folder);
        main.Basics.Name = "Shop";
        var location = main.Basics.Location;
        AssistantRequest? seen = null;
        string? specSent = null;
        var assistant = Fake(main, [Claude], (_, request, onEvent, _) =>
        {
            seen = request;
            specSent = File.ReadAllText(Path.Combine(request.WorkingDirectory, "spec.json"));
            onEvent(new AssistantEvent(AssistantEventKind.Text, "Here it is:\n```json\n{ \"name\": \"Crm\", \"options\": { \"chat\": false } }\n```\n"));
            return Task.FromResult(0);
        });
        assistant.IsOpen = true;
        assistant.ContextText.ShouldBe("Helps to design the new app");
        assistant.HasApp.ShouldBeFalse();
        // designing never changes files or calls a Coworkee tool that writes (create_app), whatever the switch says
        assistant.AllowChanges = true;

        assistant.Prompt = "Make it a CRM without chat";
        assistant.SendCommand.Execute(null);

        var design = assistant.DesignFolder!;
        seen!.WorkingDirectory.ShouldBe(design);
        Path.GetFileName(design).ShouldStartWith("coworkee-studio-design-");
        Path.GetDirectoryName(design).ShouldBe(Path.GetTempPath().TrimEnd(Path.DirectorySeparatorChar));
        seen.AllowChanges.ShouldBeFalse();
        seen.Server[^1].ShouldBe("--read-only");
        seen.Context.ShouldBe(AssistantInstructions.Design);
        SpecJson.Read(specSent!).Name.ShouldBe("Shop");
        main.Basics.Name.ShouldBe("Crm");
        main.Basics.Location.ShouldBe(location);
        main.Option("chat").IsOn.ShouldBeFalse();
        assistant.Messages[1].Applied.ShouldBeTrue();

        // a folder of its own per conversation, gone with a new conversation and when Studio closes
        assistant.NewConversationCommand.Execute(null);
        Directory.Exists(design).ShouldBeFalse();
        assistant.DesignFolder.ShouldBeNull();
        assistant.Prompt = "Again";
        assistant.SendCommand.Execute(null);
        var next = assistant.DesignFolder!;
        next.ShouldNotBe(design);
        Directory.Exists(next).ShouldBeTrue();
        assistant.Stop();
        Directory.Exists(next).ShouldBeFalse();
    });

    [Fact]
    public async Task Closing_Studio_ends_a_running_tool_and_waits_for_it()
    {
        using var folder = new TempFolder();
        var main = await OnUi(() => Studio.Create(folder));
        var ended = new TaskCompletionSource();
        var assistant = Fake(main, [Claude], async (_, _, _, cancellationToken) =>
        {
            try
            {
                await Task.Delay(Timeout.Infinite, cancellationToken);
            }
            finally
            {
                // the runner kills the tool with its children and deletes its temp files here
                await Task.Delay(200, CancellationToken.None);
                ended.SetResult();
            }

            return 0;
        });
        assistant.IsOpen = true;
        assistant.Prompt = "Long work";

        var sending = assistant.SendAsync();
        var design = assistant.DesignFolder!;
        Directory.Exists(design).ShouldBeTrue();
        await assistant.StopAsync(TimeSpan.FromSeconds(10));

        ended.Task.IsCompleted.ShouldBeTrue("Studio waited for the tool to end");
        Directory.Exists(design).ShouldBeFalse();
        await sending;
        assistant.Messages[1].Error.ShouldBe("Cancelled.");
    }

    [Fact]
    public void Only_a_json_block_that_is_a_spec_is_taken()
    {
        AssistantViewModel.SpecOf("no block").ShouldBeNull();
        AssistantViewModel.SpecOf("```json\n{ \"options\": {} }\n```").ShouldBeNull();
        AssistantViewModel.SpecOf("```json\nnot json\n```").ShouldBeNull();
        AssistantViewModel.SpecOf("```json\n{ \"name\": \"A\" }\n```\nand\n```json\n{ \"name\": \"B\" }\n```")!.Name.ShouldBe("B");
    }

    [Fact]
    public Task Help_and_assistant_share_the_side() => TestApp.Ui(() =>
    {
        using var folder = new TempFolder();
        var main = Studio.Create(folder);
        var assistant = Fake(main, [Claude]);

        assistant.IsOpen = true;
        main.ShowHelp(null);
        assistant.IsOpen.ShouldBeFalse();
        assistant.IsOpen = true;
        main.IsHelpOpen.ShouldBeFalse();
    });

    private static AssistantViewModel Fake(MainViewModel main, IReadOnlyList<InstalledTool> installed, AssistantRun? run = null)
    {
        var assistant = main.Assistant;
        assistant.Detect = () => installed;
        assistant.Run = run ?? ((_, _, _, _) => Task.FromResult(0));
        assistant.Dispatch = action => action();
        return assistant;
    }

    private static async Task<T> OnUi<T>(Func<T> create)
    {
        T value = default!;
        await TestApp.Ui(() => value = create());
        return value;
    }

    private static string App(TempFolder folder)
    {
        var root = Directory.CreateDirectory(Path.Combine(folder.Path, "Shop")).FullName;
        File.WriteAllText(Path.Combine(root, "Shop.slnx"), "<Solution />");
        Directory.CreateDirectory(Path.Combine(root, "src", "Shop.AppHost"));
        File.WriteAllText(Path.Combine(root, "src", "Shop.AppHost", "AppHost.cs"), "builder.AddCoworkeeApp(\"shop\");\n");
        return root;
    }
}
