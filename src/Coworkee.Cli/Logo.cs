using System.Text;

namespace Coworkee.Cli;

/// <summary>
/// The Coworkee icon as block art (two pixels per character, ▀ and ▄), in color when the terminal can; only for people at a terminal:
/// never with redirected output, in CI, for <c>coworkee mcp</c> or machine-readable output (<see cref="Shows"/>).
/// </summary>
internal static class Logo
{
    // the icon at 20 and 10 pixels (assets/icon.png), one letter per pixel, '.' transparent
    private static readonly string[] Large =
    [
        "......iiiiiicccccccc",
        ".....iiiiiiiiiccccci",
        "...eiiiiiiiiiiiiccc.",
        "..eiiiiiiiiiiiiiicc.",
        ".eiiiiiiiiiiiiiiif..",
        ".eiiiiee.....ffffff.",
        "eiieie........ffffc.",
        "eieeee..........fff.",
        "eeeee...............",
        "eeeee...............",
        "eeeee...............",
        "eeeee...............",
        "eeeeee.........dddd.",
        "eeeeek........dddgg.",
        ".eeeekke.....dddddd.",
        ".eeeekkkkkkggggggd..",
        "..eeekkkkkkkkkkkkaa.",
        "...eekkkkkkkkkkkaaa.",
        ".....ekkkkkkkkkaaaag",
        "......eekkkkaaaaaaaa",
    ];

    private static readonly string[] Small =
    [
        "...icccccc",
        ".iccccccc.",
        ".iii..fff.",
        "iie.....f.",
        "ie........",
        "ee........",
        "eee....ddd",
        ".eee..ddd.",
        ".ekkkkkkaa",
        "...ekkkaaa",
    ];

    private static readonly Dictionary<char, (int R, int G, int B)> Colors = new()
    {
        ['a'] = (0xeb, 0x6c, 0xf2), ['c'] = (0xf9, 0xe4, 0x47), ['d'] = (0x4b, 0x52, 0xcf), ['e'] = (0xe0, 0x48, 0x60),
        ['f'] = (0x6a, 0xbf, 0x53), ['g'] = (0xa6, 0x4c, 0xce), ['i'] = (0xef, 0xa4, 0x36), ['k'] = (0xdb, 0x36, 0xa9),
    };

    /// <summary>Terminals narrower than this get the small logo.</summary>
    public const int NarrowWidth = 60;

    /// <summary>
    /// Whether the logo goes to <paramref name="output"/>: only the console itself, not redirected, not in CI, and not for
    /// <c>coworkee mcp</c> or <c>--json</c>.
    /// </summary>
    public static bool Shows(TextWriter output, IReadOnlyList<string> args) =>
        ReferenceEquals(output, Console.Out) && !Console.IsOutputRedirected && Terminal.IsPerson
        && !args.Contains("mcp") && !args.Any(a => a.StartsWith("--json", StringComparison.Ordinal));

    /// <summary>The logo with the version beside it, for a terminal of <paramref name="width"/> columns.</summary>
    public static string Render(int width, bool color, string version)
    {
        var small = width < NarrowWidth;
        var pixels = small ? Small : Large;
        string[] text = small
            ? [string.Empty, Bold("Coworkee", color), "CLI " + version]
            : [string.Empty, string.Empty, string.Empty, Bold("Coworkee", color), "CLI " + version, Dim("Create, run and maintain Coworkee apps.", color)];
        var lines = new StringBuilder();
        for (var row = 0; row < pixels.Length / 2; row++)
        {
            for (var column = 0; column < pixels[0].Length; column++)
            {
                lines.Append(Cell(pixels[2 * row][column], pixels[(2 * row) + 1][column], color));
            }

            lines.Append(row < text.Length && text[row].Length > 0 ? "   " + text[row] : string.Empty).Append('\n');
        }

        return lines.ToString().Replace("\n", Environment.NewLine, StringComparison.Ordinal);
    }

    private static string Cell(char top, char bottom, bool color) => (top, bottom, color) switch
    {
        ('.', '.', _) => " ",
        (_, '.', false) => "▀",
        ('.', _, false) => "▄",
        (_, _, false) => "█",
        (_, '.', true) => $"{Fore(top)}▀\e[0m",
        ('.', _, true) => $"{Fore(bottom)}▄\e[0m",
        _ => $"{Fore(top)}\e[48;2;{Colors[bottom].R};{Colors[bottom].G};{Colors[bottom].B}m▀\e[0m",
    };

    private static string Fore(char pixel) => $"\e[38;2;{Colors[pixel].R};{Colors[pixel].G};{Colors[pixel].B}m";

    private static string Bold(string text, bool color) => color ? $"\e[1m{text}\e[0m" : text;

    private static string Dim(string text, bool color) => color ? $"\e[2m{text}\e[0m" : text;
}

/// <summary>What the terminal can: a person at it, colors, its width.</summary>
internal static class Terminal
{
    /// <summary>Not a CI run and not a dumb terminal.</summary>
    public static bool IsPerson => Environment.GetEnvironmentVariable("CI") is not { Length: > 0 } && Environment.GetEnvironmentVariable("TERM") != "dumb";

    /// <summary>Someone can answer a question: input and output are the terminal.</summary>
    public static bool IsInteractive => !Console.IsInputRedirected && !Console.IsOutputRedirected && IsPerson;

    /// <summary>ANSI colors unless NO_COLOR is set (https://no-color.org).</summary>
    public static bool Color => Environment.GetEnvironmentVariable("NO_COLOR") is not { Length: > 0 };

    public static int Width
    {
        get
        {
            try
            {
                return Console.WindowWidth > 0 ? Console.WindowWidth : 80;
            }
            catch (IOException)
            {
                return 80;
            }
        }
    }

    private static bool _shown;

    /// <summary>Once per run: the menu's help shows no second logo.</summary>
    public static void WriteLogo()
    {
        if (!_shown)
        {
            _shown = true;
            Console.Write(Logo.Render(Width, Color, CliApp.Version));
        }
    }
}
