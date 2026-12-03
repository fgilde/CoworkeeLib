using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using Coworkee.Contracts.Navigation;
using MudBlazor;

namespace Coworkee.Client.Blazor.Navigation;

/// <summary>
/// Icons typed by an administrator (settings of the navigation and the app bar, page icons). <c>MudIcon</c> renders a value starting with "&lt;" as SVG
/// markup, so markup passes only as plain shapes (<see cref="IconMarkup"/>, the same rule the server validates with). The name of a Material icon
/// ("HelpOutline", "Filled.Help", "Icons.Material.Rounded.Help") becomes its SVG. Anything else gives the fallback.
/// </summary>
public static class NavIcons
{
    private static readonly ConcurrentDictionary<string, string?> Named = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// The SVG of a Material icon name, <paramref name="icon"/> when it is plain SVG shapes or font icon classes ("fas fa-home"), otherwise
    /// <paramref name="fallback"/>. A single word that names no Material icon falls back too: as a CSS class it would draw nothing.
    /// </summary>
    public static string Safe(string? icon, string fallback)
    {
        if (!IconMarkup.IsPlain(icon))
        {
            return fallback;
        }

        if (icon!.Contains('<'))
        {
            return icon;
        }

        return Material(icon) ?? (icon.Any(c => c == '-' || char.IsWhiteSpace(c)) ? icon : fallback);
    }

    /// <summary>The SVG of a Material icon: "HelpOutline" (outlined, the library's style), "Filled.Help" or "MudBlazor.Icons.Material.Rounded.Help"; null for any other name.</summary>
    public static string? Material(string? name) => string.IsNullOrWhiteSpace(name) ? null : Named.GetOrAdd(name.Trim(), static name =>
    {
        var parts = name.TrimStart('@').Split('.');
        var icon = parts[^1];
        return (parts.Length > 1 ? parts[^2] : nameof(Icons.Material.Outlined)).ToLowerInvariant() switch
        {
            "outlined" => Field(typeof(Icons.Material.Outlined), icon),
            "filled" => Field(typeof(Icons.Material.Filled), icon),
            "rounded" => Field(typeof(Icons.Material.Rounded), icon),
            "sharp" => Field(typeof(Icons.Material.Sharp), icon),
            "twotone" => Field(typeof(Icons.Material.TwoTone), icon),
            _ => null,
        };
    });

    private static string? Field([DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicFields)] Type style, string name) =>
        style.GetField(name, BindingFlags.Public | BindingFlags.Static | BindingFlags.IgnoreCase)?.GetValue(null) as string;
}
