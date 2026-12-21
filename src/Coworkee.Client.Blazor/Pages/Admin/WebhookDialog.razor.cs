using Coworkee.Client.Blazor.Api;
using Coworkee.Client.Blazor.Components.Data;
using Coworkee.Client.Blazor.Localization;
using Coworkee.Client.Blazor.Webhooks;
using Coworkee.Contracts.Data;
using Coworkee.Contracts.Query;
using Coworkee.Contracts.Webhooks;
using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace Coworkee.Client.Blazor.Pages.Admin;

/// <summary>
/// Adds or edits a webhook endpoint: the address, the events picked per entity (created, updated, deleted) and among the domain and app events, a filter
/// per entity with the query builder, and for a saved endpoint its secret, a test delivery with request and response, and how receivers verify it.
/// Closes with the new secret after adding (shown once by the page), with true after saving a change.
/// </summary>
public partial class WebhookDialog : IDisposable
{
    // the app's sets first, then the library's own (users, groups, roles, tenants)
    private static readonly (bool System, string Heading, string TestId)[] EntityHeadings = [(false, "Entities", "webhook-entities"), (true, "System", "webhook-system-events")];

    private static readonly (WebhookEventKind Kind, string Title, string TestId)[] OtherGroups =
        [(WebhookEventKind.Domain, "Domain events", "webhook-domain-events"), (WebhookEventKind.App, "App events", "webhook-app-events")];

    // the match mode as two cards: what each sends on an update, what it is for, and where it stops
    private static readonly (WebhookFilterMode Mode, string Icon, string Title, string Text, string Use)[] FilterModes =
    [
        (WebhookFilterMode.NewStateMatches, Icons.Material.Outlined.Sync, "Every change of matching rows",
            "Sends every change of a row that matches the filter after the change. A row that stops matching is not sent.", "To keep another system in sync"),
        (WebhookFilterMode.StartsToMatch, Icons.Material.Outlined.Bolt, "Only when a row starts to match",
            "Sends once when a change brings a row into the filter, for example when its status becomes Done. Further changes to it are not sent until it has left the filter and matches again.",
            "As a trigger: send an invoice, raise an alert"),
    ];

    private readonly HashSet<string> _selected = new(StringComparer.Ordinal);
    private readonly Dictionary<string, QueryGroup> _filters = new(StringComparer.OrdinalIgnoreCase);
    private List<string> _custom = [];
    private List<EntityEvents> _entities = [];
    private string _url = "https://";
    private string? _description;
    private bool _active = true;
    private bool _everything;
    private string? _search;
    private WebhookFilterMode _mode;
    private string? _secret;
    private string? _problem;
    private bool _busy;
    private bool _testing;
    private Contracts.Webhooks.WebhookDeliveryDto? _test;
    private CancellationTokenSource? _testCancel;

    [CascadingParameter] private IMudDialogInstance Dialog { get; set; } = null!;

    [Inject] private IWebhooksApi Api { get; set; } = null!;

    [Inject] private CoworkeeLocalizer L { get; set; } = null!;

    [Inject] private IDialogService Dialogs { get; set; } = null!;

    [Inject] private TimeProvider? Clock { get; set; }

    /// <summary>The endpoint to edit; null adds one.</summary>
    [Parameter] public WebhookSubscriptionDto? Webhook { get; set; }

    /// <summary>The events the app offers (GET event-types).</summary>
    [Parameter] public IReadOnlyList<WebhookEventTypeDto> EventTypes { get; set; } = [];

    [Parameter] public WebhookInfoDto Info { get; set; } = new(true, false);

    // http(s) only: in the browser Uri reads "/x" as an absolute file address
    private bool CanSave => Contracts.WebAddress.IsWeb(_url) && (_everything || _selected.Count > 0 || _custom.Count > 0);

    private IEnumerable<EntityEvents> VisibleEntities(bool system) =>
        _entities.Where(g => g.System == system && (Matches(g.EntitySet) || Matches(L[g.Title]) || g.Events.Any(e => Matches(e.Name) || (e.Description is { } text && Matches(L[text])))));

    // the sets whose rows the endpoint gets: a filter makes sense for them
    private IEnumerable<string> FilterableSets => _entities.Where(g => _everything || g.Events.Any(e => _selected.Contains(e.Name))).Select(g => g.EntitySet);

    private int ActiveFilters => FilterableSets.Count(set => _filters.GetValueOrDefault(set) is { IsEmpty: false });

