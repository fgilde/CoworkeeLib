using System.Web;
using Coworkee.Client.Blazor.Api;
using Coworkee.Client.Blazor.Components.Data;
using Coworkee.Client.Blazor.DynamicEntities.Components;
using Coworkee.Client.Blazor.DynamicEntities.Navigation;
using Coworkee.Client.Blazor.DynamicEntities.Runtime;
using Coworkee.Client.Blazor.Localization;
using Coworkee.Client.Blazor.Navigation;
using Coworkee.Client.Blazor.Security;
using Coworkee.Contracts.DynamicEntities;
using Coworkee.Contracts.Realtime;
using Microsoft.AspNetCore.Components;
using MudBlazor;
using MudBlazor.Extensions.Components.ObjectEdit.Options;
using MudBlazor.Extensions.Components.ObjectEdit;

namespace Coworkee.Client.Blazor.DynamicEntities.Pages;

/// <summary>
/// One record of a dynamic set at <c>/data/{Set}/{Id}</c>: its values in the groups and the grouping style of its schema (read-only; Edit opens
/// the edit dialog), a tab per set whose records belong to it and per set that refers to it, and the actions Raise version, Edit and Delete. The
/// open tab is in the address (<c>?tab=</c>). The page follows the record, the records behind its tabs and the schema without a reload; a record
/// deleted elsewhere says so and goes back to the list.
/// </summary>
public partial class DynamicDetail
{
    private const string Details = "details";

    private readonly DynamicEditErrors _errors = new();
    private DynamicSet? _set;
    private DynamicRecordDto? _record;
    private DynamicRow? _row;
    private ObjectEditMeta<object>? _meta;
    private List<RelatedTab> _tabs = [];
    private IReadOnlyList<DynamicPropertyDefinition> _files = [];
    private bool _history;
    private bool _documents;
    private (string Target, string? Set)? _owner;
    private (string Set, Guid Id) _shown;
    private bool _loaded;
    private bool _missing;
    private bool _canEdit;
    private bool _canDelete;
    private bool _deleting;
    private int _tab;
    private int _asked;

    [Inject] private DynamicEntitiesClient Client { get; set; } = null!;

    [Inject] private DynamicEditDialog Dialog { get; set; } = null!;

    [Inject] private DynamicRaise Raise { get; set; } = null!;

    [Inject] private PermissionStore Permissions { get; set; } = null!;

    [Inject] private CoworkeeLocalizer L { get; set; } = null!;

    [Inject] private CoworkeePages Links { get; set; } = null!;

    [Inject] private NavigationManager Nav { get; set; } = null!;

    [Inject] private IDialogService Dialogs { get; set; } = null!;

    [Inject] private ISnackbar Snackbar { get; set; } = null!;

    [Inject] private IServiceProvider Services { get; set; } = null!;

    /// <summary>The entity set (or the key of the schema) from the address.</summary>
    [Parameter] public string Set { get; set; } = string.Empty;

    [Parameter] public Guid Id { get; set; }

    /// <summary>The address of a record's page.</summary>
    public static string Path(string entitySet, Guid id) => $"{DynamicNavigationTargets.Path(entitySet)}/{id}";

    protected override void OnInitialized()
    {
        Client.Store.Changed += Follow;
        L.Changed += Follow;
    }

    protected override async Task OnParametersSetAsync()
    {
        if (_shown != (Set, Id))
        {
            (_shown, _set, _record, _row, _loaded, _missing, _deleting) = ((Set, Id), null, null, null, false, false, false);
            await LoadAsync();
            // the tab the address names; one it does not have (any more) is the first
            var wanted = HttpUtility.ParseQueryString(new Uri(Nav.Uri).Query)["tab"];
            _tab = Keys.FindIndex(key => string.Equals(key, wanted, StringComparison.OrdinalIgnoreCase)) + 1;
        }
    }

    // the tabs after Details, in their order: related sets, a tab per Files property, the history
    private List<string> Keys => [.. _tabs.Select(t => t.Key), .. _files.Select(f => $"files.{f.Name}".ToLowerInvariant()), .. _history ? new[] { "history" } : []];

