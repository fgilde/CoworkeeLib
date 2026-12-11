using Nextended.Core.Types;

namespace Coworkee.Client.Blazor.Navigation;

/// <summary>A node of the navigation tree: a group or a link.</summary>
public sealed class NavigationEntry : Hierarchical<NavigationEntry>
{
    public const char GroupSeparator = '/';

    public string Text { get; set; } = string.Empty;

    public string? Icon { get; set; }

    public string? Href { get; set; }

    public bool ForceLoad { get; set; }

    /// <summary>The key of the arranged entry (<see cref="NavEntry.Key"/>); null for groups and Home.</summary>
    public string? Key { get; set; }

    /// <summary>How the link opens: <see cref="Contracts.Settings.NavOpenMode.Standalone"/> in a new tab, else here (a page of the server or another site in a frame).</summary>
    public Contracts.Settings.NavOpenMode OpenMode { get; set; } = Contracts.Settings.NavOpenMode.InLayout;

    public override string ToString() => Text;

    /// <summary>
    /// The arranged navigation (Hrefs and open modes resolved, <see cref="VisibleNavigation"/>): links without a section first, then the sections in order; a section without links does not show.
    /// <paramref name="frameHref"/> gives the address of the frame page for an entry's key (<see cref="CoworkeePages.Href"/> of <see cref="NavigationItems.FrameHref"/>, null while the page is turned off: the entry then opens as it is).
    /// </summary>
    public static HashSet<NavigationEntry> Build(IReadOnlyList<NavSection> sections, IEnumerable<NavEntry> entries, string? homeTitle, Func<string, string?>? frameHref = null)
    {
        frameHref ??= NavigationItems.FrameHref;
        var root = new NavigationEntry { Children = [] };
        if (homeTitle is not null)
        {
            root.Children.Add(new NavigationEntry { Text = homeTitle, Icon = MudBlazor.Icons.Material.Outlined.Home, Href = "/" });
        }

        var list = entries.ToList();
        foreach (var entry in list.Where(e => e.Section is null))
        {
            root.Children.Add(Link(entry, null, frameHref));
        }

        var groups = new Dictionary<string, NavigationEntry>(StringComparer.Ordinal);
        foreach (var section in sections)
        {
            var cut = section.Path.LastIndexOf(GroupSeparator);
            var parent = cut < 0 ? root : groups[section.Path[..cut]];
            var group = new NavigationEntry { Text = section.Title, Icon = section.Icon, Children = [], Parent = cut < 0 ? null! : parent };
            parent.Children!.Add(group);
            groups[section.Path] = group;
        }

        foreach (var entry in list.Where(e => e.Section is not null))
        {
            var parent = groups[entry.Section!];
            parent.Children!.Add(Link(entry, parent, frameHref));
        }

        Prune(root);
        return root.Children;
    }

    // a page of the server or another site in the layout goes to the frame page, which finds it again by its key
    private static NavigationEntry Link(NavEntry e, NavigationEntry? parent, Func<string, string?> frameHref)
    {
        var frame = NavigationItems.InFrame(e.OpenMode, e.Href, e.ForceLoad) ? frameHref(e.Key) : null;
        return new()
        {
            Text = e.Title, Icon = e.Icon, Href = frame ?? e.Href, ForceLoad = frame is null && e.ForceLoad, Key = e.Key, OpenMode = e.OpenMode,
            Parent = parent!,
        };
    }

    // a section is a node with Children; one that ends up without links is dropped, recursively
    private static void Prune(NavigationEntry node)
    {
        foreach (var child in node.Children!.Where(c => c.Children is not null).ToList())
        {
            Prune(child);
            if (child.Children!.Count == 0)
            {
                node.Children!.Remove(child);
            }
        }

        // a section's own links come before its sub-sections
        var ordered = node.Children!.Where(c => c.Children is null).Concat(node.Children!.Where(c => c.Children is not null)).ToList();
        node.Children!.Clear();
        node.Children!.UnionWith(ordered);
    }
}
