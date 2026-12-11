using System.Text.Json;
using System.Text.RegularExpressions;
using Coworkee.Client.Blazor.Components;
using Coworkee.Contracts;
using Coworkee.Contracts.Settings;
using MudBlazor;

namespace Coworkee.Client.Blazor.Navigation;

/// <summary>A section of the navigation (path "A/B" nests), its display name and icon.</summary>
public sealed record NavSection(string Path, string Title, string Icon);

/// <summary>
/// A link of the navigation as arranged: <see cref="Key"/> is the address of a contributed link (<see cref="Contributed"/>) or the key of an own entry
/// (<c>link:n</c>, <c>kind:id</c> with a <see cref="Target"/>). <see cref="Hidden"/> ones are listed for the editor; the menu skips them.
/// <see cref="OpenMode"/> is the administrator's choice (<see cref="NavOpenMode.Default"/>: none); <see cref="VisibleNavigation"/> answers how it opens.
/// </summary>
public sealed record NavEntry(
    string Key, string Title, string Icon, string? Section, string? Href, bool ForceLoad, NavOpenMode OpenMode, VisibleFor? Rule, CoworkeeNavItem? Contributed, string? Target,
    bool Hidden = false);

/// <summary>How the administrator's setting (<see cref="Contracts.Settings.NavigationSettings.Items"/>) arranges the contributed links.</summary>
public static partial class NavigationItems
{
    public const string LinkKind = "link";

    private static readonly JsonSerializerOptions Json = Coworkee.Contracts.CoworkeeJson.Web;

    /// <summary>
    /// Entries in display order (top level first, then section by section) and the sections. Rows in their order; links the setting does not name keep their
    /// code section and follow their default neighbour, rows of links that are gone are ignored; links hidden in code never appear.
    /// </summary>
    public static (IReadOnlyList<NavSection> Sections, IReadOnlyList<NavEntry> Entries) Arrange(
        IReadOnlyList<CoworkeeNavItem> contributed, NavigationMenuOptions options, IReadOnlyList<NavItemSetting> configured)
    {
        var arrangedItems = contributed.Select(options.Arrange).Where(i => !options.IsHidden(i)).ToList();
        var defaultItems = NavigationTree.Ungrouped(arrangedItems, options).Concat(NavigationTree.Groups(arrangedItems, options).SelectMany(g => g.Items)).ToList();
        // two contributed links on one address are one entry (the first wins)
        var defaults = defaultItems.Select(i => new NavEntry(i.Href, i.Title, i.Icon, i.Group, i.Href, i.ForceLoad, NavOpenMode.Default, null, i, null)).DistinctBy(e => e.Key, StringComparer.OrdinalIgnoreCase).ToList();
        var byKey = defaults.ToDictionary(e => e.Key, StringComparer.OrdinalIgnoreCase);

        // a row saved under a link's former address applies to it; the editor's next save stores the current one
        var renamed = Renamed(contributed);
        var rows = configured.Where(c => !string.IsNullOrWhiteSpace(c.Key))
            .Select(c => Current(c, renamed))
            .DistinctBy(c => c.Key, StringComparer.OrdinalIgnoreCase).ToList();
        var entries = new List<NavEntry>();
        foreach (var row in rows)
        {
            if (byKey.TryGetValue(row.Key!, out var entry))
            {
                entries.Add(entry with
                {
                    Title = row.Title ?? entry.Title, Icon = NavIcons.Safe(row.Icon, entry.Icon), Section = Path(row.Section),
                    Rule = Rule(row), OpenMode = row.OpenMode, Hidden = row.Hidden,
                });
            }
            else if (IsOwn(row.Key!))
            {
                var link = row.Key!.StartsWith(LinkKind + ":", StringComparison.Ordinal);
                // a hand-edited address that is not relative or http(s) (javascript:, data:, //host) is no entry, neither in the menu nor in the editor
                if (link && !NavLinkDialog.IsAddress(row.Href))
                {
                    continue;
                }

                entries.Add(new NavEntry(row.Key!, row.Title ?? row.Key!, NavIcons.Safe(row.Icon, link ? Icons.Material.Outlined.Link : Icons.Material.Outlined.Article), Path(row.Section),
                    link ? row.Href : null, false, row.OpenMode, Rule(row), null, link ? null : row.Target ?? row.Key, row.Hidden));
            }
        }

        for (var i = 0; i < defaults.Count; i++)
        {
            if (entries.Exists(e => e.Key.Equals(defaults[i].Key, StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }

            var at = 0;
            for (var before = i - 1; before >= 0 && at == 0; before--)
            {
                at = entries.FindIndex(e => e.Key.Equals(defaults[before].Key, StringComparison.OrdinalIgnoreCase)) + 1;
            }

            entries.Insert(at, defaults[i]);
        }

        var sections = ArrangeSections(arrangedItems, options, configured, entries);
        var order = sections.Select((s, n) => (s.Path, n)).ToDictionary(x => x.Path, x => x.n, StringComparer.Ordinal);
        var sorted = entries.Select((e, n) => (e, n)).OrderBy(x => x.e.Section is null ? -1 : order[x.e.Section]).ThenBy(x => x.n).Select(x => x.e).ToList();
        return (sections, sorted);
    }

    private static List<NavSection> ArrangeSections(List<CoworkeeNavItem> items, NavigationMenuOptions options, IReadOnlyList<NavItemSetting> configured, List<NavEntry> entries)
    {
        var sectionRows = configured.Where(c => string.IsNullOrWhiteSpace(c.Key) && Path(c.Section) is not null).DistinctBy(c => Path(c.Section), StringComparer.Ordinal).ToList();
        // a code section comes back only while a link still lives in it: one the administrator deleted or nested elsewhere stays gone
        var defaults = WithParents(NavigationTree.Groups(items, options).Select(g => g.Title).Where(p => entries.Exists(e => e.Section == p))).ToList();
        var paths = sectionRows.Select(r => Path(r.Section)!).ToList();
        for (var i = 0; i < defaults.Count; i++)
        {
            if (paths.Contains(defaults[i]))
            {
                continue;
            }

            var at = 0;
            for (var before = i - 1; before >= 0 && at == 0; before--)
            {
                at = paths.IndexOf(defaults[before]) + 1;
            }

            paths.Insert(at, defaults[i]);
        }

        // sections only a link names come last
        paths.AddRange(entries.Select(e => e.Section).OfType<string>().Distinct(StringComparer.Ordinal).Where(p => !paths.Contains(p)).ToList());
        return WithParents(paths).Select(p =>
        {
            var row = sectionRows.Find(r => Path(r.Section) == p);
            return new NavSection(p, row?.Title ?? p[(p.LastIndexOf(NavigationEntry.GroupSeparator) + 1)..], NavIcons.Safe(row?.Icon, options.GroupIcon(p)));
        }).ToList();
    }

    // a nested section needs its parents before it
    private static IEnumerable<string> WithParents(IEnumerable<string> paths)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var path in paths)
        {
            var parts = path.Split(NavigationEntry.GroupSeparator, StringSplitOptions.RemoveEmptyEntries);
            for (var n = 1; n <= parts.Length; n++)
            {
                var prefix = string.Join(NavigationEntry.GroupSeparator, parts.Take(n));
                if (seen.Add(prefix))
                {
                    yield return prefix;
                }
            }
        }
    }

