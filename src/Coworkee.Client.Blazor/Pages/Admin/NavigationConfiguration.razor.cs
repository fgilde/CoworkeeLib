using Coworkee.Client.Blazor.Api;
using Coworkee.Client.Blazor.Components;
using Coworkee.Client.Blazor.Localization;
using Coworkee.Client.Blazor.Navigation;
using Coworkee.Contracts.Settings;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MudBlazor;

namespace Coworkee.Client.Blazor.Pages.Admin;

/// <summary>
/// The navigation of the installation (<see cref="NavigationSettings.Items"/>): every contributed link in its section and order, renamed, re-iconed, hidden or
/// limited ("Visible for"), the sections themselves, and own entries (reports, links). Saved as a system wide setting; the code defaults are saved as none.
/// </summary>
public partial class NavigationConfiguration
{
    private const string TopZone = "top";
    private const string HiddenZone = "hidden";
    private const string SectionPrefix = "section:";

    // sections depth first (a section's sub-sections right after it); entries grouped by zone, so the list order is the order within each zone
    private List<NavSection>? _sections;
    private List<NavEntry>? _entries;
    private readonly Dictionary<string, VisibleFor> _access = new(StringComparer.Ordinal);
    // the rules opened in this session: only they lose groups gone or out of reach on save
    private readonly HashSet<string> _edited = new(StringComparer.Ordinal);
    private IReadOnlyDictionary<Guid, string> _groupNames = new Dictionary<Guid, string>();
    private MudDropContainer<NavEntry>? _drop;
    private bool _reorder;
    private bool _busy;
    private IReadOnlyList<(INavigationTargetProvider Provider, IReadOnlyList<NavigationTarget> Targets)> _pickable = [];

    [Inject] private ICoworkeeApi Api { get; set; } = null!;

    [Inject] private IEnumerable<INavigationContributor> Contributors { get; set; } = null!;

    [Inject] private IEnumerable<INavigationTargetProvider> Providers { get; set; } = null!;

    [Inject] private IOptions<NavigationMenuOptions> MenuOptions { get; set; } = null!;

    [Inject] private CoworkeePages Pages { get; set; } = null!;

    [Inject] private ILogger<NavigationConfiguration> Logger { get; set; } = null!;

    [Inject] private CoworkeeLocalizer L { get; set; } = null!;

    [Inject] private ISnackbar Snackbar { get; set; } = null!;

    [Inject] private IDialogService Dialogs { get; set; } = null!;

    private NavigationMenuOptions Options => MenuOptions.Value;

    // every link of the code, not only those the administrator may open: the navigation is arranged for everyone
    private (IReadOnlyList<NavSection> Sections, IReadOnlyList<NavEntry> Entries) Arrange(IReadOnlyList<NavItemSetting> configured) =>
        NavigationItems.Arrange(NavigationAccess.Linked(Contributors.SelectMany(c => c.Items), Pages, Options), Options, configured);

    private IEnumerable<(string Zone, string Label, string Icon)> Zones
    {
        get
        {
            yield return (TopZone, L["Top level"], Icons.Material.Outlined.VerticalAlignTop);
            foreach (var section in _sections!)
            {
                yield return (SectionPrefix + section.Path, L[section.Title], section.Icon);
            }

            yield return (HiddenZone, L["Hidden"], Icons.Material.Outlined.VisibilityOff);
        }
    }

    protected override Task OnInitializedAsync() => LoadAsync();

    private Task LoadAsync() => Snackbar.RunAsync(async () =>
    {
        var values = (await Api.GetSettingsAsync(SettingScope.Global)).ToDictionary(v => v.Name, v => v.Value, StringComparer.Ordinal);
        _pickable = await NavigationTargets.PickableAsync(Providers, Logger);
        var (sections, entries) = Arrange(NavigationItems.Parse(values.GetValueOrDefault(NavigationSettings.Items)));
        _access.Clear();
        _edited.Clear();
        foreach (var entry in entries.Where(e => e.Rule is not null))
        {
            _access.TryAdd(entry.Key, entry.Rule!);
        }

        _groupNames = await VisibleFor.GroupNamesAsync(Api, _access.Values, _groupNames);

        Show(sections, entries);
    });

    private void Reset()
    {
        _access.Clear();
        var (sections, entries) = Arrange([]);
        Show(sections, entries);
    }

