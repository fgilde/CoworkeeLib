using Coworkee.Contracts.Navigation;

namespace Coworkee.Client.Blazor.Navigation;

/// <summary>
/// Icons typed by an administrator (settings of the navigation and the app bar, page icons). <c>MudIcon</c> renders a value starting with "&lt;" as SVG
/// markup, so markup passes only as plain shapes (<see cref="IconMarkup"/>, the same rule the server validates with). Anything else gives the fallback.
/// </summary>
public static class NavIcons
{
    /// <summary><paramref name="icon"/> when it is a plain icon (a font icon name or plain SVG shapes), otherwise <paramref name="fallback"/>.</summary>
    public static string Safe(string? icon, string fallback) => IconMarkup.IsPlain(icon) ? icon! : fallback;
}
