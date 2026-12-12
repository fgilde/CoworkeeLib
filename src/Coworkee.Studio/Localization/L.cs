using System.Globalization;
using Avalonia.Markup.Xaml;
using Coworkee.Cli.Spec.Localization;

namespace Coworkee.Studio.Localization;

/// <summary>The English text is the key; the other languages come from the shared <see cref="Translations"/>, anything without a translation stays English.</summary>
public sealed class L(string text) : MarkupExtension
{
    /// <summary>The languages of the Studio, English first, each in its own name.</summary>
    public static IReadOnlyList<(string Code, string Name)> Languages => Translations.Languages;

    /// <summary>Two-letter code of the current language.</summary>
    public static string Language { get; private set; } = SystemLanguage;

    public static bool IsGerman => Language == "de";

    private static string SystemLanguage => Translations.Supported(CultureInfo.CurrentUICulture.TwoLetterISOLanguageName) ?? "en";

    public static string Get(string text) => Translations.Get(Language, text);

    public static string Format(string text, params object?[] args) => string.Format(CultureInfo.CurrentCulture, Get(text), args);

    /// <summary>Switches the language; null or empty takes the system's language when the Studio has it, else English.</summary>
    public static void Use(string? language) =>
        Language = string.IsNullOrEmpty(language) ? SystemLanguage : Translations.Supported(language) ?? "en";

    public override object ProvideValue(IServiceProvider serviceProvider) => Get(text);
}
