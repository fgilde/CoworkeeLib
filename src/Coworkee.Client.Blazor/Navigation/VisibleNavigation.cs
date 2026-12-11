using System.Security.Claims;
using Coworkee.Client.Blazor.Security;
using Coworkee.Contracts.Settings;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Coworkee.Client.Blazor.Navigation;

/// <summary>
/// The navigation a user sees, for the menu (<see cref="Components.CoworkeeNavMenu"/>) and the frame page (<see cref="Pages.NavFrame"/>): the links he may
/// open in the administrator's arrangement and under its "Visible for" rules, own entries of a module only while he may open them, each with its address
/// and how it opens (<see cref="NavEntry.OpenMode"/> resolved, never <see cref="NavOpenMode.Default"/>).
/// </summary>
public sealed class VisibleNavigation(
    IEnumerable<INavigationContributor> contributors, CoworkeePages pages, IOptions<NavigationMenuOptions> menuOptions, Theming.ThemeService themes,
    IEnumerable<INavigationTargetProvider> targets, Coworkee.Client.Blazor.Components.Groups.GroupLineage lineage, PermissionStore permissions, Features.FeatureStore features,
    IAuthorizationService authorization, IServiceProvider services, IEnumerable<IFooterContributor> footers, ILogger<VisibleNavigation> logger)
{
    /// <summary>Reads the client settings (<see cref="Theming.ThemeService.ClientSettings"/>) before its first await.</summary>
    public async Task<(IReadOnlyList<NavSection> Sections, IReadOnlyList<NavEntry> Entries)> BuildAsync(ClaimsPrincipal user)
    {
        var options = menuOptions.Value;
        var settings = themes.ClientSettings;
        var allowed = NavigationAccess.Linked(await NavigationAccess.AllowedAsync(contributors.SelectMany(c => c.Items), user, authorization, features, services), pages, options);
        var (sections, arranged) = NavigationItems.Arrange(allowed, options, NavigationItems.Parse(settings.GetValueOrDefault(NavigationSettings.Items)));

        var shown = new List<NavEntry>();
        foreach (var entry in arranged.Where(e => !e.Hidden))
        {
            if (await VisibleFor.PassesAsync(entry.Rule, permissions, lineage))
            {
                shown.Add(entry);
            }
        }

        // own entries of a module (report:id): the provider's address and default, and only what the user may open
        var hrefs = await NavigationTargets.ResolveAsync(targets, shown.Where(e => e.Target is not null).Select(e => e.Target!), logger);
        var resolved = new List<NavEntry>();
        foreach (var entry in shown)
        {
            if (entry.Target is null)
            {
                resolved.Add(entry with { OpenMode = NavigationItems.Opens(entry) });
            }
            else if (hrefs.TryGetValue(entry.Target, out var href))
            {
                resolved.Add(entry with { Href = href, OpenMode = NavigationItems.Opens(entry, NavigationTargets.OpenMode(targets, entry.Target)) });
            }
        }

        return (sections, resolved);
    }

    /// <summary>
    /// What the frame page shows for <paramref name="key"/>: the entry of the navigation with this key, or (<see cref="HeaderItems.FrameKey"/>) the own item
    /// of the app bar, as the user sees it; null when he does not see it or it does not open in a frame. Reads the client settings before its first await.
    /// </summary>
    public async Task<NavEntry?> FramedAsync(ClaimsPrincipal user, string? key)
    {
        if (string.IsNullOrEmpty(key))
        {
            return null;
        }

        if (key.StartsWith(FooterLink.FrameKeyPrefix, StringComparison.OrdinalIgnoreCase))
        {
            return await FooterAsync(key);
        }

        if (!key.StartsWith(HeaderItems.FrameKeyPrefix, StringComparison.OrdinalIgnoreCase))
        {
            var (_, entries) = await BuildAsync(user);
            return entries.FirstOrDefault(e => string.Equals(e.Key, key, StringComparison.OrdinalIgnoreCase) && NavigationItems.InFrame(e.OpenMode, e.Href, e.ForceLoad));
        }

        var id = key[HeaderItems.FrameKeyPrefix.Length..];
        var item = HeaderItems.Parse(themes.ClientSettings.GetValueOrDefault(HeaderSettings.Items))
            .FirstOrDefault(s => s.Link is not null && string.Equals(s.Id, id, StringComparison.OrdinalIgnoreCase));
        if (item?.Link is not { } link || item.Placement == HeaderPlacement.Hidden
            || (!item.Rule.IsEmpty && !await VisibleFor.PassesAsync(item.Rule, permissions, lineage)))
        {
            return null;
        }

        var href = link.Target is { } target ? (await NavigationTargets.ResolveAsync(targets, [target], logger)).GetValueOrDefault(target) : link.Href;
        var opens = HeaderItems.Opens(link, targets);
        return Components.NavLinkDialog.IsAddress(href) && NavigationItems.InFrame(opens, href, false)
            ? new NavEntry(key, link.Title, link.Icon, null, href, false, opens, null, null, link.Target)
            : null;
    }

    // a footer link to another site in the layout: only one of the links the footer shows the user, never an address from the key alone
    private async Task<NavEntry?> FooterAsync(string key)
    {
        var href = key[FooterLink.FrameKeyPrefix.Length..];
        foreach (var footer in footers)
        {
            IReadOnlyList<FooterLink> links;
            try
            {
                links = await footer.LinksAsync();
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                logger.LogWarning(exception, "The footer links of {Contributor} could not be read for the frame page.", footer.GetType().Name);
                continue;
            }

            if (links.FirstOrDefault(l => l.Href == href && Components.NavLinkDialog.IsAddress(l.Href) && NavigationItems.InFrame(l.Opens, l.Href, false)) is { } link)
            {
                return new NavEntry(key, link.Title, MudBlazor.Icons.Material.Outlined.Link, null, link.Href, false, NavOpenMode.InLayout, null, null, null);
            }
        }

        return null;
    }
}
