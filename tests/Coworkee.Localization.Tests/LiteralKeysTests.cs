using System.Text.Json;
using System.Text.RegularExpressions;

namespace Coworkee.Localization.Tests;

/// <summary>
/// Texts written as L["..."] or T("...") in the source exist in the German file; keys built at runtime are out of reach.
/// UntranslatedKeys.txt lists the library texts that have no German entry yet (the reporting module): it must not grow, and an entry goes once the text exists.
/// </summary>
public sealed partial class LiteralKeysTests
{
    private static readonly string Tests = Path.Combine(ShippedLanguagesTests.RepositoryRoot(), "tests", "Coworkee.Localization.Tests");
    private static readonly string Source = Path.Combine(ShippedLanguagesTests.RepositoryRoot(), "src");

    [Fact]
    public void Literal_keys_of_the_library_exist_in_its_German_file()
    {
        var allowed = File.ReadAllLines(Path.Combine(Tests, "UntranslatedKeys.txt")).Where(l => l.Length > 0).ToList();
        var missing = Missing(Path.Combine("Coworkee.Localization", "Localization", "de.json"), file => !IsFolder(file, "Coworkee.AuthServer"));

        missing.Except(allowed, StringComparer.Ordinal).ShouldBeEmpty("add the text to de.json and every language file");
        allowed.Except(missing, StringComparer.Ordinal).ShouldBeEmpty("these texts exist now: remove them from UntranslatedKeys.txt");
    }

