using Coworkee.Client.Blazor.Api;
using Coworkee.Client.Blazor.Components;
using Coworkee.Client.Blazor.Localization;
using Coworkee.Client.Blazor.Navigation;
using Coworkee.Client.Blazor.Security;
using Coworkee.Contracts;
using Coworkee.Contracts.Ai;
using Coworkee.Contracts.Settings;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Logging;
using MudBlazor;

namespace Coworkee.Client.Blazor.Pages.Admin;

/// <summary>
/// The app bars of the installation: their edges (<see cref="HeaderSettings.Position"/>, <see cref="HeaderSettings.SecondPosition"/>), their items
/// (<see cref="HeaderSettings.Items"/>) and where the assistant shows (<see cref="AiSettingNames.Display"/>), saved as system wide settings.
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

    // kept grouped by placement, so the list order is the order within each zone
    private List<(HeaderItem Item, HeaderPlacement Placement)>? _items;
    private readonly Dictionary<string, VisibleFor> _access = new(StringComparer.Ordinal);
    // the rules opened in this session: only they lose groups gone or out of reach on save
    private readonly HashSet<string> _edited = new(StringComparer.Ordinal);
    private IReadOnlyDictionary<Guid, string> _groupNames = new Dictionary<Guid, string>();
    private MudDropContainer<HeaderItem>? _drop;
    private bool _reorder;
    private HeaderPosition _position = HeaderPosition.Top;
    private HeaderPosition? _second;
    private string _display = AssistantDisplay.BottomRight;
    // the setting exists only with the AI module; writing it without the module is refused
    private bool _hasAssistant;
    private bool _busy;
    private IReadOnlyList<(INavigationTargetProvider Provider, IReadOnlyList<NavigationTarget> Targets)> _pickable = [];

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

    private Task LoadAsync() => Snackbar.RunAsync(async () =>
    {
        var values = (await Api.GetSettingsAsync(SettingScope.Global)).ToDictionary(v => v.Name, v => v.Value, StringComparer.Ordinal);
        var layout = HeaderLayout.From(values);
        _position = layout.Position;
        _second = layout.Second;
        var configured = HeaderItems.Parse(values.GetValueOrDefault(HeaderSettings.Items));
        _access.Clear();
        _edited.Clear();
        foreach (var setting in configured.Where(c => c.Id != HeaderItems.User && !c.Rule.IsEmpty))
        {
            _access.TryAdd(setting.Id, setting.Rule);
        }

        _groupNames = await VisibleFor.GroupNamesAsync(Api, _access.Values, _groupNames);

        Show(HeaderItems.Arrange(Available, configured).Select(i => (i.Item, layout.Effective(i.Placement))));
        _hasAssistant = values.ContainsKey(AiSettingNames.Display);
        _display = values.GetValueOrDefault(AiSettingNames.Display) is { } display && AssistantDisplay.All.Contains(display) ? display : AssistantDisplay.BottomRight;
        _pickable = await NavigationTargets.PickableAsync(Providers, Logger);
    });

    private void Reset()
    {
        _access.Clear();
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
        if (on)
        {
            _second = _position == HeaderPosition.Right ? HeaderPosition.Left : HeaderPosition.Right;
            return;
        }

        // without the second bar its items are the first bar's
        _second = null;
        Show(_items!.Select(i => (i.Item, HeaderLayout.Default.Effective(i.Placement))));
    }

    private void Show(IEnumerable<(HeaderItem Item, HeaderPlacement Placement)> items)
    {
        _items = [.. items.OrderBy(i => i.Placement)];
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

    private IEnumerable<HeaderItem> InZone(HeaderPlacement placement) => _items!.Where(i => i.Placement == placement).Select(i => i.Item);

    private HeaderPlacement PlacementOf(HeaderItem item) => _items!.Find(i => i.Item.Id == item.Id).Placement;

    // the account menu stays in a bar: without it nobody signs out; a spacer or an own entry is removed instead of hidden
    private static bool CanPlace(HeaderItem item, HeaderPlacement placement) =>
        (item.Id != HeaderItems.User || placement is HeaderPlacement.Bar or HeaderPlacement.SecondBar)
        && !((HeaderItems.IsSpacer(item.Id) || item.Link is not null) && placement == HeaderPlacement.Hidden);

    // a new spacer starts the first bar: what follows it moves to the far end; dragged on, it splits wherever it lands
    private void AddSpacer()
    {
        var items = _items!;
        var spacer = HeaderItems.SpacerItem(HeaderItems.NewSpacerId(items.Select(i => i.Item.Id)));
        items.Insert(items.Count(i => i.Placement < HeaderPlacement.Bar), (spacer, HeaderPlacement.Bar));
        Show(items);
    }

    private async Task AddLinkAsync()
    {
        if (await NavLinkDialog.EditAsync(Dialogs, L["Add link"], openMode: NavOpenMode.InLayout) is not { } input)
        {
            return;
        }

        var icon = input.Icon ?? Icons.Material.Outlined.Link;
        var key = NavigationItems.NewLinkKey(_items!.Select(i => i.Item.Id));
        AddOwn(new HeaderItem(key, input.Title, icon, 0, Link: new HeaderLink(input.Title, icon, input.Href, OpenMode: input.OpenMode)));
    }

    private void AddReport(INavigationTargetProvider provider, NavigationTarget target)
    {
        var key = $"{provider.Kind}:{target.Id}";
        if (!_items!.Exists(i => i.Item.Id == key))
        {
            AddOwn(new HeaderItem(key, target.Title, provider.Icon, 0, Link: new HeaderLink(target.Title, provider.Icon, Target: key)));
        }
    }

    // title, icon and how it opens; a link's address too
    private async Task EditAsync(int index)
    {
        var (item, placement) = _items![index];
        var link = item.Link!;
        var own = link.Target is null;
        if (await NavLinkDialog.EditAsync(Dialogs, L["Edit {0}", link.Title], new NavLinkInput(link.Title, link.Href ?? string.Empty, link.Icon, link.OpenMode), withAddress: own,
                openMode: HeaderItems.DefaultOpenMode(link, Providers)) is not { } input)
        {
            return;
        }

        var icon = input.Icon ?? link.Icon;
        var edited = link with { Title = input.Title, Icon = icon, Href = own ? input.Href : link.Href, OpenMode = input.OpenMode };
        _items[index] = (item with { Title = input.Title, Icon = icon, Link = edited }, placement);
        Show(_items);
    }

    private bool OpensInNewTab(HeaderItem item) => item.Link is { } link && HeaderItems.Opens(link, Providers) == NavOpenMode.Standalone;

    // a new own item ends the first bar
    private void AddOwn(HeaderItem item)
    {
        _items!.Insert(_items.Count(i => i.Placement == HeaderPlacement.Bar), (item, HeaderPlacement.Bar));
        Show(_items);
    }

    // what already limits a report on its own: its sharing
    private string? InheritedAccess(HeaderItem item) => item.Link?.Target is { } target ? NavigationTargets.Find(_pickable, target)?.Access : null;

    private void Remove(int index)
    {
        _items!.RemoveAt(index);
        Show(_items);
    }

    private static Color ZoneColor(HeaderPlacement placement) => placement switch
    {
        HeaderPlacement.Bar or HeaderPlacement.Overflow => Color.Primary,
        HeaderPlacement.SecondBar or HeaderPlacement.SecondOverflow => Color.Secondary,
        _ => Color.Default,
    };

    private bool CanMove(int index, int by) => index + by >= 0 && index + by < _items!.Count && _items[index + by].Placement == _items[index].Placement;

    private void Move(int index, int by)
    {
        (_items![index], _items[index + by]) = (_items[index + by], _items[index]);
        Show(_items);
    }

    private void Place(int index, HeaderPlacement placement)
    {
        _items![index] = (_items[index].Item, placement);
        Show(_items);
    }

    private void Dropped(MudItemDropInfo<HeaderItem> drop)
    {
        var placement = Enum.Parse<HeaderPlacement>(drop.DropzoneIdentifier);
        if (drop.Item is not { } item || !CanPlace(item, placement))
        {
            Show(_items!);
            return;
        }

        var rest = _items!.Where(i => i.Item.Id != item.Id).ToList();
        rest.Insert(rest.Count(i => i.Placement < placement) + Math.Clamp(drop.IndexInZone, 0, rest.Count(i => i.Placement == placement)), (item, placement));
        Show(rest);
    }

    private VisibleFor Access(string id) => _access.GetValueOrDefault(id) ?? new VisibleFor();

    private async Task EditAccessAsync(HeaderItem item)
    {
        if (await VisibleForDialog.EditAsync(Dialogs, L["Visible for {0}", L[item.Title]], Access(item.Id), InheritedAccess(item), _groupNames) is not { } chosen)
        {
            return;
        }

        VisibleFor.Apply(_access, item.Id, chosen);
        _edited.Add(item.Id);
        _groupNames = await VisibleFor.GroupNamesAsync(Api, _access.Values, _groupNames);
        // the drop zones render their items once; refreshing them shows the lock at once
        Show(_items!);
    }

    private async Task SaveAsync()
    {
        _busy = true;
        try
        {
            await VisibleFor.DropUnknownGroupsAsync(Api, _access, _edited);
            var defaults = HeaderItems.Arrange(Available, []).Select(i => (i.Item.Id, i.Placement));
            // the default header is saved as none, so items added later keep finding their default place
            var header = _access.Count == 0 && _items!.Select(i => (i.Item.Id, i.Placement)).SequenceEqual(defaults)
                ? null
                : HeaderItems.Serialize(_items!.Select(i => _access.TryGetValue(i.Item.Id, out var access) && access.Compact() is var rule
                    ? new HeaderItemSetting(i.Item.Id, i.Placement, rule.Permissions, rule.Match, rule.Groups, i.Item.Link)
                    : new HeaderItemSetting(i.Item.Id, i.Placement, Link: i.Item.Link)));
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

            await Snackbar.RunAsync(() => Api.SetSettingsAsync(SettingScope.Global, settings), L["Saved"]);
        }
        finally
        {
            _busy = false;
        }
    }
}