    private void Show(IReadOnlyList<NavSection> sections, IEnumerable<NavEntry> entries)
    {
        (_sections, var ordered) = Normalized(sections, entries);
        Show(ordered);
    }

    private void Show(IEnumerable<NavEntry> entries)
    {
        _entries = [.. entries.OrderBy(e => ZoneIndex(_sections!, e))];
        _reorder = true;
    }

    protected override void OnAfterRender(bool firstRender)
    {
        // the zones remember the order they saw first; once the container has the new list they forget it and follow the list
        if (_reorder && _drop is not null)
        {
            _reorder = false;
            _drop.Refresh();
        }
    }

    // the order the editor shows and saves: sections depth first, entries zone by zone (top level, the sections, hidden ones last)
    private static (List<NavSection> Sections, List<NavEntry> Entries) Normalized(IReadOnlyList<NavSection> sections, IEnumerable<NavEntry> entries)
    {
        var ordered = new List<NavSection>();
        void Add(string? parent)
        {
            foreach (var section in sections.Where(s => Parent(s.Path) == parent))
            {
                ordered.Add(section);
                Add(section.Path);
            }
        }

        Add(null);
        return (ordered, [.. entries.OrderBy(e => ZoneIndex(ordered, e))]);
    }

    private static int ZoneIndex(List<NavSection> sections, NavEntry entry) =>
        entry.Hidden ? int.MaxValue : entry.Section is null ? -1 : sections.FindIndex(s => s.Path == entry.Section);

    private static string? Parent(string path) => path.LastIndexOf(NavigationEntry.GroupSeparator) is var cut and >= 0 ? path[..cut] : null;

    private static string Name(string path) => path[(path.LastIndexOf(NavigationEntry.GroupSeparator) + 1)..];

    private static string Zone(NavEntry entry) => entry.Hidden ? HiddenZone : entry.Section is null ? TopZone : SectionPrefix + entry.Section;

    private NavSection? SectionOf(string zone) => zone.StartsWith(SectionPrefix, StringComparison.Ordinal) ? _sections!.Find(s => s.Path == zone[SectionPrefix.Length..]) : null;

    // "Administration / Identity", the titles as the navigation shows them
    private string SectionLabel(string path) =>
        string.Join(" / ", _sections!.Where(s => path == s.Path || path.StartsWith(s.Path + NavigationEntry.GroupSeparator, StringComparison.Ordinal)).Select(s => L[s.Title]));

    // hidden ones keep their section: shown again, they go back there
    private static NavEntry InZone(NavEntry entry, string zone) => zone switch
    {
        HiddenZone => entry with { Hidden = true },
        TopZone => entry with { Hidden = false, Section = null },
        _ => entry with { Hidden = false, Section = zone[SectionPrefix.Length..] },
    };

    // an own entry is removed instead of hidden
    private static bool CanPlace(NavEntry entry, string zone) => !(entry.Contributed is null && zone == HiddenZone);

    // the providers offer the administrator only what they may open: gone, or not shared with them; it stays as it is, only its own sharing is unknown here
    private bool NotOffered(NavEntry entry) => entry.Target is { } target && NavigationTargets.Find(_pickable, target) is null;

    // the menus act by key and path: an open menu may outlive the place its entry or section had when it rendered
    private int EntryAt(string key) => _entries!.FindIndex(e => e.Key == key);

    private bool CanMove(string key, int by)
    {
        var index = EntryAt(key);
        return index >= 0 && index + by >= 0 && index + by < _entries!.Count && Zone(_entries[index + by]) == Zone(_entries[index]);
    }

    private void Move(string key, int by)
    {
        if (!CanMove(key, by))
        {
            return;
        }

        var index = EntryAt(key);
        (_entries![index], _entries[index + by]) = (_entries[index + by], _entries[index]);
        Show(_entries);
    }

    private void Place(string key, string zone)
    {
        if (EntryAt(key) is >= 0 and var index)
        {
            _entries![index] = InZone(_entries[index], zone);
            Show(_entries);
        }
    }

    private void Dropped(MudItemDropInfo<NavEntry> drop)
    {
        if (drop.Item is not { } item || !CanPlace(item, drop.DropzoneIdentifier))
        {
            Show(_entries!);
            return;
        }

        var placed = InZone(item, drop.DropzoneIdentifier);
        var at = ZoneIndex(_sections!, placed);
        var rest = _entries!.Where(e => e.Key != item.Key).ToList();
        rest.Insert(rest.Count(e => ZoneIndex(_sections!, e) < at) + Math.Clamp(drop.IndexInZone, 0, rest.Count(e => ZoneIndex(_sections!, e) == at)), placed);
        Show(rest);
    }

