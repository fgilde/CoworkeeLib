namespace Coworkee.Cli.Spec.Assistant;

/// <summary>An AI coding tool the assistant can use: its command, where to get it and its adapter.</summary>
public sealed record AssistantTool(string Id, string Name, string Command, string InstallUrl, IAssistantAdapter Adapter)
{
    public static AssistantTool Claude { get; } = new("claude", "Claude Code", "claude", "https://code.claude.com/docs/en/setup", new ClaudeAdapter());

    public static AssistantTool Codex { get; } = new("codex", "OpenAI Codex CLI", "codex", "https://developers.openai.com/codex/cli", new CodexAdapter());

    public static AssistantTool Gemini { get; } = new("gemini", "Gemini CLI", "gemini", "https://geminicli.com/docs/get-started/installation/", new GeminiAdapter());

    public static IReadOnlyList<AssistantTool> All { get; } = [Claude, Codex, Gemini];

    public static AssistantTool? Find(string? id) => All.FirstOrDefault(t => string.Equals(t.Id, id, StringComparison.OrdinalIgnoreCase));

    // ponytail: the tools are found by their file, not by asking them (no --version call); a broken install shows when it runs
    /// <summary>The tools installed on this machine: on the PATH, else in the folders their installers use.</summary>
    public static IReadOnlyList<InstalledTool> Detect() => Detect(Environment.GetEnvironmentVariable("PATH"), UsualFolders(), OperatingSystem.IsWindows());

    /// <summary>The tools in the folders of <paramref name="path"/>, then in <paramref name="folders"/>; on Windows as .exe, .cmd or .bat.</summary>
    public static IReadOnlyList<InstalledTool> Detect(string? path, IEnumerable<string> folders, bool windows)
    {
        var all = (path ?? string.Empty).Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Concat(folders).Where(f => f.Length > 0).ToList();
        string[] extensions = windows ? [".exe", ".cmd", ".bat"] : [string.Empty];
        var found = new List<InstalledTool>();
        foreach (var tool in All)
        {
            var file = all.SelectMany(folder => extensions.Select(extension => Combine(folder, tool.Command + extension))).FirstOrDefault(File.Exists);
            if (file is not null)
            {
                found.Add(new InstalledTool(tool, file));
            }
        }

        return found;
    }

    /// <summary>Where the installers put the tools when their folder is not on the PATH (a desktop app on macOS does not get the shell's PATH).</summary>
    public static IEnumerable<string> UsualFolders()
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        yield return Path.Combine(home, ".local", "bin");
        yield return Path.Combine(home, ".claude", "local");
        yield return Path.Combine(home, ".npm-global", "bin");
        yield return Path.Combine(home, ".volta", "bin");
        yield return Path.Combine(home, ".bun", "bin");
        if (OperatingSystem.IsWindows())
        {
            yield return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "npm");
        }
        else
        {
            yield return "/opt/homebrew/bin";
            yield return "/usr/local/bin";
        }
    }

    private static string Combine(string folder, string file)
    {
        try
        {
            return Path.Combine(folder, file);
        }
        catch (ArgumentException)
        {
            // a PATH entry with characters a path can not have
            return string.Empty;
        }
    }
}

/// <summary>A tool found on this machine, with the file that starts it.</summary>
public sealed record InstalledTool(AssistantTool Tool, string Path);
