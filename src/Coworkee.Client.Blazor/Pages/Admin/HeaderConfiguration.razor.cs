using Coworkee.Client.Blazor.Api;
using Coworkee.Client.Blazor.Components;
using Coworkee.Client.Blazor.Components.Data;
using Coworkee.Client.Blazor.Localization;
using Coworkee.Client.Blazor.Navigation;
using Coworkee.Client.Blazor.Security;
using Coworkee.Contracts;
using Coworkee.Contracts.Ai;
using Coworkee.Contracts.Settings;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Logging;
using MudBlazor;
using MudBlazor.Extensions.Components;

namespace Coworkee.Client.Blazor.Pages.Admin;

/// <summary>
/// The app bars of the installation: their edges (<see cref="HeaderSettings.Position"/>, <see cref="HeaderSettings.SecondPosition"/>), their items
/// (<see cref="HeaderSettings.Items"/>, a tree: the areas of the bars are its groups) and where the assistant shows (<see cref="AiSettingNames.Display"/>),
/// saved as system wide settings. Reloads when another administrator saves while this page holds no changes.
/// </summary>
public partial class HeaderConfiguration
{
    private static readonly (string Display, string Label, string Icon)[] Displays =
    [
        (AssistantDisplay.BottomRight, "Floating, bottom right", Icons.Material.Outlined.SouthEast),
        (AssistantDisplay.BottomLeft, "Floating, bottom left", Icons.Material.Outlined.SouthWest),
        (AssistantDisplay.AppBar, "App bar button", Icons.Material.Outlined.WebAsset),
        (AssistantDisplay.Navigation, "Navigation entry", Icons.Material.Outlined.Menu),
        (AssistantDisplay.Off, "Only Ctrl+I", Icons.Material.Outlined.Keyboard),
    ];

    private static readonly (HeaderPosition Position, string Label, string Icon)[] Positions =
    [
        (HeaderPosition.Top, "Top edge", Icons.Material.Outlined.BorderTop),
        (HeaderPosition.Right, "Right edge", Icons.Material.Outlined.BorderRight),
        (HeaderPosition.Bottom, "Bottom edge", Icons.Material.Outlined.BorderBottom),
        (HeaderPosition.Left, "Left edge", Icons.Material.Outlined.BorderLeft),
    ];

    // the areas in their order, each with its items in order
    private List<HeaderNode>? _zones;
    private MudExTreeEdit<HeaderNode>? _tree;
    private bool _expand;
    private readonly Dictionary<string, VisibleFor> _access = new(StringComparer.Ordinal);

    // what a newer version stored with an item and this one does not know, written back with it
    private readonly Dictionary<string, Dictionary<string, System.Text.Json.JsonElement>> _extras = new(StringComparer.Ordinal);
    // the rules opened in this session: only they lose groups gone or out of reach on save
    private readonly HashSet<string> _edited = new(StringComparer.Ordinal);
    private IReadOnlyDictionary<Guid, string> _groupNames = new Dictionary<Guid, string>();
    private HeaderPosition _position = HeaderPosition.Top;
    private HeaderPosition? _second;
    private string _display = AssistantDisplay.BottomRight;
    // the setting exists only with the AI module; writing it without the module is refused
    private bool _hasAssistant;
    private bool _busy;
    private int _dialogs;
    private bool _missed;
    private IReadOnlyList<(INavigationTargetProvider Provider, IReadOnlyList<NavigationTarget> Targets)> _pickable = [];
    // the settings as stored and as the page showed them: a realtime reload waits while the page differs from them
    private string? _stored;
    private string? _loaded;

    [Inject] private ICoworkeeApi Api { get; set; } = null!;

    [Inject] private IEnumerable<IAppBarContributor> Contributors { get; set; } = null!;

    [Inject] private IEnumerable<INavigationTargetProvider> Providers { get; set; } = null!;

    [Inject] private ILogger<HeaderConfiguration> Logger { get; set; } = null!;

    [Inject] private CoworkeePages Links { get; set; } = null!;

    [Inject] private CoworkeeLocalizer L { get; set; } = null!;

    [Inject] private ISnackbar Snackbar { get; set; } = null!;

    [Inject] private IDialogService Dialogs { get; set; } = null!;

    private IReadOnlyList<HeaderItem> Available => HeaderItems.All(Contributors);

