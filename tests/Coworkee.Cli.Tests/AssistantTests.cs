using System.Text.Json.Nodes;
using Coworkee.Cli.Commands;
using Coworkee.Cli.Spec.Assistant;

namespace Coworkee.Cli.Tests;

/// <summary>The assistant without any real AI tool: detection with fake programs, the arguments per tool, the stream parsers with recorded lines.</summary>
public sealed class AssistantTests
{
    private static readonly string[] Mcp = ["C:/tools/coworkee.exe", "mcp"];

    private static AssistantRequest Request(bool allowChanges = false, string? session = null) =>
        new("What options are there?", "C:/apps/Shop", Mcp, allowChanges, session);

    [Fact]
    public void Detection_finds_the_tools_on_the_path_and_in_the_usual_folders_with_the_windows_extensions()
    {
        using var temp = new TempFolder();
        var onPath = Directory.CreateDirectory(Path.Combine(temp.Path, "bin")).FullName;
        var npm = Directory.CreateDirectory(Path.Combine(temp.Path, "npm")).FullName;
        File.WriteAllText(Path.Combine(onPath, "claude.exe"), string.Empty);
        File.WriteAllText(Path.Combine(npm, "gemini.cmd"), string.Empty);
        File.WriteAllText(Path.Combine(npm, "codex"), string.Empty);

        var windows = AssistantTool.Detect(onPath + Path.PathSeparator + Path.Combine(temp.Path, "missing"), [npm], windows: true);

        windows.Select(t => t.Tool.Id).ShouldBe(["claude", "gemini"]);
        windows[0].Path.ShouldBe(Path.Combine(onPath, "claude.exe"));
        windows[1].Path.ShouldBe(Path.Combine(npm, "gemini.cmd"));
        // elsewhere a tool is the file without extension
        AssistantTool.Detect(null, [npm, onPath], windows: false).Select(t => t.Tool.Id).ShouldBe(["codex"]);
        AssistantTool.Detect(string.Empty, [], windows: true).ShouldBeEmpty();
    }

    [Fact]
    public void Claude_reads_and_calls_the_coworkee_tools_only_unless_changes_are_allowed_and_never_skips_the_permissions()
    {
        using var temp = new TempFolder();
        var read = AssistantTool.Claude.Adapter.Headless(Request(), temp.Path);
        var change = AssistantTool.Claude.Adapter.Headless(Request(allowChanges: true, session: "abc"), temp.Path);

        read.Arguments.Take(5).ShouldBe(["-p", "--output-format", "stream-json", "--verbose", "--include-partial-messages"]);
        Value(read, "--allowedTools").ShouldBe("mcp__coworkee,Read,Glob,Grep");
        Value(read, "--permission-mode").ShouldBe("dontAsk");
        read.Arguments.ShouldContain("--strict-mcp-config");
        read.Arguments.ShouldNotContain("--resume");
        Value(change, "--allowedTools").ShouldBe("mcp__coworkee,Read,Glob,Grep,Edit,Write,Bash(dotnet *),Bash(coworkee *)");
        Value(change, "--permission-mode").ShouldBe("acceptEdits");
        Value(change, "--resume").ShouldBe("abc");
        // the prompt goes to standard input, not into an argument
        read.Input.ShouldBe("What options are there?");
        Value(read, "--append-system-prompt").ShouldContain("search_docs");

        var config = JsonNode.Parse(read.Files[Value(read, "--mcp-config")])!["mcpServers"]!["coworkee"]!;
        config["command"]!.GetValue<string>().ShouldBe("C:/tools/coworkee.exe");
        // without changes the server offers only its reading tools: mcp__coworkee then allows no tool that writes
        config["args"]!.AsArray().Select(a => a!.GetValue<string>()).ShouldBe(["mcp", "--read-only"]);
        JsonNode.Parse(change.Files[Value(change, "--mcp-config")])!["mcpServers"]!["coworkee"]!["args"]!.AsArray().Select(a => a!.GetValue<string>()).ShouldBe(["mcp"]);
        Value(read, "--mcp-config").ShouldStartWith(temp.Path);
        NoBlanketBypass(read, change, AssistantTool.Claude.Adapter.Interactive(Mcp, temp.Path));
    }

