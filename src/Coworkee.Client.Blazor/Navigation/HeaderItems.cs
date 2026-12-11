using System.Text.Json;
using System.Text.Json.Serialization;
using MudBlazor;

namespace Coworkee.Client.Blazor.Navigation;

/// <summary>The items of the app bar with their ids, and how the administrator's setting (<see cref="Contracts.Settings.HeaderSettings.Items"/>) arranges them.</summary>
public static class HeaderItems
{
    public const string Search = "search";
    public const string Language = "language";
    public const string Theme = "theme";
    public const string RightToLeft = "rtl";
    public const string DarkMode = "dark-mode";
    public const string Notifications = "notifications";
    public const string Role = "role";
    public const string User = "user";
    public const string Assistant = "assistant";
    public const string About = "about";

    /// <summary>Opens the current page in a new tab without the app's layout (<c>embed=1</c>).</summary>
    public const string Standalone = "standalone";

    private static readonly JsonSerializerOptions Json = Coworkee.Contracts.CoworkeeJson.Web;

    // app items keep their own small orders and sit between the search and the language menu, as before the header could be arranged
    public static IReadOnlyList<HeaderItem> BuiltIn { get; } =
    [
        new(Search, "Search", Icons.Material.Outlined.Search, -10_000),
        new(Language, "Language", Icons.Material.Outlined.Language, 10_000),
        new(Theme, "Theme", Icons.Material.Outlined.Palette, 10_100),
        new(RightToLeft, "Right to left", Icons.Material.Outlined.FormatTextdirectionRToL, 10_200),
        new(DarkMode, "Dark mode", Icons.Material.Outlined.DarkMode, 10_300),
        new(Notifications, "Notifications", Icons.Material.Outlined.Notifications, 10_400),
        new(Role, "Act as", Icons.Material.Outlined.Shield, 10_450),
        new(User, "Account", Icons.Material.Outlined.AccountCircle, 10_500),
        new(Assistant, "Assistant", Icons.Material.Outlined.AutoAwesome, 10_600),
        new(Standalone, "Open in a new tab without layout", Icons.Material.Outlined.OpenInNew, 10_650),
        new(About, "About", Icons.Material.Outlined.Info, 10_700),
    ];

    /// <summary>
    /// Ids of spacers start with this: a spacer pushes the items after it to the other end of its bar (a line in a menu). A bar without one keeps its
    /// items at the end (across the window, after the app's name) or at the top (at the side).
    /// </summary>
    public const string Spacer = "spacer";

    public static bool IsSpacer(string id) => id == Spacer || id.StartsWith(Spacer + "-", StringComparison.Ordinal);

    /// <summary>Own entries of the administrator: <c>link:n</c> or <c>kind:id</c> (<c>report:7</c>); they exist only where configured.</summary>
    public static bool IsOwn(string id) => id.IndexOf(':') > 0;

    public static HeaderItem SpacerItem(string id) => new(id, "Spacer", Icons.Material.Outlined.SpaceBar, 0);

    // the icon is the administrator's: plain shapes only, so it cannot carry markup into the bar
    private static HeaderItem OwnItem(string id, HeaderLink link)
    {
        var safe = link with { Icon = NavIcons.Safe(link.Icon, Icons.Material.Outlined.Link) };
        return new(id, safe.Title, safe.Icon, 0, Link: safe);
    }

    /// <summary>A spacer id the <paramref name="taken"/> ids do not use yet.</summary>
    public static string NewSpacerId(IEnumerable<string> taken)
    {
        var used = taken.ToHashSet(StringComparer.Ordinal);
        var id = Spacer;
        for (var n = 2; used.Contains(id); n++)
        {
            id = $"{Spacer}-{n}";
        }

        return id;
    }

    /// <summary>On phones these leave the bar for the overflow menu.</summary>
    public static IReadOnlySet<string> FoldOnPhones { get; } = new HashSet<string>(StringComparer.Ordinal) { Language, Theme, RightToLeft, DarkMode, Standalone, About };

    public static IReadOnlyList<HeaderItem> All(IEnumerable<IAppBarContributor> contributors)
    {
        var ids = new HashSet<string>(BuiltIn.Select(i => i.Id), StringComparer.Ordinal);
        var items = BuiltIn.ToList();
        foreach (var app in contributors.SelectMany(c => c.Items))
        {
            // the same component twice (other parameters) needs two keys
            var id = app.Id;
            for (var n = 2; !ids.Add(id); n++)
            {
                id = $"{app.Id}-{n}";
            }

            items.Add(new HeaderItem(id, app.Title, Icons.Material.Outlined.Extension, app.Order, app));
        }

        return items;
    }