    // the choices of Auth.LoginMode are the enum names; the settings page looks each up at runtime (SettingsModel.ChoiceLabel), no L["..."] names them
    [Fact]
    public void Choices_of_the_login_mode_setting_exist_in_every_language_file()
    {
        var dir = Path.Combine(Source, "Coworkee.Localization", "Localization");
        foreach (var file in Directory.EnumerateFiles(dir, "*.json"))
        {
            var known = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(file))!;
            Enum.GetNames<Contracts.Configuration.LoginMode>().Where(c => !known.ContainsKey(c)).ShouldBeEmpty(Path.GetFileName(file));
        }
    }

    // the title of every library set (ODataEntityOptions.DisplayName, else the set's name in words) shows on the import and export page, in the webhook
    // events, the document templates and in documents: each has a German text
    [Fact]
    public void Titles_of_the_library_sets_exist_in_its_German_file()
    {
        var known = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(Path.Combine(Source, "Coworkee.Localization", "Localization", "de.json")))!;
        var titles = Directory.EnumerateFiles(Source, "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal) && !IsFolder(f, "Coworkee.Cli"))
            .SelectMany(f => Registration().Matches(File.ReadAllText(f)))
            .Select(m => DisplayName().Match(m.Groups["rest"].Value) is { Success: true } name ? name.Groups[1].Value : Contracts.Data.EnumLabels.Humanize(m.Groups["set"].Value))
            .Distinct(StringComparer.Ordinal)
            .ToList();

        titles.ShouldContain("CMS pages");
        titles.Where(t => !known.ContainsKey(t)).ShouldBeEmpty("give the set a DisplayName or add its title to de.json and every language file");
    }

    // the developer portal and the CMS show the title, group and description of every web component in the user's language
    [Fact]
    public void Titles_groups_and_descriptions_of_the_library_web_components_exist_in_its_German_file()
    {
        var known = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(Path.Combine(Source, "Coworkee.Localization", "Localization", "de.json")))!;
        var texts = Directory.EnumerateFiles(Source, "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .Select(File.ReadAllText)
            .Where(s => s.Contains("WidgetRegistry", StringComparison.Ordinal))
            .SelectMany(s => WidgetText().Matches(s).Select(m => Regex.Unescape(m.Groups[1].Value)))
            .Distinct(StringComparer.Ordinal)
            .ToList();

        texts.ShouldContain("Data table");
        texts.ShouldContain("Signs the visitor in through a popup, then shows who is signed in and a sign-out.");
        texts.Where(t => !known.ContainsKey(t)).ShouldBeEmpty("add the text to de.json and every language file");
    }

    // the formula editor shows what each function does in the user's language (FormulaFunctions, translated at runtime)
    [Fact]
    public void Descriptions_of_the_formula_functions_exist_in_every_language_file()
    {
        var source = File.ReadAllText(Path.Combine(Source, "Coworkee.Formulas", "FormulaFunctions.cs"));
        var descriptions = FormulaFunction().Matches(source).Select(m => Regex.Unescape(m.Groups[1].Value)).ToList();
        descriptions.Count.ShouldBeGreaterThan(20);
        foreach (var file in Directory.EnumerateFiles(Path.Combine(Source, "Coworkee.Localization", "Localization"), "*.json"))
        {
            var known = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(file))!;
            descriptions.Where(d => !known.ContainsKey(d)).ShouldBeEmpty(Path.GetFileName(file));
        }
    }

    [GeneratedRegex("""new\("[^"]+", "(?:[^"\\]|\\.)*", "((?:[^"\\]|\\.)*)"\)""")]
    private static partial Regex FormulaFunction();

    [GeneratedRegex("""\.(?:Title|Group|Description)\(\s*"((?:[^"\\]|\\.)*)"\s*\)""")]
    private static partial Regex WidgetText();

    [GeneratedRegex("""AddODataEntity<[^>]+>\(\s*"(?<set>\w+)"(?<rest>[^;]*);""")]
    private static partial Regex Registration();

    [GeneratedRegex("""\.DisplayName\("([^"]*)"\)""")]
    private static partial Regex DisplayName();

    [Fact]
    public void Literal_keys_of_the_account_pages_exist_in_their_German_file() =>
        Missing(Path.Combine("Coworkee.AuthServer", "Texts", "de.json"), file => IsFolder(file, "Coworkee.AuthServer")).ShouldBeEmpty();

    private static bool IsFolder(string file, string project) => file.StartsWith(Path.Combine(Source, project) + Path.DirectorySeparatorChar, StringComparison.Ordinal);

    private static List<string> Missing(string german, Func<string, bool> files)
    {
        var known = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(Path.Combine(Source, german)))!.Keys.ToHashSet(StringComparer.Ordinal);
        return
        [
            .. Directory.EnumerateFiles(Source, "*", SearchOption.AllDirectories)
                .Where(f => f.EndsWith(".cs", StringComparison.Ordinal) || f.EndsWith(".razor", StringComparison.Ordinal) || f.EndsWith(".cshtml", StringComparison.Ordinal))
                .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal) && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
                // the CLI and the IDE UI take their texts from the tool translations (Coworkee.Cli.Spec), checked in Coworkee.Ide.Tests
                .Where(f => !IsFolder(f, "Coworkee.Cli") && !IsFolder(f, "Coworkee.Ide"))
                .Where(files)
                .SelectMany(f => Keys(File.ReadAllText(f)))
                .Where(key => !known.Contains(key))
                .Distinct(StringComparer.Ordinal),
        ];
    }

    // L["..."], l["..."] and T("..."); both texts of L[a ? "..." : "..."] and of L[a ? "..." : "...", args]; the texts PageHeader and CoworkeeDataTable translate themselves
    private static IEnumerable<string> Keys(string source) =>
        Literal().Matches(source).Select(m => m.Groups[1].Value)
            .Concat(Choice().Matches(source).SelectMany(m => new[] { m.Groups[1].Value, m.Groups[2].Value }))
            .Concat(Tag().Matches(source).SelectMany(t => Parameter().Matches(t.Value)).Select(m => m.Groups[1].Value))
            .Select(Regex.Unescape);

    [GeneratedRegex("""\b(?:[Ll]\[|T\()"((?:[^"\\]|\\.)*)"(?!\s*\+)""")]
    private static partial Regex Literal();

    [GeneratedRegex("""\b[Ll]\[[^\[\]"\n]*\?\s*"((?:[^"\\]|\\.)*)"\s*:\s*"((?:[^"\\]|\\.)*)"\s*[\],]""")]
    private static partial Regex Choice();

    [GeneratedRegex("""<(?:PageHeader|CoworkeeDataTable)\b[^>]*>""", RegexOptions.Singleline)]
    private static partial Regex Tag();

    [GeneratedRegex("""\b(?:Title|Description|CreateText|NoRecordsText|SearchPlaceholder)="([^"@]+)\x22""")]
    private static partial Regex Parameter();
}