    [Fact]
    public void Codex_runs_read_only_or_in_the_workspace_with_the_server_as_overrides_for_this_run()
    {
        using var temp = new TempFolder();
        var read = AssistantTool.Codex.Adapter.Headless(Request(), temp.Path);
        var change = AssistantTool.Codex.Adapter.Headless(Request(allowChanges: true, session: "0199a213"), temp.Path);

        read.Arguments.Take(3).ShouldBe(["exec", "--json", "--skip-git-repo-check"]);
        Value(read, "--sandbox").ShouldBe("read-only");
        Value(change, "--sandbox").ShouldBe("workspace-write");
        read.Arguments[^1].ShouldBe("-");
        read.Arguments.ShouldNotContain("resume");
        change.Arguments.TakeLast(3).ShouldBe(["resume", "0199a213", "-"]);
        read.Arguments.ShouldContain("mcp_servers.coworkee.command='C:/tools/coworkee.exe'");
        read.Arguments.ShouldContain("mcp_servers.coworkee.args=['mcp', '--read-only']");
        change.Arguments.ShouldContain("mcp_servers.coworkee.args=['mcp']");
        read.Arguments.ShouldContain("mcp_servers.coworkee.default_tools_approval_mode='approve'");
        read.Arguments.ShouldContain(a => a.StartsWith("developer_instructions='You work on a Coworkee app", StringComparison.Ordinal));
        read.Input.ShouldBe("What options are there?");
        read.Files.ShouldBeEmpty();
        // an apostrophe (C:\Users\O'Neil) or a line break: a multi-line literal string, still without quotes for cmd.exe
        CodexAdapter.Literal(@"C:\Users\O'Neil\coworkee.exe").ShouldBe(@"'''C:\Users\O'Neil\coworkee.exe'''");
        CodexAdapter.Literal("a\nb").ShouldBe("'''a\nb'''");
        CodexAdapter.Literal("ends with ''").ShouldBe("'''ends with '''''");
        Should.Throw<ArgumentException>(() => CodexAdapter.Literal("three '''"));
        Should.Throw<ArgumentException>(() => CodexAdapter.Literal("\nfirst"));
        NoBlanketBypass(read, change, AssistantTool.Codex.Adapter.Interactive(Mcp, temp.Path));
    }

    [Fact]
    public void Gemini_gets_the_server_from_a_copy_of_the_system_settings_and_the_instructions_with_the_first_prompt()
    {
        using var temp = new TempFolder();
        var system = Path.Combine(temp.Path, "system.json");
        File.WriteAllText(system, """
            // set by the administrator
            { "security": { "auth": { "enforcedType": "oauth-personal" } }, "mcpServers": { "corp": { "command": "corp-mcp" } }, }
            """);
        var adapter = new GeminiAdapter { SystemSettings = system };
        var work = Directory.CreateDirectory(Path.Combine(temp.Path, "run")).FullName;

        var read = adapter.Headless(Request(), work);
        var change = adapter.Headless(Request(allowChanges: true, session: "a1b2"), work);

        Value(read, "--output-format").ShouldBe("stream-json");
        Value(read, "--allowed-mcp-server-names").ShouldBe("coworkee");
        Value(read, "--approval-mode").ShouldBe("default");
        Value(change, "--approval-mode").ShouldBe("auto_edit");
        Value(change, "--resume").ShouldBe("a1b2");
        read.Input!.ShouldStartWith("You work on a Coworkee app");
        read.Input.ShouldEndWith("What options are there?");
        change.Input.ShouldBe("What options are there?");

        var settingsFile = read.Environment[GeminiAdapter.SettingsVariable];
        settingsFile.ShouldStartWith(work);
        var settings = JsonNode.Parse(read.Files[settingsFile])!;
        settings["security"]!["auth"]!["enforcedType"]!.GetValue<string>().ShouldBe("oauth-personal");
        settings["mcpServers"]!["corp"]!["command"]!.GetValue<string>().ShouldBe("corp-mcp");
        settings["mcpServers"]!["coworkee"]!["trust"]!.GetValue<bool>().ShouldBeTrue();
        // trusted, so without changes the server offers only its reading tools
        settings["mcpServers"]!["coworkee"]!["args"]!.AsArray().Select(a => a!.GetValue<string>()).ShouldBe(["mcp", "--read-only"]);
        JsonNode.Parse(change.Files[change.Environment[GeminiAdapter.SettingsVariable]])!["mcpServers"]!["coworkee"]!["args"]!.AsArray()
            .Select(a => a!.GetValue<string>()).ShouldBe(["mcp"]);
        File.Exists(settingsFile).ShouldBeFalse("nothing is written before the run");
        NoBlanketBypass(read, change, adapter.Interactive(Mcp, work));
    }

