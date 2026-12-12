using Coworkee.Client.Blazor.Api;
using Coworkee.Client.Blazor.Layout;
using Coworkee.Client.Blazor.Localization;
using Coworkee.Client.Blazor.Navigation;
using Coworkee.Client.Blazor.Theming;
using Coworkee.Contracts.Ai;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.Options;

namespace Coworkee.Client.Blazor.Ai;

/// <summary>
/// What the user sees, sent with every message so the assistant can tell where things are and act in the UI: the pages of the navigation
/// the user may open (placed, hidden and translated like in the menu; other pages the assistant finds with find_pages), the current
/// page, the appearance choices, the <see cref="IAssistantClientAction"/>s and the data sets the browser answers locally (<see cref="Data.IClientDataCache.LocalSets"/>).
/// </summary>
public sealed class AssistantUiContext(
    VisibleNavigation navigation, IOptions<NavigationMenuOptions> menu, AuthenticationStateProvider authentication, NavigationManager nav, ThemeService themes, LayoutPreferences layout,
    CoworkeeLocalizer l, IEnumerable<IAssistantClientAction> actions, Data.IClientDataCache? cache = null)
{
    /// <summary>The pages of the menu the user sees, translated, with their menu path; Home first when the menu shows it.</summary>
    public async Task<List<AiUiPage>> MenuAsync()
    {
        var options = menu.Value;
        var user = (await authentication.GetAuthenticationStateAsync()).User;
        // as the drawer shows them (the administrator's arrangement), the administration last: the prompt cuts from the end
        var (sections, entries) = await navigation.BuildAsync(user);
        var titles = sections.ToDictionary(s => s.Path, s => s.Title, StringComparer.Ordinal);
        var pages = entries.Where(e => e.Href is not null)
            .OrderBy(e => e.Section?.Split(NavigationEntry.GroupSeparator)[0] == NavigationGroups.Administration ? 1 : 0)
            .Select(e => new AiUiPage(l[e.Title], e.Href!, Group(e.Section, titles)))
            .ToList();
        if (options.ShowHome)
        {
            pages.Insert(0, new AiUiPage(l[options.HomeTitle], "/"));
        }

        return pages;
    }

    public async Task<AiUiContext> BuildAsync(CancellationToken cancellationToken)
    {
        var pages = await MenuAsync();
        var path = "/" + nav.ToBaseRelativePath(nav.Uri).Split('?', '#')[0];
        var current = pages.Where(p => p.Href == "/" ? path == "/" : path.StartsWith(p.Href, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(p => p.Href.Length)
            .FirstOrDefault();
        return new AiUiContext(
            pages, new AiUiPage(current?.Title ?? path, path, current?.Group), await ThemesAsync(cancellationToken), themes.Current?.Name, themes.Mode,
            [.. l.Languages.Where(x => x.IsEnabled).Select(x => x.Culture)], l.Culture, layout.RightToLeft,
            [.. actions.Select(a => new AiClientActionDto(a.Name, a.Description, a.Parameters, a.Answers))], cache?.LocalSets is { Count: > 0 } local ? local : null);
    }

    // the menu path with the section titles as the drawer shows them (an administrator may rename a section)
    private string? Group(string? section, Dictionary<string, string> titles)
    {
        if (section is null)
        {
            return null;
        }

        var parts = section.Split(NavigationEntry.GroupSeparator);
        return string.Join(" > ", parts.Select((p, i) => l[titles.GetValueOrDefault(string.Join(NavigationEntry.GroupSeparator, parts[..(i + 1)]), p)]));
    }

    private async Task<IReadOnlyList<string>> ThemesAsync(CancellationToken cancellationToken) =>
        [.. (await themes.ThemesAsync().WaitAsync(cancellationToken)).Select(t => t.Name)];
}
