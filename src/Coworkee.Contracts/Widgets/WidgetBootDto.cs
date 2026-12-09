using Coworkee.Contracts.Theming;

namespace Coworkee.Contracts.Widgets;

/// <summary>What widgets boot with in one public call: the theme and the texts of the culture.</summary>
public sealed record WidgetBootDto(ThemeDto? Theme, IReadOnlyDictionary<string, string> Texts);
