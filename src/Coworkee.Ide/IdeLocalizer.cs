using System.Globalization;
using Coworkee.Cli.Spec.Localization;

namespace Coworkee.Ide;

/// <summary>The UI texts in the IDE's language: the English text is the key, the shared tool translations answer.</summary>
public sealed class IdeLocalizer(IdeOptions options)
{
    public string this[string text] => Translations.Get(options.Language, text);

    public string Format(string text, params object?[] args) => string.Format(CultureInfo.CurrentCulture, this[text], args);
}
