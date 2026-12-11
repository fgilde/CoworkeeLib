namespace Coworkee.Widgets;

/// <summary>
/// What the page passes in: the API address (with a trailing slash), the publishable key (null for anonymous use), the culture and the theme
/// (<c>light</c>, <c>dark</c>, <c>auto</c>, a theme name, or <c>app</c> inside the app). <paramref name="Bff"/>: the page is on the app's origin
/// (the developer portal's "as me" preview) and <paramref name="ApiBase"/> is the app's backend: calls go with its session cookie and CSRF header,
/// never with a token or key (<see cref="BffWidgetSession"/>).
/// </summary>
public sealed record WidgetConfig(string ApiBase, string? Key, string Culture, string Theme, bool Bff = false);