    public void Dispose()
    {
        Client.Store.Changed -= Follow;
        L.Changed -= Follow;
    }

    /// <summary>Raising would change something: the record, or a record under it, is behind the current version of its schema (the server knows).</summary>
    private bool Behind => _record!.Behind;

    // where the page goes when its record is gone: the record it belongs to, else the list
    private string Back => Href(_record?.OwnerId is { } owner && _owner?.Set is { } set ? Path(set, owner) : DynamicNavigationTargets.Path(_set?.Schema.EntitySet ?? Set));

    private string Href(string path) => Links.Href(path) ?? path;

    // the schema was published or archived, the user's permissions or the language changed: the same record with other properties, tabs or titles
    private void Follow() => _ = InvokeAsync(async () =>
    {
        await LoadAsync();
        StateHasChanged();
    });

    private async Task LoadAsync()
    {
        var set = await Client.SetAsync(Set);
        if (set is null)
        {
            (_set, _record, _row, _loaded) = (null, null, null, true);
            return;
        }

        DynamicRecordDto record;
        IReadOnlyList<RelatedSetDto> related;
        try
        {
            record = await Client.Api.GetRecordAsync(set.Schema.EntitySet, Id);
            if (set.Schema.Versions.All(v => v.Number != record.SchemaVersion))
            {
                // published or raised a moment ago: a version the store has not seen yet. Asked for once per version: the reload tells this page too
                if (_asked == record.SchemaVersion)
                {
                    return;
                }

                _asked = record.SchemaVersion;
                await Client.Store.ReloadAsync();
                set = await Client.SetAsync(Set) ?? set;
            }

            related = await Client.Api.GetRelatedAsync(set.Schema.EntitySet, Id);
        }
        catch (ApiException exception) when (exception.Status is 404 or 403)
        {
            // a record the user does not see is none; a set the user may not read gets the library's "not allowed"
            (_set, _record, _row, _loaded, _missing) = (exception.Status == 404 ? set : null, null, null, true, exception.Status == 404);
            return;
        }
        catch (Exception exception) when (exception is ApiException or HttpRequestException)
        {
            // what is shown stays; the next signal asks again
            Snackbar.Add(exception is ApiException refused ? L[refused.Title ?? refused.Message] : L["The connection to the server was lost."], Severity.Error);
            _loaded = true;
            return;
        }

        var version = set.Version(record.SchemaVersion);
        var row = Client.Row(set, record);
        // every property as the edit dialog shows it, none to change; what the record belongs to has its own line above
        var locked = version.Definition.Properties.Select(p => p.Id).ToHashSet();
        var meta = ((object)row).ObjectEditMeta(m => DynamicEditMeta.Configure(m, set, version.Number, L, _errors, locked, chooseOwner: null));
        var keys = Keys;
        var open = _tab > 0 && _tab <= keys.Count ? keys[_tab - 1] : Details;
        var tabs = new List<RelatedTab>();
        // what belongs to the record first, then who refers to it
        foreach (var referrer in (set.Schema.ReferredBy ?? []).OrderByDescending(r => r.BelongsTo))
        {
            if (await Client.SetAsync(referrer.Set) is not { } other || other.MemberOf(0, referrer.Property) is not { } member)
            {
                continue;
            }

            var title = DynamicTexts.Title(other.Schema, L);
            var property = other.Version(0).Definition.Properties.First(p => string.Equals(p.Name, referrer.Property, StringComparison.OrdinalIgnoreCase));
            tabs.Add(new RelatedTab(
                other, referrer.Property, referrer.BelongsTo, referrer.BelongsTo ? title : $"{title} ({DynamicTexts.Title(property, L)})", $"{member} eq {Id}",
                // a new record under this one gets the version this one pinned when it was created
                record.ChildVersions?.GetValueOrDefault(other.Schema.Key) is > 0 and var pinned ? pinned : null));
        }

        var belongs = version.Definition.Properties.FirstOrDefault(p => p.Reference is { BelongsTo: true })?.Reference?.Target;
        _owner = belongs is null ? null : (belongs, (await Client.Store.FindAsync(belongs))?.EntitySet);
        _canEdit = await Permissions.HasAsync(set.Schema.Permissions.Edit);
        _canDelete = await Permissions.HasAsync(set.Schema.Permissions.Delete);
        // what the library shows of any record: files (a slot per Files property of the current version), history (with the audit trail), documents
        _files = [.. set.Version(0).Definition.Properties.Where(p => p.Type == DynamicPropertyType.Files)];
        _history = set.Schema.History && await Permissions.HasAsync(Contracts.Auditing.AuditPermissions.View);
        _documents = set.Schema.Documents && Services.GetService(typeof(Coworkee.Client.Blazor.Pdf.PdfExports)) is not null;
        (_set, _record, _row, _meta, _tabs, _loaded, _missing) = (set, record, row, meta, tabs, true, false);
        Count(related);
        _tab = Keys.IndexOf(open) + 1;
    }

