using System.CommandLine;
using Coworkee.Cli.Spec;
using Coworkee.Cli.Spec.Assistant;

namespace Coworkee.Cli.Commands;

/// <summary>
/// <c>coworkee assistant</c>: an installed AI coding tool (Claude Code, Codex, Gemini CLI) in its own terminal UI, in the app's folder, with
/// <c>coworkee mcp</c> attached for this session only and a short note on Coworkee. Runs on the user's own account and quota of the tool.
/// </summary>
internal static class AssistantCommand
{
    private static readonly Option<string?> Tool = new("--tool")
    {
        Description = $"The tool: {string.Join(", ", AssistantTool.All.Select(t => t.Id))}. Needed when several are installed and nobody can choose.",
    };

    public static Command Create() => new Command("assistant", "Start an installed AI coding tool (Claude Code, OpenAI Codex CLI or Gemini CLI) in this app with the Coworkee MCP server attached. It runs on your own account and quota of that tool.")
    {
        Tool,
    }.Handle((result, _) => RunAsync(result.GetValue(Tool), AssistantTool.Detect(), Terminal.IsInteractive ? Ask : null));

    /// <summary>The command of this CLI's MCP server.</summary>
    public static IReadOnlyList<string> McpServer => [.. Shell.Self, "mcp"];

    public static async Task<int> RunAsync(string? wanted, IReadOnlyList<InstalledTool> installed, Func<IReadOnlyList<InstalledTool>, InstalledTool?>? ask)
    {
        if (Choose(wanted, installed, ask, Console.Error) is not { } tool)
        {
            return 1;
        }

        var folder = ExistingApp.Root(Environment.CurrentDirectory) ?? Environment.CurrentDirectory;
        Console.WriteLine($"{tool.Tool.Name} in {folder}, with the Coworkee MCP server. It runs on your own account and quota of {tool.Tool.Name}.");
        return await StartAsync(tool, McpServer, folder, Console.Error);
    }

    /// <summary>The tool's terminal UI; when it can not start (a path it can not take, a missing program) a message on <paramref name="error"/> and 1, never a stack trace.</summary>
    public static async Task<int> StartAsync(InstalledTool tool, IReadOnlyList<string> mcpServer, string folder, TextWriter error)
    {
        try
        {
            return await AssistantRunner.RunInteractiveAsync(tool, mcpServer, folder);
        }
        catch (Exception exception) when (exception is ArgumentException or System.ComponentModel.Win32Exception or IOException or UnauthorizedAccessException)
        {
            error.WriteLine($"{tool.Tool.Name} could not start: {exception.Message}");
            return 1;
        }
    }

    /// <summary>The tool to start, or null with the reason on <paramref name="error"/>: none installed, an unknown or missing <c>--tool</c>, several without a choice.</summary>
    public static InstalledTool? Choose(string? wanted, IReadOnlyList<InstalledTool> installed, Func<IReadOnlyList<InstalledTool>, InstalledTool?>? ask, TextWriter error)
    {
        if (installed.Count == 0)
        {
            error.WriteLine("No AI coding tool is installed. Install one of them, then run coworkee assistant again:");
            WriteInstallHints(error);
            return null;
        }

        if (wanted is not null)
        {
            if (installed.FirstOrDefault(t => string.Equals(t.Tool.Id, wanted, StringComparison.OrdinalIgnoreCase)) is { } match)
            {
                return match;
            }

            error.WriteLine(AssistantTool.Find(wanted) is { } known
                ? $"{known.Name} is not installed ({known.InstallUrl}). Installed: {string.Join(", ", installed.Select(t => t.Tool.Id))}."
                : $"Unknown tool {wanted}. Known: {string.Join(", ", AssistantTool.All.Select(t => t.Id))}.");
            return null;
        }

        if (installed.Count == 1)
        {
            return installed[0];
        }

        if (ask?.Invoke(installed) is { } chosen)
        {
            return chosen;
        }

        error.WriteLine($"Several AI coding tools are installed: {string.Join(", ", installed.Select(t => t.Tool.Id))}. Choose one with --tool.");
        return null;
    }

    public static void WriteInstallHints(TextWriter output)
    {
        foreach (var tool in AssistantTool.All)
        {
            output.WriteLine($"  {tool.Name,-18} {tool.InstallUrl}");
        }
    }

    private static InstalledTool? Ask(IReadOnlyList<InstalledTool> installed)
    {
        Console.WriteLine("Which AI coding tool?");
        for (var i = 0; i < installed.Count; i++)
        {
            Console.WriteLine($"  {i + 1}  {installed[i].Tool.Name}");
        }

        Console.Write("> ");
        return int.TryParse(Console.ReadLine(), out var number) && number >= 1 && number <= installed.Count ? installed[number - 1] : null;
    }
}