    // the second bar's areas only while there is one
    private IEnumerable<(HeaderPlacement Zone, string Label, string Icon)> Zones
    {
        get
        {
            yield return (HeaderPlacement.Bar, "App bar", Icons.Material.Outlined.WebAsset);
            yield return (HeaderPlacement.Overflow, "More menu of the app bar", Icons.Material.Filled.MoreVert);
            if (_second is not null)
            {
                yield return (HeaderPlacement.SecondBar, "Second app bar", Icons.Material.Outlined.ViewSidebar);
                yield return (HeaderPlacement.SecondOverflow, "More menu of the second bar", Icons.Material.Filled.MoreVert);
            }

            yield return (HeaderPlacement.Hidden, "Hidden", Icons.Material.Outlined.VisibilityOff);
        }
    }

    private List<(HeaderItem Item, HeaderPlacement Placement)> Items => [.. _zones!.SelectMany(z => z.Children!.Select(n => (n.Item!, z.Placement)))];

    private IEnumerable<(int Bar, HeaderPosition Position)> Bars => _second is { } second ? [(0, _position), (1, second)] : [(0, _position)];

    private string PreviewPageStyle
    {
        get
        {
            string Edge(HeaderPosition position) => _position == position || _second == position ? "26px" : "0";
            return $"top:{Edge(HeaderPosition.Top)};bottom:{Edge(HeaderPosition.Bottom)};left:{Edge(HeaderPosition.Left)};right:{Edge(HeaderPosition.Right)}";
        }
    }

    protected override Task OnInitializedAsync() => LoadAsync();

    private static readonly string[] Stored = [HeaderSettings.Items, HeaderSettings.Position, HeaderSettings.SecondPosition, AiSettingNames.Display];

