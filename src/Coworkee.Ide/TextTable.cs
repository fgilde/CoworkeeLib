using System.Text.RegularExpressions;

namespace Coworkee.Ide;

/// <summary>A text of the app: its key (the English text) and its translation per language, null where it is missing.</summary>
public sealed record TextRow(string Key, IReadOnlyDictionary<string, string?> Values);

/// <summary>The app's texts: the keys of its language files and the localized texts its client uses, against every language file.</summary>
public static partial class TextTable
{
    /// <summary>The folder of the language files: src/App.Contracts/Localization.</summary>
    public static string Folder(string root, string app) => Path.Combine(root, "src", $"{app}.Contracts", "Localization");

    /// <summary>The language codes of the files (de for de.json), ordered.</summary>
    public static IReadOnlyList<string> Languages(string root, string app) => Directory.Exists(Folder(root, app))
        ? [.. Directory.EnumerateFiles(Folder(root, app), "*.json").Select(Path.GetFileNameWithoutExtension).OfType<string>().Order(StringComparer.OrdinalIgnoreCase)]
        : [];

    public static IReadOnlyList<TextRow> Load(string root, string app)
    {
        var languages = Languages(root, app);
        var files = languages.ToDictionary(l => l, l => TextsFile.Read(Path.Combine(Folder(root, app), l + ".json")).Entries
            .GroupBy(e => e.Key, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.Last().Value, StringComparer.Ordinal)); // a hand-edited file may name a key twice: the last wins, as in JSON
        var keys = new HashSet<string>(files.Values.SelectMany(f => f.Keys), StringComparer.Ordinal);
        keys.UnionWith(Used(Path.Combine(root, "src", $"{app}.Web.Client")));
        return [.. keys.Order(StringComparer.OrdinalIgnoreCase).ThenBy(k => k, StringComparer.Ordinal).Select(k => new TextRow(k, languages.ToDictionary(l => l, l => files[l].GetValueOrDefault(k))))];
    }

    /// <summary>The literal texts of the localizer (L[literal]) in the .razor and .cs files below <paramref name="folder"/>.</summary>
    public static IReadOnlyCollection<string> Used(string folder)
    {
        var texts = new HashSet<string>(StringComparer.Ordinal);
        if (!Directory.Exists(folder))
        {
            return texts;
        }

        foreach (var file in Directory.EnumerateFiles(folder, "*.*", SearchOption.AllDirectories)
            .Where(f => f.EndsWith(".razor", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".cs", StringComparison.OrdinalIgnoreCase))
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal)))
        {
            foreach (Match match in Literal().Matches(File.ReadAllText(file)))
            {
                texts.Add(match.Groups["text"].Value.Replace("\\\"", "\"", StringComparison.Ordinal).Replace("\\\\", "\\", StringComparison.Ordinal));
            }
        }

        return texts;
    }

    [GeneratedRegex("""\bL\["(?<text>(?:[^"\\]|\\.)+)"\]""")]
    private static partial Regex Literal();
}
