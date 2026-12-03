using Coworkee.Client.Blazor.Navigation;

namespace Coworkee.Client.Blazor.Search;

/// <summary>Icons of search hits: a Material icon name (<c>Person</c>) becomes the outlined MudBlazor icon (<see cref="NavIcons.Material"/>), SVG markup stays as it is.</summary>
public static class SearchIcons
{
    public static string Resolve(string? icon) => icon switch
    {
        null or "" => MudBlazor.Icons.Material.Outlined.Search,
        _ when icon.TrimStart().StartsWith('<') => icon,
        _ => NavIcons.Material(icon) ?? MudBlazor.Icons.Material.Outlined.Search,
    };
}
