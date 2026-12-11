using Coworkee.Contracts.Localization;
using Coworkee.Contracts.Theming;

namespace Coworkee.Contracts.Widgets;

/// <summary>What widgets boot with in one public call: the theme, the texts of the culture and the languages switched on in the app.</summary>
public sealed record WidgetBootDto(ThemeDto? Theme, IReadOnlyDictionary<string, string> Texts, IReadOnlyList<LanguageDto>? Languages = null);