    private void Remove(string key)
    {
        _access.Remove(key);
        _entries!.RemoveAll(e => e.Key == key);
        Show(_entries);
    }

    private void Replace(NavEntry entry)
    {
        _entries![_entries.FindIndex(e => e.Key == entry.Key)] = entry;
        Show(_entries);
    }

    // the code's title as shown (left or typed back) stays the code's, so it keeps following the translations
    private string Kept(string shown, string original) => shown == L[original] ? original : shown;

    private async Task EditAsync(NavEntry entry)
    {
        var link = entry.Contributed is null && entry.Target is null;
        var title = entry.Contributed is null ? entry.Title : L[entry.Title];
        if (await NavLinkDialog.EditAsync(Dialogs, L["Edit {0}", title], new NavLinkInput(title, entry.Href ?? string.Empty, entry.Icon, false, entry.OpenMode), withAddress: link,
                openMode: DefaultOpenMode(entry)) is not { } input)
        {
            return;
        }

        Replace(entry with
        {
            Title = entry.Contributed is { } code ? Kept(input.Title, code.Title) : input.Title,
            Icon = input.Icon ?? entry.Icon,
            Href = link ? input.Href : entry.Href,
            OpenMode = input.OpenMode,
        });
    }

    private async Task AddLinkAsync()
    {
        if (await NavLinkDialog.EditAsync(Dialogs, L["Add link"], openMode: NavOpenMode.InLayout) is not { } input)
        {
            return;
        }

        var key = NavigationItems.NewLinkKey(_entries!.Select(e => e.Key));
        AddOwn(new NavEntry(key, input.Title, input.Icon ?? Icons.Material.Outlined.Link, null, input.Href, false, input.OpenMode, null, null, null));
    }

    private void AddReport(INavigationTargetProvider provider, NavigationTarget target)
    {
        var key = $"{provider.Kind}:{target.Id}";
        if (!_entries!.Exists(e => e.Key == key))
        {
            AddOwn(new NavEntry(key, target.Title, provider.Icon, null, null, false, NavOpenMode.Default, null, null, key));
        }
    }