    private static string? Path(string? section)
    {
        var parts = (section ?? string.Empty).Split(NavigationEntry.GroupSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return parts.Length == 0 ? null : string.Join(NavigationEntry.GroupSeparator, parts);
    }

    private static VisibleFor? Rule(NavItemSetting row) => new VisibleFor(row.Permissions, row.Match, row.Groups) is { IsEmpty: false } rule ? rule : null;

    // "link:n" or "kind:id" with a plain kind; an address (https://..., mailto:...) of a contributed link that is gone is not an own entry
    private static bool IsOwn(string key) =>
        OwnKey().IsMatch(key) && !(key.Contains("://", StringComparison.Ordinal) || key.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase));

    [GeneratedRegex("^[a-z][a-z0-9-]*:.+$")]
    private static partial Regex OwnKey();

    /// <summary>A key <c>link:n</c> the <paramref name="taken"/> keys do not use yet.</summary>
    public static string NewLinkKey(IEnumerable<string> taken)
    {
        var used = taken.ToHashSet(StringComparer.Ordinal);
        var n = 1;
        while (used.Contains($"{LinkKind}:{n}"))
        {
            n++;
        }

        return $"{LinkKind}:{n}";
    }

    public static IReadOnlyList<NavItemSetting> Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return [];
        }

        try
        {
            // "newTab": true of rows saved before the open mode is a new tab; the next save writes the open mode only
            return JsonSerializer.Deserialize<List<NavItemSetting>>(json, Json)?.Where(s => s is not null)
                .Select(s => s.LegacyNewTab ? s with { OpenMode = s.OpenMode == NavOpenMode.Default ? NavOpenMode.Standalone : s.OpenMode, LegacyNewTab = false } : s)
                .ToList() ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    public static string Serialize(IEnumerable<NavItemSetting> items) => JsonSerializer.Serialize(items, Json);

    /// <summary>
    /// <paramref name="rows"/> as the editor writes them, with what it cannot know from the <paramref name="stored"/> rows: rows of links the
    /// <paramref name="contributed"/> code does not have (a module or feature missing from this client) stay, each after the stored row it followed, and
    /// the unknown properties of a row (<see cref="NavItemSetting.Extra"/>) go with it.
    /// </summary>
    public static List<NavItemSetting> Carry(IReadOnlyList<CoworkeeNavItem> contributed, IReadOnlyList<NavItemSetting> stored, IEnumerable<NavItemSetting> rows)
    {
        static string Id(NavItemSetting row) => string.IsNullOrWhiteSpace(row.Key) ? "section:" + Path(row.Section) : row.Key.ToUpperInvariant();
        var known = contributed.SelectMany(i => (i.FormerHrefs ?? []).Prepend(i.Href)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        // rows stored under a link's former address belong to its current one, like in Arrange
        var renamed = Renamed(contributed);
        var current = stored.Select(r => Current(r, renamed)).ToList();
        var extras = current.Where(r => r.Extra is { Count: > 0 }).DistinctBy(Id).ToDictionary(Id, r => r.Extra);
        var result = rows.Select(r => extras.TryGetValue(Id(r), out var extra) ? r with { Extra = extra } : r).ToList();
        for (var i = 0; i < current.Count; i++)
        {
            var row = current[i];
            if (string.IsNullOrWhiteSpace(row.Key) || IsOwn(row.Key) || known.Contains(row.Key) || result.Exists(r => Id(r) == Id(row)))
            {
                continue;
            }

            var at = 0;
            for (var before = i - 1; before >= 0 && at == 0; before--)
            {
                at = result.FindIndex(r => Id(r) == Id(current[before])) + 1;
            }

            result.Insert(at, row);
        }

        return result;
    }

    // former addresses of contributed links to their current one
    private static Dictionary<string, string> Renamed(IEnumerable<CoworkeeNavItem> contributed) =>
        contributed.SelectMany(i => (i.FormerHrefs ?? []).Select(former => (Former: former, i.Href)))
            .DistinctBy(r => r.Former, StringComparer.OrdinalIgnoreCase).ToDictionary(r => r.Former, r => r.Href, StringComparer.OrdinalIgnoreCase);

    private static NavItemSetting Current(NavItemSetting row, Dictionary<string, string> renamed) =>
        row.Key is { } key && renamed.TryGetValue(key, out var href) ? row with { Key = href } : row;

    /// <summary>The page that shows a server page or an external site of an entry in a frame inside the layout; it takes the entry's key only.</summary>
    public const string FramePath = "view";

    /// <summary>The address of <see cref="FramePath"/> for the entry <paramref name="key"/>.</summary>
    public static string FrameHref(string key) => $"/{FramePath}?entry={Uri.EscapeDataString(key)}";

    /// <summary>
    /// How the entry opens when the administrator chose nothing: as its code says (contributed links; undeclared like an own link by their address), as its
    /// target's provider says (<paramref name="target"/>), an own link to another site in a new tab and one to a page of the app in the layout.
    /// </summary>
    public static NavOpenMode DefaultOpenMode(NavEntry entry, NavOpenMode target = NavOpenMode.InLayout) => entry switch
    {
        { Contributed: { } code } => code.OpenMode == NavOpenMode.Default ? LinkOpenMode(code.Href) : code.OpenMode,
        { Target: not null } => target == NavOpenMode.Default ? NavOpenMode.InLayout : target,
        _ => LinkOpenMode(entry.Href),
    };

    /// <summary>How an own link to <paramref name="href"/> opens by default: another site in a new tab, a page of the app in the layout.</summary>
    public static NavOpenMode LinkOpenMode(string? href) => WebAddress.IsWeb(href) ? NavOpenMode.Standalone : NavOpenMode.InLayout;

    /// <summary>How the entry opens: the administrator's choice, else <see cref="DefaultOpenMode"/>; never <see cref="NavOpenMode.Default"/>.</summary>
    public static NavOpenMode Opens(NavEntry entry, NavOpenMode target = NavOpenMode.InLayout) =>
        entry.OpenMode == NavOpenMode.Default ? DefaultOpenMode(entry, target) : entry.OpenMode;

    /// <summary>In the layout, a page of the server or another site is no page of the app: it shows in a frame (<see cref="FramePath"/>).</summary>
    public static bool InFrame(NavOpenMode opens, string? href, bool forceLoad) => opens == NavOpenMode.InLayout && (forceLoad || WebAddress.IsWeb(href));

    /// <summary>The address a new tab opens: a page of the app without its layout (<c>embed=1</c>), a page of the server or another site as it is.</summary>
    public static string StandaloneHref(string href, bool forceLoad) => forceLoad || WebAddress.IsWeb(href) ? href : WithEmbed(href);

    /// <summary><paramref name="href"/> with <c>embed=1</c> in its query (other parameters and the fragment kept): the page without the app's layout.</summary>
    public static string WithEmbed(string href)
    {
        var cut = href.IndexOf('#');
        var (address, fragment) = cut < 0 ? (href, string.Empty) : (href[..cut], href[cut..]);
        cut = address.IndexOf('?');
        var (path, query) = cut < 0 ? (address, string.Empty) : (address[..cut], address[(cut + 1)..]);
        var parameters = query.Split('&', StringSplitOptions.RemoveEmptyEntries).Where(p => p != "embed" && !p.StartsWith("embed=", StringComparison.Ordinal)).Append("embed=1");
        return $"{path}?{string.Join('&', parameters)}{fragment}";
    }
}
