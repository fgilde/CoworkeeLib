using System.CommandLine;
using System.Globalization;
using Coworkee.Cli.Ide;
using Coworkee.Cli.Spec.Localization;
using Coworkee.Ide;

namespace Coworkee.Cli.Commands;

/// <summary>Hosts the UI of the Visual Studio and Rider extensions for one solution; the IDE shells start it and talk to it over stdin/stdout.</summary>
internal static class IdeCommand
{
    private static readonly Option<string> SolutionFolder = new("--solution") { Description = "Folder of the Coworkee solution (default: the current folder).", DefaultValueFactory = _ => Environment.CurrentDirectory };
    private static readonly Option<int?> Parent = new("--parent") { Description = "Process id of the IDE; the host ends when it exits." };
    // the allowed values once: Create runs for every parser, and tests build parsers in parallel
    private static readonly Option<string> Theme = new Option<string>("--theme") { Description = "Colour mode of the IDE.", DefaultValueFactory = _ => "dark" }.AcceptOnlyFromAmong("dark", "light");
    private static readonly Option<string?> Accent = new("--accent") { Description = "Accent colour of the IDE (#rrggbb)." };
    private static readonly Option<string?> Background = new("--background") { Description = "Background colour of the IDE (#rrggbb)." };
    private static readonly Option<string?> Foreground = new("--foreground") { Description = "Text colour of the IDE (#rrggbb)." };
    private static readonly Option<string?> Font = new("--font") { Description = "Font family of the IDE." };
    // a string read invariant: Rider sends 9.8, which a German culture would read as 98
    private static readonly Option<string?> FontSize = new("--font-size") { Description = "Font size of the IDE in points." };
    private static readonly Option<string?> Language = new("--lang") { Description = "Language of the UI (en, de, fr, es, it, nl, pl, pt; default: the system's)." };

    public static Command Create()
    {
        var command = new Command("ide", "Host the UI of the Visual Studio and Rider extensions for a solution on 127.0.0.1; prints its url as the first JSON line. Started by the IDE extensions.")
        {
            SolutionFolder, Parent, Theme, Accent, Background, Foreground, Font, FontSize, Language,
        };
        return command.Handle(async (result, cancellationToken) =>
        {
            // stdout carries only protocol lines: everything else the process prints goes to stderr
            var protocol = new StreamWriter(Console.OpenStandardOutput()) { AutoFlush = true };
            Console.SetOut(Console.Error);
            return await RunAsync(Options(result), Console.In, protocol, cancellationToken);
        });
    }

    public static IdeOptions Options(ParseResult result) => new(
        result.GetValue(SolutionFolder)!,
        result.GetValue(Parent),
        new IdeTheme(result.GetValue(Theme) != "light", result.GetValue(Accent), result.GetValue(Background), result.GetValue(Foreground), result.GetValue(Font), Points(result.GetValue(FontSize))),
        Translations.Supported(result.GetValue(Language)) ?? Translations.Supported(CultureInfo.CurrentUICulture.TwoLetterISOLanguageName) ?? "en");

    /// <summary>The font size in points, with a dot whatever the culture; anything else leaves the default size.</summary>
    public static double? Points(string? value) =>
        double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var size) && size > 0 ? size : null;

    /// <summary>Runs the host for the solution around <see cref="IdeOptions.Solution"/>; not a solution: a message on stderr, exit 1, no url line.</summary>
    public static async Task<int> RunAsync(IdeOptions options, TextReader input, TextWriter protocol, CancellationToken cancellationToken)
    {
        Solution solution;
        try
        {
            solution = Solution.Find(options.Solution);
        }
        catch (CliException exception)
        {
            await Console.Error.WriteLineAsync(exception.Message);
            return 1;
        }

        return await IdeHost.RunAsync(options with { Solution = solution.Root }, new IdeBackend(solution), input, protocol, cancellationToken);
    }
}