    // a new own entry ends the top level
    private void AddOwn(NavEntry entry)
    {
        _entries!.Insert(_entries.Count(e => Zone(e) == TopZone), entry);
        Show(_entries);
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

    private async Task EditAccessAsync(NavEntry entry)
    {
        var title = entry.Contributed is null ? entry.Title : L[entry.Title];
        if (await VisibleForDialog.EditAsync(Dialogs, L["Visible for {0}", title], Access(entry.Key), InheritedAccess(entry), _groupNames) is not { } chosen)
        {
            return;
        }

        VisibleFor.Apply(_access, entry.Key, chosen);
        _edited.Add(entry.Key);
        _groupNames = await VisibleFor.GroupNamesAsync(Api, _access.Values, _groupNames);
        // the drop zones render their items once; refreshing them shows the lock at once
        Show(_entries!);
    }

    private int SectionAt(string path) => _sections!.FindIndex(s => s.Path == path);

    // a section with its sub-sections: in depth first order they follow it
    private int SubtreeCount(int index)
    {
        var path = _sections![index].Path + NavigationEntry.GroupSeparator;
        var count = 1;
        while (index + count < _sections.Count && _sections[index + count].Path.StartsWith(path, StringComparison.Ordinal))
        {
            count++;
        }

        return count;
    }

    // the index of the section before or after it under the same parent; -1 when there is none
    private int Sibling(string path, int by)
    {
        var index = SectionAt(path);
        if (index < 0)
        {
            return -1;
        }

        var parent = Parent(path);
        var siblings = Enumerable.Range(0, _sections!.Count).Where(i => Parent(_sections[i].Path) == parent).ToList();
        var at = siblings.IndexOf(index) + by;
        return at >= 0 && at < siblings.Count ? siblings[at] : -1;
    }

    private void MoveSection(string path, int by)
    {
        if (Sibling(path, by) is not (>= 0 and var other))
        {
            return;
        }

        // siblings in depth first order are neighbouring blocks: swap the blocks
        var index = SectionAt(path);
        var (first, second) = by < 0 ? (other, index) : (index, other);
        var firstBlock = _sections!.GetRange(first, SubtreeCount(first));
        var secondBlock = _sections.GetRange(second, SubtreeCount(second));
        _sections.RemoveRange(first, firstBlock.Count + secondBlock.Count);
        _sections.InsertRange(first, [.. secondBlock, .. firstBlock]);
        Show(_entries!);
    }

    private static string NestedPath(string path, string? parent) => parent is null ? Name(path) : parent + NavigationEntry.GroupSeparator + Name(path);

    // not where it is, not into itself or below it, not onto a section of the same name
    private bool CanNest(string path, string? parent) =>
        SectionAt(path) >= 0
        && parent != Parent(path)
        && (parent is null || (parent != path && !parent.StartsWith(path + NavigationEntry.GroupSeparator, StringComparison.Ordinal)))
        && SectionAt(NestedPath(path, parent)) < 0;

    // the path is the identity of a section: nesting moves the section, its sub-sections and their links to the new path
    private void Nest(string from, string? parent)
    {
        if (!CanNest(from, parent))
        {
            return;
        }

        var index = SectionAt(from);
        var to = NestedPath(from, parent);
        string Moved(string path) => to + path[from.Length..];
        bool Inside(string? path) => path is not null && (path == from || path.StartsWith(from + NavigationEntry.GroupSeparator, StringComparison.Ordinal));

        var block = _sections!.GetRange(index, SubtreeCount(index)).Select(s => s with { Path = Moved(s.Path) }).ToList();
        _sections.RemoveRange(index, block.Count);
        var at = _sections.Count;
        if (parent is not null)
        {
            at = SectionAt(parent);
            at += SubtreeCount(at);
        }

        _sections.InsertRange(at, block);
        Show(_entries!.Select(e => Inside(e.Section) ? e with { Section = Moved(e.Section!) } : e));
    }

    // hidden links do not keep a section from being deleted: they move to its parent
    private bool CanDelete(string path) =>
        SectionAt(path) is >= 0 and var index && SubtreeCount(index) == 1 && !_entries!.Exists(e => !e.Hidden && e.Section == path);

    private void DeleteSection(string path)
    {
        if (!CanDelete(path))
        {
            return;
        }

        _sections!.RemoveAt(SectionAt(path));
        Show(_entries!.Select(e => e.Section == path ? e with { Section = Parent(path) } : e));
    }

    private async Task EditSectionAsync(string path)
    {
        if (SectionAt(path) < 0)
        {
            return;
        }

        var section = _sections![SectionAt(path)];
        var title = L[section.Title];
        if (await NavLinkDialog.EditAsync(Dialogs, L["Edit {0}", title], new NavLinkInput(title, string.Empty, section.Icon, false), withAddress: false) is not { } input
            || SectionAt(path) is not (>= 0 and var index))
        {
            return;
        }

        // only the title changes, not the path: the saved links of the section stay in it
        _sections[index] = section with { Title = Kept(input.Title, Name(path)), Icon = input.Icon ?? section.Icon };
        Show(_entries!);
    }

    private async Task AddSectionAsync()
    {
        if (await NavLinkDialog.EditAsync(Dialogs, L["Add section"], new NavLinkInput(string.Empty, string.Empty, Icons.Material.Outlined.Folder, false), withAddress: false) is not { } input)
        {
            return;
        }

        var name = input.Title.Replace(NavigationEntry.GroupSeparator, ' ').Trim();
        if (name.Length == 0)
        {
            Snackbar.Add(L["A section needs a name."], Severity.Warning);
            return;
        }

        var path = name;
        for (var n = 2; _sections!.Exists(s => s.Path == path); n++)
        {
            path = $"{name} {n}";
        }

        _sections.Add(new NavSection(path, input.Title, input.Icon ?? Icons.Material.Outlined.Folder));
        Show(_entries!);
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
            var (defaultSections, defaultEntries) = Normalized(sections, entries);
            var navigation = NavigationItems.Serialize(Rows(_sections!, _entries!, _access));
            // the default navigation is saved as none, so links added later keep finding their default place
            var saved = navigation == NavigationItems.Serialize(Rows(defaultSections, defaultEntries, new Dictionary<string, VisibleFor>())) ? null : navigation;
            await Snackbar.RunAsync(
                () => Api.SetSettingsAsync(SettingScope.Global, new Dictionary<string, string?>(StringComparer.Ordinal) { [NavigationSettings.Items] = saved }),
                L["Saved"]);
        }
        finally
        {
            _busy = false;
        }
    }
}
