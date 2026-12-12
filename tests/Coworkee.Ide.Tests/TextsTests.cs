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
        // a text the same in both languages (Entities in German) counts when the dictionary has it
        var dictionaries = new Dictionary<string, IReadOnlyDictionary<string, string>>
        {
            ["de"] = German.Texts, ["fr"] = French.Texts, ["es"] = Spanish.Texts, ["it"] = Italian.Texts, ["nl"] = Dutch.Texts, ["pl"] = Polish.Texts, ["pt"] = Portuguese.Texts,
        };
        foreach (var (code, _) in Translations.Languages.Skip(1))
        {
            texts.Where(t => !dictionaries[code].ContainsKey(t)).ShouldBeEmpty($"texts without a {code} translation");
        }
    }

    [Fact]
    public void The_navigation_texts_are_in_every_dictionary()
    {
        IReadOnlyDictionary<string, string>[] dictionaries = [German.Texts, French.Texts, Spanish.Texts, Italian.Texts, Dutch.Texts, Polish.Texts, Portuguese.Texts];

        foreach (var (_, text, _) in Components.MainLayout.Pages)
        {
            dictionaries.ShouldAllBe(d => d.ContainsKey(text), text);
        }
    }

    [Fact]
    public void The_option_texts_of_the_options_page_are_in_every_dictionary()
    {
        IReadOnlyDictionary<string, string>[] dictionaries = [German.Texts, French.Texts, Spanish.Texts, Italian.Texts, Dutch.Texts, Polish.Texts, Portuguese.Texts];
        var texts = Coworkee.Cli.Spec.OptionCatalog.All.SelectMany(o => new[] { o.Group, o.Title, o.Description, o.WhenToUse }).Distinct().ToList();

        foreach (var dictionary in dictionaries)
        {
            texts.Where(t => !dictionary.ContainsKey(t)).ShouldBeEmpty();
        }
    }

    [Fact]
    public void German_ide_texts_say_du() =>
        German.Texts.Where(t => Formal().IsMatch(t.Value)).Select(t => t.Key).ShouldBeEmpty();

    [GeneratedRegex(@"(Sie|Ihre?[nmrs]?|Ihnen)")]
    private static partial Regex Formal();

    private static string Here([CallerFilePath] string path = "") => path;

    // L["..."] and L.Format("...")
    [GeneratedRegex("""\bL(?:\[|\.Format\()"(?<text>[^"]+)"[\],]""")]
    private static partial Regex Text();
}