    private void Count(IReadOnlyList<RelatedSetDto> related)
    {
        foreach (var tab in _tabs)
        {
            tab.Count = related.FirstOrDefault(r => string.Equals(r.Set, tab.Set.Schema.EntitySet, StringComparison.OrdinalIgnoreCase)
                && string.Equals(r.Property, tab.Property, StringComparison.OrdinalIgnoreCase))?.Count ?? 0;
        }
    }

    // the record in another session, as EntityWatch follows one; the signal of this page's own delete is no "deleted in the meantime"
    private async Task ChangedAsync(RealtimeEnvelope envelope)
    {
        if (EntityChangedPayload.From(envelope) is { IsDeleted: true } change && change.EntityType == _set?.Schema.Key)
        {
            if (!_deleting)
            {
                Snackbar.Add(L["This item was deleted in the meantime."], Severity.Warning);
                Nav.NavigateTo(Back);
            }

            return;
        }

        await LoadAsync();
    }

    // a record behind a tab was created, changed or deleted
    private async Task CountAsync()
    {
        try
        {
            Count(await Client.Api.GetRelatedAsync(_set!.Schema.EntitySet, Id));
        }
        catch (Exception exception) when (exception is ApiException or HttpRequestException)
        {
            // the numbers stay as they were: the record's own signal says when it is gone
        }
    }

    private void ShowTab(int index)
    {
        _tab = index;
        Nav.NavigateTo(Nav.GetUriWithQueryParameter("tab", index == 0 ? null : Keys[index - 1]), replace: true);
    }

    private async Task EditAsync()
    {
        if (await Dialog.ShowAsync(_set!, _row))
        {
            await LoadAsync();
        }
    }

    private async Task RaiseAsync()
    {
        if (await Raise.RunAsync(_set!.Schema.EntitySet, Id))
        {
            await LoadAsync();
        }
    }

    private async Task DeleteAsync()
    {
        var name = _record!.Display is { Length: > 0 } display ? display : DynamicTexts.Title(_set!.Schema, L);
        var message = L["Delete {0}? This cannot be undone.", name] + (_tabs.Any(t => t.BelongsTo) ? " " + L["What belongs to the record is deleted with it."] : string.Empty);
        if (!await Dialogs.ConfirmAsync(L["Delete"], message, L["Delete"], L["Cancel"], Icons.Material.Outlined.DeleteForever))
        {
            return;
        }

        // the signal of the own delete is no "deleted in the meantime"
        var back = Back;
        _deleting = true;
        try
        {
            await Client.Api.DeleteRecordAsync(_set!.Schema.EntitySet, Id);
            Snackbar.Add(L["Deleted"], Severity.Success);
            Nav.NavigateTo(back);
        }
        catch (ApiException exception)
        {
            _deleting = false;
            Snackbar.Add(L[exception.Title ?? exception.Message], Severity.Error);
        }
    }

    /// <summary>A tab of records that refer to the record through <see cref="Property"/>: those that belong to it, or plain references.</summary>
    private sealed record RelatedTab(DynamicSet Set, string Property, bool BelongsTo, string Title, string Filter, int? Version)
    {
        public string Key { get; } = $"{Set.Schema.EntitySet}.{Property}".ToLowerInvariant();

        public int Count { get; set; }
    }
}
