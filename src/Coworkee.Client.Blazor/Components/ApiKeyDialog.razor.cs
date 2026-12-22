using Coworkee.Client.Blazor.Api;
using Coworkee.Client.Blazor.Navigation;
using Coworkee.Client.Blazor.Localization;
using Coworkee.Client.Blazor.Security;
using Coworkee.Contracts.Identity;
using Coworkee.Contracts.Net;
using Coworkee.Contracts.Widgets;
using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace Coworkee.Client.Blazor.Components;

/// <summary>
/// Creates an API key: personal, or publishable with the sites it works on (with <see cref="ApiKeyPermissions.CreatePublishable"/>); a name, an expiry,
/// optional allowed IP ranges, optional groups it is restricted to and the permissions, picked from the user's own (for a publishable key only those it
/// may carry). Closes with the <see cref="CreatedApiKeyDto"/>. With <see cref="Key"/> it changes that key's permissions and groups and closes with the
/// changed <see cref="ApiKeyDto"/>.
/// </summary>
public partial class ApiKeyDialog
{
    private static readonly int[] Lifetimes = [7, 30, 90, 180, 365];

    private readonly HashSet<string> _selected = new(StringComparer.Ordinal);
    private IReadOnlyList<PermissionGroupDto>? _groups;
    private string? _name;
    private string? _description;
    private int _days = 90;
    private bool _busy;
    private ApiKeyKind _kind = ApiKeyKind.Personal;
    private string? _origins;
    private string? _ranges;
    private List<Guid> _groupIds = [];
    private bool _groupsShown;
    private IReadOnlyList<GroupNodeDto>? _groupNodes;
    private IReadOnlyDictionary<Guid, string>? _groupNames;

    /// <summary>The key to change; null creates one.</summary>
    [Parameter] public ApiKeyDto? Key { get; set; }

    [Inject] private ICoworkeeApi Identity { get; set; } = null!;

    [Inject] private PermissionStore Permissions { get; set; } = null!;

    [CascadingParameter] private IMudDialogInstance Dialog { get; set; } = null!;

    [Inject] private IApiKeysApi Api { get; set; } = null!;

    [Inject] private CoworkeeLocalizer L { get; set; } = null!;

    [Inject] private ISnackbar Snackbar { get; set; } = null!;

    // the first line that is no site or no range, for the field's error
    private string? InvalidOrigin => Lines(_origins).FirstOrDefault(line => WidgetOrigin.Normalize(line) is null);

    private string? InvalidRange => Lines(_ranges).FirstOrDefault(line => !IpRange.TryParse(line, out _));

    private bool CanCreate => !_busy && _groups is not null && _selected.Count > 0 && _groupIds.Count <= 100
        && (Key is not null || (!string.IsNullOrWhiteSpace(_name) && InvalidRange is null
            && (_kind == ApiKeyKind.Personal || (InvalidOrigin is null && Lines(_origins).Count > 0))));

    protected override async Task OnInitializedAsync()
    {
        if (Key is { } key)
        {
            _kind = key.Kind;
            _selected.UnionWith(key.Scopes);
            _groupIds = [.. key.GroupIds ?? []];
        }

        await Task.WhenAll(LoadScopesAsync(), LoadGroupsAsync());
    }

    // the groups the user reaches: the user's own list, or with ScopeAll every group of the organisation, loaded lazily by the tree; no groups, no field
    private async Task LoadGroupsAsync()
    {
        try
        {
            var mine = await Identity.GetMyGroupsAsync();
            if (await Permissions.HasAsync(IdentityPermissions.Groups.ScopeAll))
            {
                // the lazy tree names what it loads; the key's groups need their names at once (the memberships are only part of them)
                _groupNames = await VisibleFor.GroupNamesAsync(Identity) ?? mine.ToDictionary(g => g.Id, g => g.Name);
                _groupsShown = mine.Count > 0 || _groupIds.Count > 0 || (await Identity.GetGroupChildrenAsync(null)).Count > 0;
            }
            else
            {
                var children = mine.ToLookup(g => g.ParentId);
                _groupNodes = [.. mine.Select(g => new GroupNodeDto(g.Id, g.ParentId, g.Code, g.Name, null, children[g.Id].Count(), 0))];
                _groupsShown = mine.Count > 0 || _groupIds.Count > 0;
            }
        }
        catch (ApiException)
        {
            // no identity API: keys without groups, as before
            _groupsShown = _groupIds.Count > 0;
        }
    }

    private Task LoadScopesAsync() => Snackbar.RunAsync(async () =>
    {
        var kind = _kind;
        var groups = await Api.GetScopesAsync(kind);
        // switched again meanwhile: the answer for the other kind would offer its permissions
        if (kind == _kind)
        {
            _groups = groups;
        }
    });

    // a publishable key offers fewer permissions: the choice starts over
    private async Task ChangeKindAsync(ApiKeyKind kind)
    {
        if (kind == _kind)
        {
            return;
        }

        _kind = kind;
        _groups = null;
        _selected.Clear();
        await LoadScopesAsync();
    }

    private void Toggle(string permission, bool on)
    {
        if (on)
        {
            _selected.Add(permission);
        }
        else
        {
            _selected.Remove(permission);
        }
    }

    private void ToggleGroup(PermissionGroupDto group, bool on)
    {
        foreach (var permission in group.Permissions)
        {
            Toggle(permission.Name, on);
        }
    }

    private void Cancel() => Dialog.Cancel();

    private async Task CreateAsync()
    {
        _busy = true;
        var scopes = _groups!.SelectMany(g => g.Permissions).Select(p => p.Name).Where(_selected.Contains).ToList();
        if (Key is { } key)
        {
            ApiKeyDto? changed = null;
            await Snackbar.RunAsync(async () => changed = await Api.UpdateAsync(key.Id, new UpdateApiKeyRequest(scopes, _groupIds)));
            _busy = false;
            if (changed is not null)
            {
                Dialog.Close(DialogResult.Ok(changed));
            }

            return;
        }

        CreatedApiKeyDto? created = null;
        var origins = _kind == ApiKeyKind.Publishable ? Lines(_origins).Select(line => WidgetOrigin.Normalize(line)!).Distinct().ToList() : null;
        var ranges = Lines(_ranges).Select(line => IpRange.Parse(line).ToString()).Distinct().ToList();
        await Snackbar.RunAsync(async () => created = await Api.CreateAsync(
            new CreateApiKeyRequest(_name!.Trim(), _description, DateTimeOffset.UtcNow.AddDays(_days), scopes, _kind, origins, ranges, _groupIds)));
        _busy = false;
        if (created is not null)
        {
            Dialog.Close(DialogResult.Ok(created));
        }
    }

    private static List<string> Lines(string? text) => [.. (text ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)];
}
