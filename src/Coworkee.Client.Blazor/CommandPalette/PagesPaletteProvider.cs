using Coworkee.Client.Blazor.Localization;
using Coworkee.Client.Blazor.Navigation;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.Options;
using Microsoft.JSInterop;

namespace Coworkee.Client.Blazor.CommandPalette;

/// <summary>The entries of the navigation the user sees (<see cref="VisibleNavigation"/>), arranged and opening as in the menu.</summary>
internal sealed class PagesPaletteProvider(
    VisibleNavigation navigation, IOptions<NavigationMenuOptions> menu, AuthenticationStateProvider authentication, CoworkeePages pageLinks, CoworkeeLocalizer l,
    NavigationManager nav, IJSRuntime js) : ICommandPaletteProvider
{
    public const string Group = "Pages";

    public async Task<IEnumerable<CommandPaletteItem>> GetItemsAsync(string query, CancellationToken cancellationToken)
    {
        var options = menu.Value;
        var user = (await authentication.GetAuthenticationStateAsync()).User;
        var (sections, entries) = await navigation.BuildAsync(user);
        var titles = sections.ToDictionary(s => s.Path, s => l[s.Title].ToString(), StringComparer.Ordinal);
        var pages = entries.Where(e => e.Href is not null).Select(e => Item(e, Subtitle(e.Section, titles)));
        return options.ShowHome
            ? pages.Prepend(new CommandPaletteItem(Group, l[options.HomeTitle]) { Icon = MudBlazor.Icons.Material.Outlined.Home, Href = "/" })
            : pages;
    }

    // in a new tab as the menu opens it; another site or a page of the server in the layout on the frame page
    private CommandPaletteItem Item(NavEntry entry, string? subtitle)
    {
        var href = entry.Href!;
        var frame = NavigationItems.InFrame(entry.OpenMode, href, entry.ForceLoad) ? pageLinks.Href(NavigationItems.FrameHref(entry.Key)) : null;
        return new CommandPaletteItem(Group, entry.Contributed is null ? entry.Title : l[entry.Title])
        {
            Icon = entry.Icon,
            Href = frame ?? href,
            Subtitle = subtitle,
            Keywords = entry.Title,
            Run = entry.OpenMode == Contracts.Settings.NavOpenMode.Standalone
                ? () => js.InvokeVoidAsync("open", NavigationItems.StandaloneHref(href, entry.ForceLoad), "_blank", "noopener,noreferrer").AsTask()
                : frame is null && entry.ForceLoad ? () => Leave(href) : null,
        };
    }

    private static string? Subtitle(string? section, IReadOnlyDictionary<string, string> titles)
    {
        if (section is null)
        {
            return null;
        }

        var parts = section.Split(NavigationEntry.GroupSeparator);
        return string.Join(" / ", parts.Select((_, i) => titles.GetValueOrDefault(string.Join(NavigationEntry.GroupSeparator, parts[..(i + 1)])) ?? parts[i]));
    }

    // pages outside the app (e.g. the API docs) need a full page load
    private Task Leave(string href)
    {
        nav.NavigateTo(href, forceLoad: true);
        return Task.CompletedTask;
    }
}