    [Fact]
    public void The_claude_stream_gives_the_session_the_text_the_coworkee_tool_calls_and_the_denials()
    {
        string[] lines =
        [
            """{"type":"system","subtype":"init","session_id":"5f1c","tools":["Read","mcp__coworkee__list_options"],"mcp_servers":[{"name":"coworkee","status":"connected"}]}""",
            """{"type":"stream_event","event":{"type":"content_block_delta","index":0,"delta":{"type":"text_delta","text":"Let me "}}}""",
            """{"type":"stream_event","event":{"type":"content_block_delta","index":0,"delta":{"type":"text_delta","text":"look."}}}""",
            """{"type":"assistant","message":{"content":[{"type":"tool_use","id":"t0","name":"ToolSearch","input":{"query":"select:mcp__coworkee__list_options"}}]},"parent_tool_use_id":null}""",
            """{"type":"assistant","message":{"content":[{"type":"text","text":"Let me look."},{"type":"tool_use","id":"t1","name":"mcp__coworkee__list_options","input":{"group":"Modules"}}]},"parent_tool_use_id":null}""",
            """{"type":"assistant","message":{"content":[{"type":"tool_use","id":"t2","name":"Read","input":{"file_path":"C:/apps/Shop/AGENTS.md"}}]},"parent_tool_use_id":"t9"}""",
            """{"type":"user","message":{"content":[{"type":"tool_result","tool_use_id":"t1","content":"..."}]}}""",
            "not json",
            """{"type":"result","subtype":"success","is_error":false,"result":"Done.","session_id":"5f1c","permission_denials":[{"tool_name":"Edit","tool_use_id":"t3","tool_input":{"file_path":"src/A.cs"}}]}""",
        ];

        Events(AssistantTool.Claude.Adapter, lines).ShouldBe(
        [
            new AssistantEvent(AssistantEventKind.Session, "5f1c"),
            new AssistantEvent(AssistantEventKind.Text, "Let me "),
            new AssistantEvent(AssistantEventKind.Text, "look."),
            new AssistantEvent(AssistantEventKind.Action, "list_options", "Modules"),
            new AssistantEvent(AssistantEventKind.Error, "Not allowed: Edit", "src/A.cs"),
        ]);
        Events(AssistantTool.Claude.Adapter, ["""{"type":"result","subtype":"error_during_execution","is_error":true}"""])
            .ShouldBe([new AssistantEvent(AssistantEventKind.Error, "error_during_execution")]);
    }

    [Fact]
    public void The_codex_stream_gives_the_thread_the_messages_and_the_calls()
    {
        string[] lines =
        [
            """{"type":"thread.started","thread_id":"0199a213-81c0-7800-8aa1-bbab2a035a53"}""",
            """{"type":"turn.started"}""",
            """{"type":"item.started","item":{"id":"item_0","type":"mcp_tool_call","server":"coworkee","tool":"list_options","arguments":{"group":"Modules"},"status":"in_progress"}}""",
            """{"type":"item.completed","item":{"id":"item_0","type":"mcp_tool_call","server":"coworkee","tool":"list_options","status":"completed"}}""",
            """{"type":"item.started","item":{"id":"item_1","type":"command_execution","command":"bash -lc ls","status":"in_progress"}}""",
            """{"type":"item.completed","item":{"id":"item_2","type":"file_change","changes":[{"path":"src/A.cs","kind":"update"}],"status":"completed"}}""",
            """{"type":"item.completed","item":{"id":"item_3","type":"agent_message","text":"The app has chat."}}""",
            """{"type":"turn.completed","usage":{"input_tokens":24763,"cached_input_tokens":24448,"output_tokens":122}}""",
        ];

        Events(AssistantTool.Codex.Adapter, lines).ShouldBe(
        [
            new AssistantEvent(AssistantEventKind.Session, "0199a213-81c0-7800-8aa1-bbab2a035a53"),
            new AssistantEvent(AssistantEventKind.Action, "list_options", "Modules"),
            new AssistantEvent(AssistantEventKind.Action, "command", "bash -lc ls"),
            new AssistantEvent(AssistantEventKind.Action, "update", "src/A.cs"),
            new AssistantEvent(AssistantEventKind.Text, "The app has chat.\n\n"),
        ]);
        Events(AssistantTool.Codex.Adapter, ["""{"type":"turn.failed","error":{"message":"usage limit"}}"""])
            .ShouldBe([new AssistantEvent(AssistantEventKind.Error, "usage limit")]);
    }

