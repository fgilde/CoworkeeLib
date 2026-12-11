using Coworkee.Contracts.Localization;

namespace Coworkee.Widgets;

/// <summary>
/// The languages widgets offer and the one they show: through the loader the page-wide choice (<c>cw.setCulture</c>, kept in the browser), inside the
/// app the app's own language (its menu, the user setting). <c>cw-language-switch</c> uses it; every widget renders again after a switch.
/// </summary>
public interface IWidgetLanguages
{
    /// <summary>The languages switched on in the app; empty until they are known.</summary>
    IReadOnlyList<LanguageDto> Languages { get; }

    /// <summary>The culture the widgets show, e.g. <c>de</c>.</summary>
    string Culture { get; }

    /// <summary>Switches every widget of the page (inside the app: the whole app) to <paramref name="culture"/> and keeps the choice.</summary>
    Task UseAsync(string culture);

    /// <summary>The language or the list changed; widgets render again.</summary>
    event Action? Changed;
}
