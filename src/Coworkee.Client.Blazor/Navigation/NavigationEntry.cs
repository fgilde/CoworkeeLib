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

    public bool NewTab { get; set; }

    public override string ToString() => Text;

    /// <summary>The arranged navigation (Hrefs resolved): links without a section first, then the sections in order; a section without links does not show.</summary>
    public static HashSet<NavigationEntry> Build(IReadOnlyList<NavSection> sections, IEnumerable<NavEntry> entries, string? homeTitle)
    {
        var root = new NavigationEntry { Children = [] };
        if (homeTitle is not null)
        {
            root.Children.Add(new NavigationEntry { Text = homeTitle, Icon = MudBlazor.Icons.Material.Outlined.Home, Href = "/" });
        }

        var list = entries.ToList();
        foreach (var entry in list.Where(e => e.Section is null))
        {
            root.Children.Add(Link(entry, null));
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
            parent.Children!.Add(Link(entry, parent));
        }

        Prune(root);
        return root.Children;
    }

    private static NavigationEntry Link(NavEntry e, NavigationEntry? parent) =>
        new() { Text = e.Title, Icon = e.Icon, Href = e.Href, ForceLoad = e.ForceLoad, NewTab = e.NewTab, Parent = parent! };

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