    [Fact]
    public void The_gemini_stream_gives_the_session_the_chunks_and_the_calls()
    {
        string[] lines =
        [
            """{"type":"init","timestamp":"2026-12-17T10:00:00Z","session_id":"a1b2c3d4","model":"auto"}""",
            """{"type":"message","role":"user","content":"What options are there?"}""",
            """{"type":"tool_use","tool_name":"list_options","tool_id":"t1","parameters":{"group":"Modules"}}""",
            """{"type":"tool_result","tool_id":"t1","status":"success","output":"..."}""",
            """{"type":"message","role":"assistant","content":"Chat is ","delta":true}""",
            """{"type":"message","role":"assistant","content":"on.","delta":true}""",
            """{"type":"error","severity":"warning","message":"loop detected"}""",
            """{"type":"result","status":"success","stats":{"total_tokens":1200}}""",
        ];

        Events(AssistantTool.Gemini.Adapter, lines).ShouldBe(
        [
            new AssistantEvent(AssistantEventKind.Session, "a1b2c3d4"),
            new AssistantEvent(AssistantEventKind.Action, "list_options", "Modules"),
            new AssistantEvent(AssistantEventKind.Text, "Chat is "),
            new AssistantEvent(AssistantEventKind.Text, "on."),
        ]);
    }

