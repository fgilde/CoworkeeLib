using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;

namespace Coworkee.AuthServer.Tests;

/// <summary>
/// Pages as they were before a change, kept in Pins/: <see cref="Normalize"/> takes the &lt;body&gt;, <see cref="Head"/> the document up to it, without what
/// changes per request or build. COWORKEE_WRITE_PINS=1 writes missing pins (only on a tree without the change; never on CI, where a missing pin fails).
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

    /// <summary>The document before &lt;body&gt;: doctype, &lt;html&gt; and &lt;head&gt;.</summary>
    public static string Head(string html)
    {
        var end = html.IndexOf("<body", StringComparison.Ordinal);
        return Version().Replace(end < 0 ? html : html[..end], "?v=X").ReplaceLineEndings("\n");
    }

    // a pin written on CI would pin whatever the change renders
    private static bool MayWrite =>
        Environment.GetEnvironmentVariable("COWORKEE_WRITE_PINS") == "1" && string.IsNullOrEmpty(Environment.GetEnvironmentVariable("CI"));

    public static string Read(string name)
    {
        var file = PathOf(name);
        if (!File.Exists(file) && !MayWrite)
        {
            throw new FileNotFoundException($"The pin {name} is missing; write it on a tree without the change with COWORKEE_WRITE_PINS=1 (not on CI).", file);
        }

        return File.Exists(file) ? File.ReadAllText(file).ReplaceLineEndings("\n") : string.Empty;
    }

    /// <summary>Compares <paramref name="actual"/> with the pin <paramref name="name"/>; writes it when missing and COWORKEE_WRITE_PINS=1.</summary>
    public static void ShouldMatch(string actual, string name)
    {
        var file = PathOf(name);
        if (!File.Exists(file) && MayWrite)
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
