using Coworkee.Cli.Spec.Assistant;

namespace Coworkee.Cli;

/// <summary>Bare <c>coworkee</c> at a terminal: the logo and the main commands to pick from. Without a person at the terminal the help stays (CliApp).</summary>
internal static class Menu
{
    /// <summary>The entries: text, then the arguments it runs (null: asks for the app's name first).</summary>
    public static IReadOnlyList<(string Text, string[]? Args)> Entries(IReadOnlyList<InstalledTool> installed) =>
    [
        (installed.Count switch
        {
            0 => "Assistant (no AI coding tool installed yet)",
            1 => $"Assistant with {installed[0].Tool.Name}",
            _ => $"Assistant ({string.Join(", ", installed.Select(t => t.Tool.Name))})",
        }, ["assistant"]),
        ("New app", null),
        ("Run the app in this folder", ["run"]),
        ("Coworkee Studio", ["ui"]),
        ("Help", ["--help"]),
    ];

    /// <summary>The arguments of the chosen entry; null when the user leaves (Enter, q).</summary>
    public static string[]? Ask(TextReader input, TextWriter output, IReadOnlyList<InstalledTool> installed)
    {
        var entries = Entries(installed);
        output.WriteLine();
        for (var i = 0; i < entries.Count; i++)
        {
            output.WriteLine($"  {i + 1}  {entries[i].Text}");
        }

        output.WriteLine();
        output.Write("Choose a number (Enter to quit): ");
        if (!int.TryParse(input.ReadLine(), out var number) || number < 1 || number > entries.Count)
        {
            return null;
        }

        if (entries[number - 1].Args is { } args)
        {
            return args;
        }

        output.Write("Name of the app: ");
        return input.ReadLine()?.Trim() is { Length: > 0 } name ? ["new", name] : null;
    }
}
