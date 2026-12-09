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

    public void Load(IReadOnlyDictionary<string, string> texts) => _texts = texts;

    public LocalizedString this[string name] =>
        _texts.TryGetValue(name, out var text) ? new LocalizedString(name, text) : new LocalizedString(name, name, resourceNotFound: true);

    public LocalizedString this[string name, params object[] arguments]
    {
        get
        {
            var text = this[name];
            return new LocalizedString(name, string.Format(CultureInfo.CurrentCulture, text.Value, arguments), text.ResourceNotFound);
        }
    }

    public IEnumerable<LocalizedString> GetAllStrings(bool includeParentCultures) => _texts.Select(t => new LocalizedString(t.Key, t.Value));
}
