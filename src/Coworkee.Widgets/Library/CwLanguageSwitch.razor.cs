using System.ComponentModel;
using Coworkee.Contracts.Localization;
using Coworkee.Contracts.Widgets;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace Coworkee.Widgets.Library;

/// <summary>
/// <c>cw-language-switch</c>: a menu of the languages switched on in the app, each in its own language. A choice switches every widget of the page (the
/// loader's <c>cw.setCulture</c>: kept in the browser, without a reload) and emits <see cref="CultureChanged"/>; inside the app it switches the app's
/// language as its own menu does. Renders nothing with fewer than two languages to choose from.
/// </summary>
[WidgetCssPart("cw-language-switch__button")]
public partial class CwLanguageSwitch
{
    private static readonly char[] Separators = [',', ';', ' '];

    [Inject] private IServiceProvider Services { get; set; } = default!;

    private IWidgetLanguages? Switch => Services.GetService<IWidgetLanguages>();

    [Parameter, Description("The languages to offer, as culture codes in their order, e.g. de,en,fr; only languages switched on in the app show. Empty: all of them")]
    [WidgetFormat(WidgetFormats.Languages)]
    public string? Languages { get; set; }

    [Parameter, Description("An outlined button instead of a text button")] public bool Outlined { get; set; }

    /// <summary>The languages switched on in the app, narrowed and ordered by <see cref="Languages"/>.</summary>
    internal IReadOnlyList<LanguageDto> Offered => Narrow(Switch?.Languages ?? [], Languages);

    internal static IReadOnlyList<LanguageDto> Narrow(IReadOnlyList<LanguageDto> enabled, string? wanted) =>
        string.IsNullOrWhiteSpace(wanted)
            ? enabled
            : [.. wanted.Split(Separators, StringSplitOptions.RemoveEmptyEntries).Select(code => Match(enabled, code)).OfType<LanguageDto>().Distinct()];

    // the code as switched on, else the same language in another form: "de" finds "de-DE" and "de-AT" finds "de"
    private static LanguageDto? Match(IReadOnlyList<LanguageDto> languages, string? culture) =>
        culture is null ? null
            : languages.FirstOrDefault(l => string.Equals(l.Culture, culture, StringComparison.OrdinalIgnoreCase))
              ?? languages.FirstOrDefault(l => string.Equals(Neutral(l.Culture), Neutral(culture), StringComparison.OrdinalIgnoreCase));

    private static string Neutral(string culture) => culture.Split('-')[0];

    private LanguageDto? Current(IReadOnlyList<LanguageDto> offered) => Match(offered, Switch?.Culture);

    private async Task ChooseAsync(string culture)
    {
        if (Switch is not { } languages || string.Equals(culture, languages.Culture, StringComparison.OrdinalIgnoreCase)) return;
        // first: inside the app the switch renders the whole layout anew, and this element with it
        await Emit(new CultureChanged(culture));
        await languages.UseAsync(culture);
    }
}
