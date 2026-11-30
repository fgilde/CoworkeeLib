using Coworkee.Client.Blazor.Api;
using Coworkee.Client.Blazor.Components.Groups;
using Coworkee.Contracts.Identity;
using Microsoft.AspNetCore.Components;

namespace Coworkee.Client.Blazor.Components.Users;

/// <summary>
/// The groups of a user: on top the groups he is a direct member of as chips with their path ("Customer A / Hamburg"), below the shared <see cref="GroupTree"/>
/// (lazy, searchable) to tick more. Each click saves on its own as a single membership (<see cref="PendingToggles{TKey}"/>), so another administrator's
/// changes to the same user stay.
/// </summary>
public partial class UserGroupsTab
{
    private readonly PendingToggles<Guid> _toggles = new();
    private Dictionary<Guid, string> _saved = [];
    // paths of the groups found in the tree, for the ones ticked there before the reload brings their path
    private readonly Dictionary<Guid, string> _paths = [];
    private bool _canManage;
    private bool _canViewGroups;

    [Inject] private Navigation.CoworkeePages Links { get; set; } = null!;

    [Inject] private Blazor.Data.IODataClient OData { get; set; } = null!;

    protected override async Task PrepareAsync()
    {
        _canManage = await MayAsync(IdentityPermissions.Groups.ManageMembers);
        _canViewGroups = _canManage || await MayAsync(IdentityPermissions.Groups.View);
    }

    protected override async Task LoadAsync()
    {
        var groups = (await Api.GetUserDetailAsync(UserId)).Groups;
        var paths = await PathsAsync([.. groups.Select(g => g.Id)]);
        _saved = groups.ToDictionary(g => g.Id, g => paths.GetValueOrDefault(g.Id) ?? g.Name);
        Refresh();
    }

    // the paths only label the chips: without them the names stay
    private async Task<Dictionary<Guid, string>> PathsAsync(IReadOnlyCollection<Guid> ids)
    {
        try
        {
            return _canViewGroups ? await GroupPaths.OfAsync(OData, ids) : [];
        }
        catch (ApiException)
        {
            return [];
        }
    }

    private bool Has(Guid id) => _toggles.Shows(id, _saved.ContainsKey(id));

    // the ticked groups, rebuilt when a click or a load changes them (not on every render)
    private IReadOnlySet<Guid> _checked = new HashSet<Guid>();

    private void Refresh() => _checked = _saved.Keys.Union(_toggles.PendingOn).Where(Has).ToHashSet();

    private string PathOf(Guid id) => _saved.GetValueOrDefault(id) ?? _paths.GetValueOrDefault(id) ?? string.Empty;

    private List<(Guid Id, string Path)> Members() =>
        [.. _checked.Select(id => (id, PathOf(id))).OrderBy(g => g.Item2, StringComparer.CurrentCultureIgnoreCase)];

    private Task CheckedAsync((GroupNodeDto Node, bool Checked) click)
    {
        _paths.TryAdd(click.Node.Id, click.Node.Name);
        Toggle(click.Node.Id, PathOf(click.Node.Id), click.Checked);
        return Task.CompletedTask;
    }

    private void Toggle(Guid id, string path, bool on)
    {
        _ = _toggles.ToggleAsync(id, on,
            () => on ? Api.AddGroupMembersAsync(id, [UserId]) : Api.RemoveGroupMembersAsync(id, [UserId]),
            failure =>
            {
                if (failure is null)
                {
                    if (on)
                    {
                        _saved[id] = _saved.GetValueOrDefault(id) ?? path;
                    }
                    else
                    {
                        _saved.Remove(id);
                    }
                }

                // a failed save shows the saved state again
                Refresh();
                return SettledAsync(failure, path, () => { });
            });
        Refresh();
    }
}
