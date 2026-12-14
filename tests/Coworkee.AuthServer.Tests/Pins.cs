using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;

namespace Coworkee.AuthServer.Tests;

/// <summary>
/// Pages as they were before a change, kept in Pins/: <see cref="Normalize"/> takes the &lt;body&gt; without what changes per request or build.
/// COWORKEE_WRITE_PINS=1 writes missing pins (only on a tree without the change).
/// </summary>
public static partial class Pins
{
    public static string Normalize(string html)
    {
        var start = html.IndexOf("<body", StringComparison.Ordinal);
        var end = html.IndexOf("</body>", StringComparison.Ordinal);
        var body = start < 0 || end < 0 ? html : html[start..(end + "</body>".Length)];
        body = Token().Replace(body, "$1X\"");
        body = Version().Replace(body, "?v=X");
        return body.ReplaceLineEndings("\n");
    }

    public static string Read(string name)
    {
        var file = PathOf(name);
        if (!File.Exists(file) && Environment.GetEnvironmentVariable("COWORKEE_WRITE_PINS") != "1")
        {
            throw new FileNotFoundException($"The pin {name} is missing; write it on a tree without the change with COWORKEE_WRITE_PINS=1.", file);
        }

        return File.Exists(file) ? File.ReadAllText(file).ReplaceLineEndings("\n") : string.Empty;
    }

    /// <summary>Compares <paramref name="actual"/> with the pin <paramref name="name"/>; writes it when missing and COWORKEE_WRITE_PINS=1.</summary>
    public static void ShouldMatch(string actual, string name)
    {
        var file = PathOf(name);
        if (!File.Exists(file) && Environment.GetEnvironmentVariable("COWORKEE_WRITE_PINS") == "1")
        {
            File.WriteAllText(file, actual);
            return;
        }

        actual.ShouldBe(Read(name), $"the page differs from the pin {name}");
    }

    private static string PathOf(string name, [CallerFilePath] string source = "") => Path.Combine(Path.GetDirectoryName(source)!, "Pins", name);

    // the antiforgery token and the protected registration state
    [GeneratedRegex("(value=\")CfDJ8[^\"]*\"")]
    private static partial Regex Token();

    [GeneratedRegex(@"\?v=[0-9a-f]{12}")]
    private static partial Regex Version();
}