    /// <summary>
    /// The configured items in their configured order; items the setting does not name follow the item before them in the default order,
    /// names of items that are gone are ignored. The account menu stays in a bar: without it nobody signs out.
    /// </summary>
    public static IReadOnlyList<(HeaderItem Item, HeaderPlacement Placement)> Arrange(IReadOnlyList<HeaderItem> available, IReadOnlyList<HeaderItemSetting> configured)
    {
        var defaults = available.OrderBy(i => i.Order).ToList();
        var byId = defaults.ToDictionary(i => i.Id, StringComparer.Ordinal);
        // spacers and own entries exist only where the administrator put them; a hidden one is gone
        var arranged = configured.Where(c => byId.ContainsKey(c.Id) || ((IsSpacer(c.Id) || (IsOwn(c.Id) && c.Link is not null)) && c.Placement != HeaderPlacement.Hidden)).DistinctBy(c => c.Id)
            .Select(c => (Item: byId.TryGetValue(c.Id, out var item) ? item : c.Link is { } link ? OwnItem(c.Id, link) : SpacerItem(c.Id), c.Placement)).ToList();
        for (var i = 0; i < defaults.Count; i++)
        {
            if (arranged.Exists(a => a.Item.Id == defaults[i].Id))
            {
                continue;
            }

            var at = 0;
            for (var before = i - 1; before >= 0 && at == 0; before--)
            {
                at = arranged.FindIndex(a => a.Item.Id == defaults[before].Id) + 1;
            }

            arranged.Insert(at, (defaults[i], HeaderPlacement.Bar));
        }

        return arranged.Select(a => a.Item.Id == User && a.Placement != HeaderPlacement.SecondBar ? (a.Item, HeaderPlacement.Bar) : a).ToList();
    }

    public static IReadOnlyList<HeaderItemSetting> Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return [];
        }

        try
        {
            // "newTab": true of links saved before the open mode is a new tab; the next save writes the open mode only
            return JsonSerializer.Deserialize<List<HeaderItemSetting>>(json, Json)?.Where(s => !string.IsNullOrWhiteSpace(s?.Id))
                .Select(s => s.Link is { LegacyNewTab: true } link
                    ? s with { Link = link with { OpenMode = link.OpenMode == Contracts.Settings.NavOpenMode.Default ? Contracts.Settings.NavOpenMode.Standalone : link.OpenMode, LegacyNewTab = false } }
                    : s)
                .ToList() ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    public static string Serialize(IEnumerable<HeaderItemSetting> items) => JsonSerializer.Serialize(items, Json);

    /// <summary>The key of the frame page (<see cref="NavigationItems.FrameHref"/>) for the own item <paramref name="id"/> of the app bar.</summary>
    public static string FrameKey(string id) => FrameKeyPrefix + id;

    /// <summary>Keys of the frame page that name an own item of the app bar, not an entry of the navigation.</summary>
    public const string FrameKeyPrefix = "header:";

    /// <summary>
    /// How an own item opens without the administrator's choice, by the same rules as the navigation's own entries: a target as its provider says, a
    /// link to another site in a new tab, one to a page of the app in the layout.
    /// </summary>
    public static Contracts.Settings.NavOpenMode DefaultOpenMode(HeaderLink link, IEnumerable<INavigationTargetProvider> providers) =>
        link.Target is { } target ? Resolved(NavigationTargets.OpenMode(providers, target)) : NavigationItems.LinkOpenMode(link.Href);

    /// <summary>How an own item opens: the administrator's choice, else <see cref="DefaultOpenMode"/>; never <see cref="Contracts.Settings.NavOpenMode.Default"/>.</summary>
    public static Contracts.Settings.NavOpenMode Opens(HeaderLink link, IEnumerable<INavigationTargetProvider> providers) =>
        link.OpenMode == Contracts.Settings.NavOpenMode.Default ? DefaultOpenMode(link, providers) : link.OpenMode;

    private static Contracts.Settings.NavOpenMode Resolved(Contracts.Settings.NavOpenMode mode) =>
        mode == Contracts.Settings.NavOpenMode.Default ? Contracts.Settings.NavOpenMode.InLayout : mode;
}