    [Fact]
    public void Cmd_files_run_through_cmd_with_every_argument_quoted()
    {
        var start = AssistantRunner.Start(@"C:\npm\gemini.cmd", ["--resume", "a&b", @"C:\temp\"], "C:/apps", windows: true);

        start.FileName.ShouldEndWith("cmd.exe", Case.Insensitive);
        start.Arguments.ShouldBe("""/d /s /c ""C:\npm\gemini.cmd" "--resume" "a&b" "C:\temp\\"" """.TrimEnd());
        Should.Throw<ArgumentException>(() => AssistantRunner.CmdQuote("50%"));
        Should.Throw<ArgumentException>(() => AssistantRunner.CmdQuote("say \"hi\""));
        AssistantRunner.Start("/usr/bin/claude", ["-p", "a&b"], "/apps", windows: false).ArgumentList.ShouldBe(["-p", "a&b"]);
    }

    [Fact]
    public async Task A_run_streams_the_events_of_a_fake_tool_and_reports_its_failure()
    {
        using var temp = new TempFolder();
        var recorded = Path.Combine(temp.Path, "lines.jsonl");
        File.WriteAllLines(recorded,
        [
            """{"type":"system","subtype":"init","session_id":"s1"}""",
            """{"type":"stream_event","event":{"delta":{"type":"text_delta","text":"Hello"}}}""",
        ]);
        var program = FakeTool(temp.Path, recorded, exitCode: 3);
        var events = new List<AssistantEvent>();

        var exit = await AssistantRunner.RunAsync(new InstalledTool(AssistantTool.Claude, program), Request() with { WorkingDirectory = temp.Path }, events.Add, CancellationToken.None);

        exit.ShouldBe(3);
        events.Take(2).ShouldBe([new AssistantEvent(AssistantEventKind.Session, "s1"), new AssistantEvent(AssistantEventKind.Text, "Hello")]);
        events[2].Kind.ShouldBe(AssistantEventKind.Error);
        events[2].Text.ShouldContain("broken");
    }

    [Fact]
    public async Task A_run_whose_events_can_not_be_taken_ends_the_tool()
    {
        using var temp = new TempFolder();
        var recorded = Path.Combine(temp.Path, "lines.jsonl");
        File.WriteAllLines(recorded, ["""{"type":"system","subtype":"init","session_id":"s1"}"""]);
        var program = FakeTool(temp.Path, recorded, exitCode: 0, waitSeconds: 60);
        var watch = System.Diagnostics.Stopwatch.StartNew();

        await Should.ThrowAsync<InvalidOperationException>(() => AssistantRunner.RunAsync(new InstalledTool(AssistantTool.Claude, program),
            Request() with { WorkingDirectory = temp.Path }, _ => throw new InvalidOperationException("the window is gone"), CancellationToken.None));

        watch.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(30), "the tool was killed, not waited for");
    }

    [Fact]
    public async Task The_assistant_command_says_why_a_tool_can_not_start_without_a_stack_trace()
    {
        using var temp = new TempFolder();
        var error = new StringWriter();

        (await AssistantCommand.StartAsync(new InstalledTool(AssistantTool.Codex, Path.Combine(temp.Path, "missing", "codex.exe")), ["coworkee", "mcp"], temp.Path, error)).ShouldBe(1);
        (await AssistantCommand.StartAsync(new InstalledTool(AssistantTool.Codex, Path.Combine(temp.Path, "codex.exe")), ["coworkee", "mcp", "three '''"], temp.Path, error)).ShouldBe(1);

        error.ToString().ShouldContain("OpenAI Codex CLI could not start:");
        error.ToString().ShouldContain("three '''");
        error.ToString().ShouldNotContain("   at ");
    }

    [Fact]
    public void The_assistant_command_without_a_tool_explains_how_to_install_one()
    {
        var error = new StringWriter();

        AssistantCommand.Choose(null, [], null, error).ShouldBeNull();

        error.ToString().ShouldContain("No AI coding tool is installed");
        foreach (var tool in AssistantTool.All)
        {
            error.ToString().ShouldContain(tool.InstallUrl);
        }
    }

    [Fact]
    public async Task The_assistant_command_exits_with_an_error_when_no_tool_is_installed()
    {
        (await AssistantCommand.RunAsync(null, [], null)).ShouldBe(1);
    }

    [Fact]
    public void The_assistant_command_takes_the_only_tool_the_chosen_one_or_asks()
    {
        var claude = new InstalledTool(AssistantTool.Claude, "claude");
        var codex = new InstalledTool(AssistantTool.Codex, "codex");
        var error = new StringWriter();

        AssistantCommand.Choose(null, [claude], null, error).ShouldBe(claude);
        AssistantCommand.Choose("CODEX", [claude, codex], null, error).ShouldBe(codex);
        AssistantCommand.Choose(null, [claude, codex], tools => tools[1], error).ShouldBe(codex);
        AssistantCommand.Choose(null, [claude, codex], null, error).ShouldBeNull();
        error.ToString().ShouldContain("Choose one with --tool");
        AssistantCommand.Choose("gemini", [claude], null, error).ShouldBeNull();
        error.ToString().ShouldContain("Gemini CLI is not installed");
        AssistantCommand.Choose("copilot", [claude], null, error).ShouldBeNull();
        error.ToString().ShouldContain("Unknown tool copilot");
    }

    private static string Value(AssistantLaunch launch, string name) => launch.Arguments[launch.Arguments.ToList().IndexOf(name) + 1];

    private static IReadOnlyList<AssistantEvent> Events(IAssistantAdapter adapter, IEnumerable<string> lines) => [.. lines.SelectMany(adapter.Parse)];

    // switches that turn the tool's own permission checks off as a whole
    private static void NoBlanketBypass(params AssistantLaunch[] launches)
    {
        foreach (var arg in launches.SelectMany(l => l.Arguments))
        {
            arg.ShouldNotContain("dangerously", Case.Insensitive);
            arg.ShouldNotContain("bypassPermissions", Case.Insensitive);
            arg.ShouldNotContain("yolo", Case.Insensitive);
            arg.ShouldNotContain("danger-full-access", Case.Insensitive);
            arg.ShouldNotContain("--full-auto", Case.Insensitive);
        }
    }

    // a script that prints the recorded lines, waits, then fails
    private static string FakeTool(string folder, string recorded, int exitCode, int waitSeconds = 0)
    {
        if (OperatingSystem.IsWindows())
        {
            var cmd = Path.Combine(folder, "claude.cmd");
            var wait = waitSeconds > 0 ? $"ping -n {waitSeconds} 127.0.0.1 > nul\r\n" : string.Empty;
            File.WriteAllText(cmd, $"@echo off\r\nmore > nul\r\ntype \"{recorded}\"\r\n{wait}echo broken 1>&2\r\nexit /b {exitCode}\r\n");
            return cmd;
        }

        var script = Path.Combine(folder, "claude");
        File.WriteAllText(script, $"#!/bin/sh\ncat > /dev/null\ncat '{recorded}'\n{(waitSeconds > 0 ? $"sleep {waitSeconds}\n" : string.Empty)}echo broken >&2\nexit {exitCode}\n");
        File.SetUnixFileMode(script, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        return script;
    }
}
