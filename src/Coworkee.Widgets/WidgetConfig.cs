namespace Coworkee.Widgets;

/// <summary>
/// What the page passes in: the API address (with a trailing slash), the publishable key (null for anonymous use), the culture and the theme
/// (<c>light</c>, <c>dark</c>, <c>auto</c>, a theme name, or <c>app</c> inside the app).
/// </summary>
public sealed record WidgetConfig(string ApiBase, string? Key, string Culture, string Theme);
