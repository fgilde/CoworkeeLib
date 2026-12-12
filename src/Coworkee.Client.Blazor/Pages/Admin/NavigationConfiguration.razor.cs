using Coworkee.Client.Blazor.Api;
using Coworkee.Client.Blazor.Components;
using Coworkee.Client.Blazor.Components.Data;
using Coworkee.Client.Blazor.Localization;
using Coworkee.Client.Blazor.Navigation;
using Coworkee.Contracts.Settings;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MudBlazor;
using MudBlazor.Extensions.Components;

namespace Coworkee.Client.Blazor.Pages.Admin;

/// <summary>
/// The navigation of the installation (<see cref="NavigationSettings.Items"/>) as a tree: sections are groups (their place in the tree is their path "A/B"),
/// links are leaves, every contributed link in its section and order, renamed, re-iconed, hidden or limited ("Visible for"), and own entries (reports, links).
/// Saved as a system wide setting; the code defaults are saved as none. Reloads when another administrator saves while this page holds no changes.
/// </summary>
public partial class NavigationConfiguration
{
    private List<NavNode>? _root;
    // depth first, as the tree shows them; recomputed after every change of the tree
    private List<NavSection> _sections = [];
    private NavNode? _selected;
    private MudExTreeEdit<NavNode>? _tree;
    private bool _expand;
    private readonly Dictionary<string, VisibleFor> _access = new(StringComparer.Ordinal);
    // the rules opened in this session: only they lose groups gone or out of reach on save
    private readonly HashSet<string> _edited = new(StringComparer.Ordinal);
    private IReadOnlyDictionary<Guid, string> _groupNames = new Dictionary<Guid, string>();
    private bool _busy;
    private int _dialogs;
    private bool _missed;
    private IReadOnlyList<(INavigationTargetProvider Provider, IReadOnlyList<NavigationTarget> Targets)> _pickable = [];
    // the setting as stored and the rows the page showed for it: a realtime reload waits while the page differs from them
    private string? _stored;
    private IReadOnlyList<NavItemSetting> _storedRows = [];
    private HashSet<string> _unavailable = new(StringComparer.OrdinalIgnoreCase);
    private string? _loaded;

    [Inject] private ICoworkeeApi Api { get; set; } = null!;

    [Inject] private Features.IFeaturesApi FeaturesApi { get; set; } = null!;

    [Inject] private IEnumerable<INavigationContributor> Contributors { get; set; } = null!;

    [Inject] private IEnumerable<INavigationTargetProvider> Providers { get; set; } = null!;

    [Inject] private IOptions<NavigationMenuOptions> MenuOptions { get; set; } = null!;

    [Inject] private CoworkeePages Pages { get; set; } = null!;

    [Inject] private ILogger<NavigationConfiguration> Logger { get; set; } = null!;

    [Inject] private CoworkeeLocalizer L { get; set; } = null!;

    [Inject] private ISnackbar Snackbar { get; set; } = null!;

    [Inject] private IDialogService Dialogs { get; set; } = null!;

    private NavigationMenuOptions Options => MenuOptions.Value;

    private IEnumerable<NavEntry> Entries => Nodes(_root).Select(n => n.Entry).OfType<NavEntry>();

    // the rows of the tree, with the stored rows this client cannot show carried along
    private string Current => NavigationItems.Serialize(NavigationItems.Carry(Linked, _storedRows, Rows(_sections, Entries, _access)));

    // every link of the code, not only those the administrator may open: the navigation is arranged for everyone
    private IReadOnlyList<CoworkeeNavItem> Linked => NavigationAccess.Linked(Contributors.SelectMany(c => c.Items), Pages, Options);

