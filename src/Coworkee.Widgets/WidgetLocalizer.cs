using System.Globalization;
using Microsoft.Extensions.Localization;

namespace Coworkee.Widgets;

/// <summary>
/// The app's texts for widgets (the library's merged with the app's <c>Localization/&lt;culture&gt;.json</c>), as the server sends them; a
/// text without translation stays the English key.
/// </summary>
public sealed class WidgetLocalizer : IStringLocalizer
{
    private IReadOnlyDictionary<string, string> _texts = new Dictionary<string, string>();
    private Func<string, string?>? _lookup;

    public void Load(IReadOnlyDictionary<string, string> texts) => _texts = texts;

    /// <summary>Inside the app: the texts come from the app's own localizer (null when it has no translation), also after a change of language.</summary>
    public void Use(Func<string, string?> lookup) => _lookup = lookup;

    public LocalizedString this[string name] =>
        (_lookup is null ? _texts.GetValueOrDefault(name) : _lookup(name)) is { } text
            ? new LocalizedString(name, text)
            : new LocalizedString(name, name, resourceNotFound: true);

    public LocalizedString this[string name, params object[] arguments]
    {
        get
        {
            var text = this[name];
            return new LocalizedString(name, string.Format(CultureInfo.CurrentCulture, text.Value, arguments), text.ResourceNotFound);
        }
    }

    // ponytail: with an app lookup there is no list to enumerate; nothing in the widgets asks for all texts
    public IEnumerable<LocalizedString> GetAllStrings(bool includeParentCultures) => _texts.Select(t => new LocalizedString(t.Key, t.Value));
}