    private string SetTitle(string set) => L[_entities.FirstOrDefault(g => g.EntitySet == set)?.Title ?? EnumLabels.Humanize(set)];

    private IEnumerable<WebhookEventTypeDto> VisibleOthers(WebhookEventKind kind) => EventTypes.Where(t => t.Kind == kind && Matches(t.Name));

    private bool Matches(string text) => string.IsNullOrWhiteSpace(_search) || text.Contains(_search.Trim(), StringComparison.OrdinalIgnoreCase);

    protected override void OnInitialized()
    {
        _entities = [.. EventTypes.Where(t => t is { Kind: WebhookEventKind.Entity, EntitySet: not null })
            .GroupBy(t => t.EntitySet!, StringComparer.Ordinal)
            .Select(g => new EntityEvents(g.Key, g.Any(t => t.Watched), [.. g.OrderBy(t => ActionOrder(t.Action)).ThenBy(t => t.Action, StringComparer.Ordinal)], g.Any(t => t.System)))
            .OrderBy(g => g.EntitySet, StringComparer.OrdinalIgnoreCase)];
        if (Webhook is not { } webhook)
        {
            return;
        }

        (_url, _description, _active, _mode) = (webhook.Url, webhook.Description, webhook.IsActive, webhook.FilterMode);
        foreach (var pattern in webhook.Events)
        {
            Load(pattern);
        }

        foreach (var (set, query) in webhook.Filters)
        {
            _filters[set] = QueryJson.Deserialize(query) ?? new QueryGroup();
        }
    }

    // "*" is every event, "products.*" every event of the set, a name the catalog does not know (any more) is kept as it is
    private void Load(string pattern)
    {
        if (pattern == WebhookEventTypes.All)
        {
            _everything = true;
        }
        else if (pattern.EndsWith(".*", StringComparison.Ordinal) && EventTypes.Where(t => t.Name.StartsWith(pattern[..^1], StringComparison.Ordinal)).ToList() is { Count: > 0 } all)
        {
            _selected.UnionWith(all.Select(t => t.Name));
        }
        else if (EventTypes.Any(t => t.Name == pattern))
        {
            _selected.Add(pattern);
        }
        else
        {
            _custom.Add(pattern);
        }
    }

    /// <summary>The events as saved: "*", "products.*" for every event of a set (also those added later), else the names.</summary>
    private List<string> Events()
    {
        if (_everything)
        {
            return [WebhookEventTypes.All];
        }

        var events = new List<string>();
        foreach (var group in _entities.Where(g => g.Events.Any(e => _selected.Contains(e.Name))))
        {
            events.AddRange(group.Events.All(e => _selected.Contains(e.Name)) && group.Prefix is { } prefix
                ? [prefix + ".*"]
                : group.Events.Where(e => _selected.Contains(e.Name)).Select(e => e.Name));
        }

        events.AddRange(EventTypes.Where(t => t.Kind != WebhookEventKind.Entity && _selected.Contains(t.Name)).Select(t => t.Name));
        return [.. events, .. _custom];
    }

    private void Toggle(string name)
    {
        if (!_selected.Remove(name))
        {
            _selected.Add(name);
        }
    }

    private void SelectAll(EntityEvents group, bool on)
    {
        foreach (var type in group.Events)
        {
            if (on)
            {
                _selected.Add(type.Name);
            }
            else
            {
                _selected.Remove(type.Name);
            }
        }
    }

    private async Task SaveAsync()
    {
        _busy = true;
        _problem = null;
        try
        {
            // while filters are switched off the stored ones stay as they are (null)
            var filters = Info.Filters
                ? FilterableSets.Where(set => _filters.GetValueOrDefault(set) is { IsEmpty: false }).ToDictionary(set => set, set => QueryJson.Serialize(_filters[set]))
                : null;
            var request = new WebhookRequest(_url.Trim(), Events(), _description, _active, Filters: filters, FilterMode: _mode);
            if (Webhook is { } webhook)
            {
                await Api.UpdateAsync(webhook.Id, request);
                Dialog.Close(DialogResult.Ok(true));
            }
            else
            {
                Dialog.Close(DialogResult.Ok(await Api.CreateAsync(request)));
            }
        }
        catch (ApiException exception)
        {
            _problem = exception.Errors is { Count: > 0 } errors ? string.Join(" ", errors.SelectMany(e => e.Value).Select(m => L.Server(m, null))) : exception.Message;
        }
        finally
        {
            _busy = false;
        }
    }

