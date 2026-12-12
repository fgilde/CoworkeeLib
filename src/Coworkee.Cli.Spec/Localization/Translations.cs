namespace Coworkee.Cli.Spec.Localization;

/// <summary>The texts of the tools (Studio, IDE UI): the English text is the key, the other languages come from their dictionaries (<see cref="German"/>, <see cref="French"/>, ...); anything without a translation stays English.</summary>
public static class Translations
{
    private static readonly Dictionary<string, IReadOnlyDictionary<string, string>> Texts = new()
    {
        ["de"] = German.Texts,
        ["fr"] = French.Texts,
        ["es"] = Spanish.Texts,
        ["it"] = Italian.Texts,
        ["nl"] = Dutch.Texts,
        ["pl"] = Polish.Texts,
        ["pt"] = Portuguese.Texts,
    };

    /// <summary>The languages of the tools, English first, each in its own name.</summary>
    public static IReadOnlyList<(string Code, string Name)> Languages { get; } =
    [
        ("en", "English"), ("de", "Deutsch"), ("fr", "Français"), ("es", "Español"),
        ("it", "Italiano"), ("nl", "Nederlands"), ("pl", "Polski"), ("pt", "Português"),
    ];

    /// <summary>The code of <paramref name="language"/> when the tools have it, else null.</summary>
    public static string? Supported(string? language) =>
        Languages.Select(l => l.Code).FirstOrDefault(code => string.Equals(code, language, StringComparison.OrdinalIgnoreCase));

    /// <summary><paramref name="text"/> in <paramref name="language"/>; English when the language or the translation is missing.</summary>
    public static string Get(string language, string text) =>
        Texts.TryGetValue(language, out var texts) && texts.TryGetValue(text, out var translated) ? translated : text;
}