    private Task LoadAsync(bool onlyWhenChanged = false) => Snackbar.RunAsync(async () =>
    {
        var values = (await Api.GetSettingsAsync(SettingScope.Global)).ToDictionary(v => v.Name, v => v.Value, StringComparer.Ordinal);
        var stored = string.Join('\n', Stored.Select(values.GetValueOrDefault));
        if (onlyWhenChanged && stored == _stored)
        {
            return;
        }

        var layout = HeaderLayout.From(values);
        _position = layout.Position;
        _second = layout.Second;
        var configured = HeaderItems.Parse(values.GetValueOrDefault(HeaderSettings.Items));
        _access.Clear();
        _edited.Clear();
        _extras.Clear();
        foreach (var setting in configured.Where(c => c.Extra is { Count: > 0 }))
        {
            _extras.TryAdd(setting.Id, setting.Extra!);
        }

        foreach (var setting in configured.Where(c => c.Id != HeaderItems.User && !c.Rule.IsEmpty))
        {
            _access.TryAdd(setting.Id, setting.Rule);
        }

        _groupNames = await VisibleFor.GroupNamesAsync(Api, _access.Values, _groupNames);

        Show(HeaderItems.Arrange(Available, configured).Select(i => (i.Item, layout.Effective(i.Placement))));
        _hasAssistant = values.ContainsKey(AiSettingNames.Display);
        _display = values.GetValueOrDefault(AiSettingNames.Display) is { } display && AssistantDisplay.All.Contains(display) ? display : AssistantDisplay.BottomRight;
        _pickable = await NavigationTargets.PickableAsync(Providers, Logger);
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

        if (!_busy && _zones is not null && Current == _loaded)
        {
            await LoadAsync(onlyWhenChanged: true);
        }
    }

    // the defaults replace the editor's state only; Save stores them, Discard brings the stored ones back
    private async Task ResetAsync()
    {
        if (!await Dialogs.ConfirmAsync(L["Reset to defaults"], L["Replace the header with the defaults? Your arrangement is gone once you save."], L["Reset"], L["Cancel"],
                Icons.Material.Outlined.RestartAlt))
        {
            return;
        }

        _access.Clear();
        _extras.Clear();
        _position = HeaderPosition.Top;
        _second = null;
        Show(HeaderItems.Arrange(Available, []));
    }

    private void SetPosition(HeaderPosition position)
    {
        // the second bar gives way to the first
        if (_second == position)
        {
            _second = Positions.Select(p => p.Position).First(p => p != position);
        }

        _position = position;
    }

    private void SetSecond(HeaderPosition position) => _second = position;

    private void ToggleSecond(bool on)
    {
        var items = Items;
        // without the second bar its items are the first bar's
        _second = on ? _position == HeaderPosition.Right ? HeaderPosition.Left : HeaderPosition.Right : null;
        Show(on ? items : items.Select(i => (i.Item, HeaderLayout.Default.Effective(i.Placement))));
    }

    private void Show(IEnumerable<(HeaderItem Item, HeaderPlacement Placement)> items)
    {
        var list = items.ToList();
        _zones = [.. Zones.Select(z => HeaderNode.Zone(z.Zone, z.Label, z.Icon, list.Where(i => i.Placement == z.Zone).Select(i => HeaderNode.Of(i.Item, z.Zone))))];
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

    private IEnumerable<HeaderItem> InZone(HeaderPlacement placement) => _zones!.Find(z => z.Placement == placement)?.Children!.Select(n => n.Item!) ?? [];

    private HeaderNode ZoneOf(HeaderPlacement placement) => _zones!.Single(z => z.Placement == placement);

    private string Text(HeaderNode node) => node.Item is { } item ? item.Link is null ? L[item.Title] : item.Title : L[node.Label!];

    // the account menu stays in a bar: without it nobody signs out; a spacer or an own entry is removed instead of hidden
    private static bool CanPlace(HeaderItem item, HeaderPlacement placement) =>
        (item.Id != HeaderItems.User || placement is HeaderPlacement.Bar or HeaderPlacement.SecondBar)
        && !((HeaderItems.IsSpacer(item.Id) || item.Link is not null) && placement == HeaderPlacement.Hidden);

    // the areas stay as they are; items go only into an area that takes them, and only spacers and own items are deleted
    private static bool CanChange(MudExTreeEditChange<HeaderNode> change) => change.Kind switch
    {
        MudExTreeEditChangeKind.Removed => change.Node.Item is { } item && (HeaderItems.IsSpacer(item.Id) || item.Link is not null),
        MudExTreeEditChangeKind.Moved => change.Node.Item is { } item && change.NewParent is { Item: null } zone && CanPlace(item, zone.Placement),
        MudExTreeEditChangeKind.Added => change.NewParent is { Item: null },
        _ => false,
    };

    private void Changed(MudExTreeEditChange<HeaderNode> change)
    {
        // a deleted item takes its Visible for with it: an item added later under the same id starts without one
        if (change.Kind == MudExTreeEditChangeKind.Removed && change.Node.Item is { } removed)
        {
            _access.Remove(removed.Id);
            _edited.Remove(removed.Id);
            return;
        }

        if (change.NewParent is { } zone)
        {
            change.Node.Placement = zone.Placement;
        }
    }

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

    // a new spacer starts the first bar: what follows it moves to the far end; dragged on, it splits wherever it lands
    private async Task AddSpacerAsync()
    {
        var spacer = HeaderItems.SpacerItem(HeaderItems.NewSpacerId(Items.Select(i => i.Item.Id)));
        await _tree!.InsertAsync(HeaderNode.Of(spacer, HeaderPlacement.Bar), ZoneOf(HeaderPlacement.Bar), 0);
    }

    private async Task AddLinkAsync()
    {
        if (await NavLinkDialog.EditAsync(Dialogs, L["Add link"], openMode: NavOpenMode.InLayout) is not { } input)
        {
            return;
        }

        var icon = input.Icon ?? Icons.Material.Outlined.Link;
        var key = NavigationItems.NewLinkKey(Items.Select(i => i.Item.Id));
        await AddOwnAsync(new HeaderItem(key, input.Title, icon, 0, Link: new HeaderLink(input.Title, icon, input.Href, OpenMode: input.OpenMode)));
    }

    private async Task AddReportAsync(INavigationTargetProvider provider, NavigationTarget target)
    {
        var key = $"{provider.Kind}:{target.Id}";
        if (!Items.Exists(i => i.Item.Id == key))
        {
            await AddOwnAsync(new HeaderItem(key, target.Title, provider.Icon, 0, Link: new HeaderLink(target.Title, provider.Icon, Target: key)));
        }
    }

    // a new own item ends the first bar
    private async Task AddOwnAsync(HeaderItem item)
    {
        var node = HeaderNode.Of(item, HeaderPlacement.Bar);
        if (await _tree!.InsertAsync(node, ZoneOf(HeaderPlacement.Bar)))
        {
            await _tree.SelectAsync(node);
        }
    }

    // title, icon and how it opens; a link's address too
    private async Task EditAsync(HeaderNode node)
    {
        var item = node.Item!;
        var link = item.Link!;
        var own = link.Target is null;
        if (await NavLinkDialog.EditAsync(Dialogs, L["Edit {0}", link.Title], new NavLinkInput(link.Title, link.Href ?? string.Empty, link.Icon, link.OpenMode), withAddress: own,
                openMode: HeaderItems.DefaultOpenMode(link, Providers)) is not { } input)
        {
            return;
        }

        var icon = input.Icon ?? link.Icon;
        var edited = link with { Title = input.Title, Icon = icon, Href = own ? input.Href : link.Href, OpenMode = input.OpenMode };
        node.Item = item with { Title = input.Title, Icon = icon, Link = edited };
    }

    private bool OpensInNewTab(HeaderItem item) => item.Link is { } link && HeaderItems.Opens(link, Providers) == NavOpenMode.Standalone;

    // what already limits a report on its own: its sharing
    private string? InheritedAccess(HeaderItem item) => item.Link?.Target is { } target ? NavigationTargets.Find(_pickable, target)?.Access : null;

    private VisibleFor Access(string id) => _access.GetValueOrDefault(id) ?? new VisibleFor();

    private async Task EditAccessAsync(HeaderNode node)
    {
        var item = node.Item!;
        if (await VisibleForDialog.EditAsync(Dialogs, L["Visible for {0}", Text(node)], Access(item.Id), InheritedAccess(item), _groupNames) is not { } chosen)
        {
            return;
        }

        VisibleFor.Apply(_access, item.Id, chosen);
        _edited.Add(item.Id);
        _groupNames = await VisibleFor.GroupNamesAsync(Api, _access.Values, _groupNames);
    }

    // what saving writes; the page holds changes while it differs from what it wrote or loaded
    private Dictionary<string, string?> Settings()
    {
        var items = Items;
        var defaults = HeaderItems.Arrange(Available, []).Select(i => (i.Item.Id, i.Placement));
        // the default header is saved as none, so items added later keep finding their default place
        var header = _access.Count == 0 && _extras.Count == 0 && items.Select(i => (i.Item.Id, i.Placement)).SequenceEqual(defaults)
            ? null
            : HeaderItems.Serialize(items.Select(i => (_access.TryGetValue(i.Item.Id, out var access) && access.Compact() is var rule
                ? new HeaderItemSetting(i.Item.Id, i.Placement, rule.Permissions, rule.Match, rule.Groups, i.Item.Link)
                : new HeaderItemSetting(i.Item.Id, i.Placement, Link: i.Item.Link)) with { Extra = _extras.GetValueOrDefault(i.Item.Id) }));
        var settings = new Dictionary<string, string?>(StringComparer.Ordinal)
        {
            [HeaderSettings.Items] = header,
            [HeaderSettings.Position] = _position == HeaderPosition.Top ? null : _position.ToString(),
            [HeaderSettings.SecondPosition] = _second?.ToString(),
        };
        if (_hasAssistant)
        {
            settings[AiSettingNames.Display] = _display;
        }

        return settings;
    }

    private string Current => string.Join('\n', Settings().Select(s => $"{s.Key}={s.Value}"));

    private async Task SaveAsync()
    {
        _busy = true;
        try
        {
            await VisibleFor.DropUnknownGroupsAsync(Api, _access, _edited);
            var settings = Settings();
            // what was saved: a change made while the save runs keeps the page dirty
            var current = Current;
            if (await Snackbar.RunAsync(() => Api.SetSettingsAsync(SettingScope.Global, settings), L["Saved"]))
            {
                _stored = string.Join('\n', Stored.Select(settings.GetValueOrDefault));
                _loaded = current;
            }
        }
        finally
        {
            _busy = false;
        }
    }
}

/// <summary>A node of the header editor: an area of the bars (<see cref="Children"/> are its items) or an item.</summary>
internal sealed class HeaderNode
{
    private HeaderNode()
    {
    }

    /// <summary>The area, or the area the item is in.</summary>
    public HeaderPlacement Placement { get; set; }

    public HeaderItem? Item { get; set; }

    /// <summary>The area's name (a text key); null for an item.</summary>
    public string? Label { get; private init; }

    /// <summary>The area's items; null for an item.</summary>
    public List<HeaderNode>? Children { get; private init; }

    public string Icon => Item?.Icon ?? _icon!;

    private string? _icon;

    public static HeaderNode Zone(HeaderPlacement placement, string label, string icon, IEnumerable<HeaderNode> items) =>
        new() { Placement = placement, Label = label, _icon = icon, Children = [.. items] };

    public static HeaderNode Of(HeaderItem item, HeaderPlacement placement) => new() { Item = item, Placement = placement };
}