    private async Task RevealAsync() => await RunAsync(async () => _secret = (await Api.GetSecretAsync(Webhook!.Id)).Secret);

    private async Task RotateAsync()
    {
        if (await Dialogs.ConfirmAsync(L["Rotate secret"], L["Create a new signing secret for {0}? The old one keeps signing next to it for a while, so the receiver can switch.", Webhook!.Url],
                L["Rotate secret"], L["Cancel"], Icons.Material.Outlined.Autorenew))
        {
            await RunAsync(async () => _secret = (await Api.RotateSecretAsync(Webhook.Id)).Secret);
        }
    }

    /// <summary>Queues the test event and follows its delivery until the first attempt came back (at most about 20 seconds); closing the dialog stops it.</summary>
    private async Task TestAsync()
    {
        _testing = true;
        _test = null;
        _testCancel?.Cancel();
        var cancel = _testCancel = new CancellationTokenSource();
        try
        {
            var id = await Api.SendTestAsync(Webhook!.Id, cancel.Token);
            for (var i = 0; i < 40 && _test is not { Attempts: > 0 }; i++)
            {
                _test = await Api.GetDeliveryAsync(id, cancel.Token);
                if (_test is not { Attempts: > 0 })
                {
                    StateHasChanged();
                    await Task.Delay(TimeSpan.FromMilliseconds(500), Clock ?? TimeProvider.System, cancel.Token);
                }
            }
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested)
        {
            // closed or sent again
        }
        catch (ApiException exception)
        {
            _problem = exception.Message;
        }
        finally
        {
            _testing = false;
        }
    }

    public void Dispose() => _testCancel?.Cancel();

    private async Task RunAsync(Func<Task> action)
    {
        _busy = true;
        try
        {
            await action();
        }
        catch (ApiException exception)
        {
            _problem = exception.Message;
        }
        finally
        {
            _busy = false;
        }
    }

    private void Cancel() => Dialog.Cancel();

    private static int ActionOrder(string? action) => action switch { "created" => 0, "updated" => 1, "deleted" => 2, _ => 3 };

    private static Color ActionColor(string? action) => action switch
    {
        "created" => Color.Success,
        "updated" => Color.Info,
        "deleted" => Color.Error,
        _ when action?.EndsWith("_added", StringComparison.Ordinal) == true => Color.Success,
        _ when action?.EndsWith("_removed", StringComparison.Ordinal) == true => Color.Warning,
        _ => Color.Default,
    };

    private static string ActionIcon(string? action) => action switch
    {
        "created" => Icons.Material.Outlined.AddCircleOutline,
        "updated" => Icons.Material.Outlined.Edit,
        "deleted" => Icons.Material.Outlined.DeleteOutline,
        _ when action?.EndsWith("_added", StringComparison.Ordinal) == true => Icons.Material.Outlined.AddLink,
        _ when action?.EndsWith("_removed", StringComparison.Ordinal) == true => Icons.Material.Outlined.LinkOff,
        _ => Icons.Material.Outlined.Bolt,
    };

    private static string ModeCardStyle(bool selected) =>
        "height:100%;transition:border-color .15s;" + (selected ? "border:2px solid var(--mud-palette-primary);" : "border:2px solid transparent;outline:1px solid var(--mud-palette-lines-default);outline-offset:-2px;");

    private void ModeKey(Microsoft.AspNetCore.Components.Web.KeyboardEventArgs e, WebhookFilterMode mode)
    {
        if (e.Key is "Enter" or " ")
        {
            _mode = mode;
        }
    }

    /// <summary>The events of one entity set; the prefix of their names ("order_lines") names them all with "order_lines.*".</summary>
    /// <param name="System">The library's own set (users, groups, roles, tenants): listed under System, its events by their readable names.</param>
    private sealed record EntityEvents(string EntitySet, bool Watched, IReadOnlyList<WebhookEventTypeDto> Events, bool System)
    {
        /// <summary>The set's title for people (English, translated where shown).</summary>
        public string Title => Events.Select(e => e.SetTitle).FirstOrDefault(t => t is not null) ?? EnumLabels.Humanize(EntitySet);

        public string? Prefix => Events.Select(e => e.Name[..e.Name.LastIndexOf('.')]).Distinct().SingleOrDefault();
    }
}
