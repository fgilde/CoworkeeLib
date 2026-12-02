using System.Text.Json;
using System.Text.RegularExpressions;
using Coworkee.Client.Blazor.Components;
using MudBlazor;

namespace Coworkee.Client.Blazor.Navigation;

/// <summary>A section of the navigation (path "A/B" nests), its display name and icon.</summary>
public sealed record NavSection(string Path, string Title, string Icon);

/// <summary>
/// A link of the navigation as arranged: <see cref="Key"/> is the address of a contributed link (<see cref="Contributed"/>) or the key of an own entry
/// (<c>link:n</c>, <c>kind:id</c> with a <see cref="Target"/>). <see cref="Hidden"/> ones are listed for the editor; the menu skips them.
/// </summary>
public sealed record NavEntry(
    string Key, string Title, string Icon, string? Section, string? Href, bool ForceLoad, bool NewTab, VisibleFor? Rule, CoworkeeNavItem? Contributed, string? Target, bool Hidden = false);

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
        var defaults = defaultItems.Select(i => new NavEntry(i.Href, i.Title, i.Icon, i.Group, i.Href, i.ForceLoad, false, null, i, null)).DistinctBy(e => e.Key, StringComparer.OrdinalIgnoreCase).ToList();
        var byKey = defaults.ToDictionary(e => e.Key, StringComparer.OrdinalIgnoreCase);

        // a row saved under a link's former address applies to it; the editor's next save stores the current one
        var renamed = contributed.SelectMany(i => (i.FormerHrefs ?? []).Select(former => (Former: former, i.Href)))
            .DistinctBy(r => r.Former, StringComparer.OrdinalIgnoreCase).ToDictionary(r => r.Former, r => r.Href, StringComparer.OrdinalIgnoreCase);
        var rows = configured.Where(c => !string.IsNullOrWhiteSpace(c.Key))
            .Select(c => renamed.TryGetValue(c.Key!, out var current) ? c with { Key = current } : c)
            .DistinctBy(c => c.Key, StringComparer.OrdinalIgnoreCase).ToList();
        var entries = new List<NavEntry>();
        foreach (var row in rows)
        {
            if (byKey.TryGetValue(row.Key!, out var entry))
            {
                entries.Add(entry with
                {
                    Title = row.Title ?? entry.Title, Icon = NavIcons.Safe(row.Icon, entry.Icon), Section = Path(row.Section),
                    Rule = Rule(row), NewTab = row.NewTab, Hidden = row.Hidden,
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
                    link ? row.Href : null, false, row.NewTab, Rule(row), null, link ? null : row.Target ?? row.Key, row.Hidden));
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
            return JsonSerializer.Deserialize<List<NavItemSetting>>(json, Json)?.Where(s => s is not null).ToList() ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    public static string Serialize(IEnumerable<NavItemSetting> items) => JsonSerializer.Serialize(items, Json);
}
