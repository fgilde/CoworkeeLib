using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Coworkee.Cli.Spec.Localization;

namespace Coworkee.Ide.Tests;

public sealed partial class TextsTests
{
    [Fact]
    public void Every_text_of_the_ide_ui_is_translated_into_every_tool_language()
    {
        var folder = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(Here())!, "..", "..", "src", "Coworkee.Ide"));
        var texts = Directory.EnumerateFiles(folder, "*.*", SearchOption.AllDirectories)
            .Where(f => f.EndsWith(".razor", StringComparison.Ordinal) || f.EndsWith(".cs", StringComparison.Ordinal))
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .SelectMany(f => Text().Matches(File.ReadAllText(f)).Select(m => m.Groups["text"].Value))
            .Distinct().ToList();

        texts.ShouldNotBeEmpty();
        foreach (var (code, _) in Translations.Languages.Skip(1))
        {
            texts.Where(t => Translations.Get(code, t) == t).ShouldBeEmpty($"texts without a {code} translation");
        }
    }

    private static string Here([CallerFilePath] string path = "") => path;

    // L["..."] and L.Format("...")
    [GeneratedRegex("""\bL(?:\[|\.Format\()"(?<text>[^"]+)"[\],]""")]
    private static partial Regex Text();
}