    // contributed links this app cannot show at all: the navigation is the installation's, so only what holds for every tenant and user counts, a
    // permission or a feature no module of the app defines (its module is not in the app); never the feature values of the administrator's tenant
    // or a link's own check for him. They stay arranged (the module may come back), the menu does not show them
    private async Task<HashSet<string>> UnavailableAsync()
    {
        var permissions = await DefinedAsync(async () => (await Api.GetPermissionDefinitionsAsync()).SelectMany(g => g.Permissions).Select(p => p.Name), "permission");
        var features = await DefinedAsync(async () => (await FeaturesApi.GetDefinitionsAsync()).SelectMany(g => g.Features).Select(f => f.Name), "feature");
        return Linked
            .Where(i => (i.Permission is { } permission && permissions?.Contains(permission) == false)
                || (i.Feature is { } feature && features?.Contains(feature) == false))
            .Select(i => i.Href)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    // null when the definitions could not be read (or none came): then nothing is marked by them
    private async Task<HashSet<string>?> DefinedAsync(Func<Task<IEnumerable<string>>> names, string kind)
    {
        try
        {
            var defined = (await names()).ToHashSet(StringComparer.Ordinal);
            return defined.Count > 0 ? defined : null;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            Logger.LogWarning(exception, "The {Kind} definitions could not be read; no link is marked as not available by them.", kind);
            return null;
        }
    }

    private bool Unavailable(NavEntry entry) => entry.Contributed is not null && _unavailable.Contains(entry.Key);

    private (IReadOnlyList<NavSection> Sections, IReadOnlyList<NavEntry> Entries) Arrange(IReadOnlyList<NavItemSetting> configured) =>
        NavigationItems.Arrange(Linked, Options, configured);

    protected override Task OnInitializedAsync() => LoadAsync();

    private Task LoadAsync(bool onlyWhenChanged = false) => Snackbar.RunAsync(async () =>
    {
        var values = (await Api.GetSettingsAsync(SettingScope.Global)).ToDictionary(v => v.Name, v => v.Value, StringComparer.Ordinal);
        var stored = values.GetValueOrDefault(NavigationSettings.Items);
        if (onlyWhenChanged && stored == _stored)
        {
            return;
        }

        _pickable = await NavigationTargets.PickableAsync(Providers, Logger);
        _unavailable = await UnavailableAsync();
        _storedRows = NavigationItems.Parse(stored);
        var (sections, entries) = Arrange(_storedRows);
        _access.Clear();
        _edited.Clear();
        foreach (var entry in entries.Where(e => e.Rule is not null))
        {
            _access.TryAdd(entry.Key, entry.Rule!);
        }

        _groupNames = await VisibleFor.GroupNamesAsync(Api, _access.Values, _groupNames);

        Show(sections, entries);
        _stored = stored;
        _loaded = Current;
    });

    // another administrator saved: show it, unless this page holds changes of its own
    private async Task SettingsChangedAsync()
    {
        if (_dialogs > 0)
        {
            _missed = true;
            return;
        }

        if (!_busy && _root is not null && Current == _loaded)
        {
            await LoadAsync(onlyWhenChanged: true);
        }
    }

    // the defaults replace the editor's state only; Save stores them, Discard brings the stored ones back
    private async Task ResetAsync()
    {
        if (!await Dialogs.ConfirmAsync(L["Reset to defaults"], L["Replace the navigation with the defaults? Your arrangement is gone once you save."], L["Reset"], L["Cancel"],
                Icons.Material.Outlined.RestartAlt))
        {
            return;
        }

        _access.Clear();
        var (sections, entries) = Arrange([]);
        Show(sections, entries);
    }

    private void Show(IReadOnlyList<NavSection> sections, IReadOnlyList<NavEntry> entries)
    {
        _root = Tree(sections, entries);
        _selected = null;
        _sections = Normalize(_root);
        _expand = true;
    }

    protected override void OnAfterRender(bool firstRender)
    {
        // a new tree starts open, as the first one does
        if (_expand && _tree is not null)
        {
            _expand = false;
            _tree.ExpandAll();
        }
    }

    // the sections in their order with their links first, as the menu shows them
    private static List<NavNode> Tree(IReadOnlyList<NavSection> sections, IEnumerable<NavEntry> entries)
    {
        var root = new List<NavNode>();
        var groups = sections.ToDictionary(s => s.Path, NavNode.Of, StringComparer.Ordinal);
        List<NavNode> ListOf(string? path) => path is not null && groups.TryGetValue(path, out var group) ? group.Children! : root;
        foreach (var entry in entries)
        {
            ListOf(entry.Section).Add(NavNode.Of(entry));
        }

        foreach (var section in sections)
        {
            ListOf(Parent(section.Path)).Add(groups[section.Path]);
        }

        return root;
    }

    // the place in the tree is the truth: links before sub-sections (the menu's order), a section's path from its parents, a link's section from its parent
    private static List<NavSection> Normalize(List<NavNode> root)
    {
        var sections = new List<NavSection>();
        void Walk(List<NavNode> list, string? path)
        {
            var ordered = list.Where(n => n.Children is null).Concat(list.Where(n => n.Children is not null)).ToList();
            list.Clear();
            list.AddRange(ordered);
            foreach (var node in list)
            {
                if (node.Entry is { } entry)
                {
                    node.Entry = entry with { Section = path };
                    continue;
                }

                var name = Name(node.Section!.Path);
                node.Section = node.Section with { Path = path is null ? name : path + NavigationEntry.GroupSeparator + name };
                sections.Add(node.Section);
                Walk(node.Children!, node.Section.Path);
            }
        }

        Walk(root, null);
        return sections;
    }

    private static IEnumerable<NavNode> Nodes(IEnumerable<NavNode>? list) =>
        (list ?? []).SelectMany(n => n.Children is null ? new[] { n } : Nodes(n.Children).Prepend(n));

    private List<NavNode> ListOf(NavNode? parent) => parent is null ? _root! : parent.Children!;

    // the links a section shows, its sub-sections' included: a section without any does not show
    private static int Links(NavNode section) => section.Children!.Sum(n => n.Entry is { } entry ? entry.Hidden ? 0 : 1 : Links(n));

    private string Text(NavNode node) => node.Entry is { } entry ? entry.Contributed is null ? entry.Title : L[entry.Title] : L[node.Section!.Title];

    // contributed links are hidden, not deleted; a section goes only without sub-sections and links that show (hidden ones move to its parent)
    private bool CanChange(MudExTreeEditChange<NavNode> change) => change.Kind switch
    {
        MudExTreeEditChangeKind.Removed => change.Node.Entry is { } entry ? entry.Contributed is null : change.Node.Children!.All(n => n.Entry is { Hidden: true }),
        MudExTreeEditChangeKind.Moved or MudExTreeEditChangeKind.Added => Fits(change),
        _ => false,
    };

    private bool Fits(MudExTreeEditChange<NavNode> change)
    {
        var target = ListOf(change.NewParent);
        // a section's name is part of its path: two of one name side by side would be one
        if (change.Node.Section is { } section && target.Exists(n => n != change.Node && n.Section is { } other && Name(other.Path) == Name(section.Path)))
        {
            return false;
        }

        if (change.Kind != MudExTreeEditChangeKind.Moved || change.OldParent != change.NewParent)
        {
            // into another list it lands among its kind (Normalize)
            return true;
        }

        // within its list links stay before sub-sections
        var list = target.ToList();
        list.RemoveAt(change.OldIndex);
        list.Insert(change.NewIndex, change.Node);
        return list.SkipWhile(n => n.Children is null).All(n => n.Children is not null);
    }

    private void Changed(MudExTreeEditChange<NavNode> change)
    {
        if (change.Kind == MudExTreeEditChangeKind.Removed)
        {
            if (change.Node.Entry is { } entry)
            {
                _access.Remove(entry.Key);
            }
            else
            {
                var hidden = change.Node.Children!.ToList();
                change.Node.Children!.Clear();
                ListOf(change.OldParent).InsertRange(change.OldIndex, hidden);
            }
        }

        _sections = Normalize(_root!);
        _tree?.Refresh();
    }

    // the sections a node can move into by its menu: not where it is, not into itself, not beside a section of its name
    private IEnumerable<NavNode> Targets(NavNode node)
    {
        var parent = _tree?.ParentOf(node);
        HashSet<NavNode> below = node.Children is null ? [] : Nodes(node.Children).Prepend(node).ToHashSet();
        return Nodes(_root).Where(n => n.Section is not null && n != parent && !below.Contains(n)
                                       && !(node.Section is { } section && n.Children!.Exists(c => c.Section is { } other && Name(other.Path) == Name(section.Path))));
    }

    private async Task MoveIntoAsync(NavNode node, NavNode? section) =>
        await _tree!.MoveAsync(node, section!, node.Entry is null ? int.MaxValue : ListOf(section).Count(n => n.Children is null));

    private static string? Parent(string path) => path.LastIndexOf(NavigationEntry.GroupSeparator) is var cut and >= 0 ? path[..cut] : null;

    private static string Name(string path) => path[(path.LastIndexOf(NavigationEntry.GroupSeparator) + 1)..];

    // "Administration / Identity", the titles as the navigation shows them
    private string SectionLabel(string path) =>
        string.Join(" / ", _sections.Where(s => path == s.Path || path.StartsWith(s.Path + NavigationEntry.GroupSeparator, StringComparison.Ordinal)).Select(s => L[s.Title]));

    // the providers offer the administrator only what they may open: gone, or not shared with them; it stays as it is, only its own sharing is unknown here
    private bool NotOffered(NavEntry entry) => entry.Target is { } target && NavigationTargets.Find(_pickable, target) is null;

    // a menu closes only after its item's click finished: a dialog opened from it runs on its own, or the menu would stay open behind the dialog
    private void Detached(Func<Task> dialog) => _ = InvokeAsync(async () =>
    {
        await Snackbar.RunAsync(() => WithDialogAsync(dialog));
        StateHasChanged();
    });

    // a reload under an open dialog would replace the node it edits: another administrator's save waits until the dialog is closed
    private async Task WithDialogAsync(Func<Task> dialog)
    {
        _dialogs++;
        try
        {
            await dialog();
        }
        finally
        {
            if (--_dialogs == 0 && _missed)
            {
                _missed = false;
                await SettingsChangedAsync();
            }
        }
    }

    private void ToggleHidden(NavNode node)
    {
        if (node.Entry is { Contributed: not null } entry)
        {
            node.Entry = entry with { Hidden = !entry.Hidden };
        }
    }

    // the code's title as shown (left or typed back) stays the code's, so it keeps following the translations
    private string Kept(string shown, string original) => shown == L[original] ? original : shown;

    private async Task EditAsync(NavNode node)
    {
        if (node.Section is not null)
        {
            await EditSectionAsync(node);
            return;
        }

        var entry = node.Entry!;
        var link = entry.Contributed is null && entry.Target is null;
        var title = Text(node);
        if (await NavLinkDialog.EditAsync(Dialogs, L["Edit {0}", title], new NavLinkInput(title, entry.Href ?? string.Empty, entry.Icon, entry.OpenMode), withAddress: link,
                openMode: DefaultOpenMode(entry)) is not { } input)
        {
            return;
        }

        node.Entry = node.Entry! with
        {
            Title = entry.Contributed is { } code ? Kept(input.Title, code.Title) : input.Title,
            Icon = input.Icon ?? entry.Icon,
            Href = link ? input.Href : entry.Href,
            OpenMode = input.OpenMode,
        };
    }

    private async Task EditSectionAsync(NavNode node)
    {
        var section = node.Section!;
        var title = L[section.Title];
        if (await NavLinkDialog.EditAsync(Dialogs, L["Edit {0}", title], new NavLinkInput(title, string.Empty, section.Icon), withAddress: false) is not { } input)
        {
            return;
        }

        // only the title changes, not the path: the saved links of the section stay in it
        node.Section = node.Section! with { Title = Kept(input.Title, Name(section.Path)), Icon = input.Icon ?? section.Icon };
        _sections = Normalize(_root!);
    }

    // where new entries go: the selected section, or the section of the selected link
    private NavNode? Into => _selected is { Section: not null } ? _selected : _selected is null ? null : _tree?.ParentOf(_selected);

    private async Task AddSectionAsync()
    {
        if (await NavLinkDialog.EditAsync(Dialogs, L["Add section"], new NavLinkInput(string.Empty, string.Empty, Icons.Material.Outlined.Folder), withAddress: false) is not { } input)
        {
            return;
        }

        var name = input.Title.Replace(NavigationEntry.GroupSeparator, ' ').Trim();
        if (name.Length == 0)
        {
            Snackbar.Add(L["A section needs a name."], Severity.Warning);
            return;
        }

        var into = Into;
        var unique = name;
        for (var n = 2; ListOf(into).Exists(s => s.Section is { } other && Name(other.Path) == unique); n++)
        {
            unique = $"{name} {n}";
        }

        var node = NavNode.Of(new NavSection(unique, input.Title, input.Icon ?? Icons.Material.Outlined.Folder));
        if (await _tree!.InsertAsync(node, into!))
        {
            await _tree.SelectAsync(node);
        }
    }

    private async Task AddLinkAsync()
    {
        if (await NavLinkDialog.EditAsync(Dialogs, L["Add link"], openMode: NavOpenMode.InLayout) is not { } input)
        {
            return;
        }

        var key = NavigationItems.NewLinkKey(Entries.Select(e => e.Key));
        await AddOwnAsync(new NavEntry(key, input.Title, input.Icon ?? Icons.Material.Outlined.Link, null, input.Href, false, input.OpenMode, null, null, null));
    }

    private async Task AddReportAsync(INavigationTargetProvider provider, NavigationTarget target)
    {
        var key = $"{provider.Kind}:{target.Id}";
        if (!Entries.Any(e => e.Key == key))
        {
            await AddOwnAsync(new NavEntry(key, target.Title, provider.Icon, null, null, false, NavOpenMode.Default, null, null, key));
        }
    }

    // a new own entry ends the links of the section it goes into
    private async Task AddOwnAsync(NavEntry entry)
    {
        var into = Into;
        var node = NavNode.Of(entry);
        if (await _tree!.InsertAsync(node, into!, ListOf(into).Count(n => n.Children is null)))
        {
            await _tree.SelectAsync(node);
        }
    }

    // how the entry opens without the administrator's choice: as the code, the target's provider or the address says
    private NavOpenMode DefaultOpenMode(NavEntry entry) =>
        NavigationItems.DefaultOpenMode(entry, entry.Target is { } target ? NavigationTargets.OpenMode(Providers, target) : NavOpenMode.InLayout);

    private bool OpensInNewTab(NavEntry entry) => (entry.OpenMode == NavOpenMode.Default ? DefaultOpenMode(entry) : entry.OpenMode) == NavOpenMode.Standalone;

    private VisibleFor Access(string key) => _access.GetValueOrDefault(key) ?? new VisibleFor();

    // what already limits the entry on its own: a report's sharing, a contributed link's permission, feature or tenant
    private string? InheritedAccess(NavEntry entry)
    {
        if (entry.Target is { } target)
        {
            return NavigationTargets.Find(_pickable, target)?.Access;
        }

        if (entry.Contributed is not { } item)
        {
            return null;
        }

        var needs = new List<string>();
        if (item.Permission is { } permission)
        {
            needs.Add(L["Needs permission {0}", permission]);
        }

        if (item.Feature is { } feature)
        {
            needs.Add(L["Needs feature {0}", feature]);
        }

        if (item.HostOnly)
        {
            needs.Add(L["Only for users of the system tenant"]);
        }

        return needs.Count == 0 ? null : string.Join(", ", needs);
    }

    private async Task EditAccessAsync(NavNode node)
    {
        var entry = node.Entry!;
        if (await VisibleForDialog.EditAsync(Dialogs, L["Visible for {0}", Text(node)], Access(entry.Key), InheritedAccess(entry), _groupNames) is not { } chosen)
        {
            return;
        }

        VisibleFor.Apply(_access, entry.Key, chosen);
        _edited.Add(entry.Key);
        _groupNames = await VisibleFor.GroupNamesAsync(Api, _access.Values, _groupNames);
    }

    // a row for every section (its place) and every link; titles and icons only where they differ from the code's
    private IEnumerable<NavItemSetting> Rows(IEnumerable<NavSection> sections, IEnumerable<NavEntry> entries, IReadOnlyDictionary<string, VisibleFor> access)
    {
        foreach (var section in sections)
        {
            yield return new NavItemSetting(
                Section: section.Path, Title: section.Title == Name(section.Path) ? null : section.Title, Icon: section.Icon == Options.GroupIcon(section.Path) ? null : section.Icon);
        }

        foreach (var entry in entries)
        {
            var rule = access.GetValueOrDefault(entry.Key)?.Compact() ?? new VisibleFor();
            var code = entry.Contributed;
            yield return new NavItemSetting(
                entry.Key, entry.Section, code is null || entry.Title != code.Title ? entry.Title : null, code is null || entry.Icon != code.Icon ? entry.Icon : null,
                entry.Hidden, rule.Permissions, rule.Match, rule.Groups, code is null ? entry.Href : null, entry.Target, entry.OpenMode);
        }
    }

    private async Task SaveAsync()
    {
        _busy = true;
        try
        {
            await VisibleFor.DropUnknownGroupsAsync(Api, _access, _edited);
            var (sections, entries) = Arrange([]);
            var defaults = Tree(sections, entries);
            var defaultSections = Normalize(defaults);
            var navigation = Current;
            // the default navigation is saved as none, so links added later keep finding their default place
            var saved = navigation == NavigationItems.Serialize(Rows(defaultSections, Nodes(defaults).Select(n => n.Entry).OfType<NavEntry>(), new Dictionary<string, VisibleFor>()))
                ? null
                : navigation;
            if (await Snackbar.RunAsync(
                    () => Api.SetSettingsAsync(SettingScope.Global, new Dictionary<string, string?>(StringComparer.Ordinal) { [NavigationSettings.Items] = saved }),
                    L["Saved"]))
            {
                _stored = saved;
                _loaded = navigation;
            }
        }
        finally
        {
            _busy = false;
        }
    }
}

/// <summary>A node of the navigation editor: a section (<see cref="Children"/> are its links, then its sub-sections) or a link (<see cref="Entry"/>).</summary>
internal sealed class NavNode
{
    private NavNode()
    {
    }

    public NavSection? Section { get; set; }

    public NavEntry? Entry { get; set; }

    /// <summary>The section's links and sub-sections; null for a link.</summary>
    public List<NavNode>? Children { get; private init; }

    public string Icon => Entry?.Icon ?? Section!.Icon;

    public static NavNode Of(NavSection section) => new() { Section = section, Children = [] };

    public static NavNode Of(NavEntry entry) => new() { Entry = entry };
}
