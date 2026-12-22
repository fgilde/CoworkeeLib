namespace Coworkee.Application.Groups;

/// <summary>The groups (organisation units) the current user works in; apps filter their rows by <see cref="ActiveAsync"/>.</summary>
public interface IGroupScope
{
    /// <summary>The groups the user is a direct member of.</summary>
    Task<IReadOnlyList<Guid>> MembershipsAsync(CancellationToken ct);

    /// <summary>
    /// Memberships and all their descendants; the memberships alone when the setting <c>Groups.MembershipIncludesSubgroups</c> is off; every group of the
    /// tenant with <c>Identity.Groups.ScopeAll</c>.
    /// </summary>
    Task<IReadOnlyList<Guid>> AccessibleAsync(CancellationToken ct);

    /// <summary>The user's selection where it applies (interactive sign-ins or <see cref="GroupScope.Selection"/>), limited to <see cref="AccessibleAsync"/>.</summary>
    Task<IReadOnlyList<Guid>> SelectedAsync(CancellationToken ct);

    /// <summary>The selected groups, exactly (a sub-group counts only when it is selected itself); <see cref="AccessibleAsync"/> when nothing is selected or inside <see cref="GroupScope.Unnarrowed"/>.</summary>
    Task<IReadOnlyList<Guid>> ActiveAsync(CancellationToken ct);

    /// <summary>
    /// The groups the caller is restricted to, a personal or publishable API key restricted to groups (<c>ApiKeyDto.GroupIds</c>): those the user still reaches
    /// (never empty: a key whose user reaches none of them is refused); null when nothing restricts the caller. <see cref="AccessibleAsync"/> and <see cref="SelectedAsync"/> already apply it; code that
    /// widens a view on its own (an "all records" permission while nothing is selected, <c>Identity.Groups.ScopeAll</c>) checks it first. Only for the key's own
    /// user: code acting as another user inside the request gets null. An empty or foreign selection under it (<see cref="GroupScope.Selection"/>) selects its groups.
    /// </summary>
    Task<IReadOnlyList<Guid>?> RestrictionAsync(CancellationToken ct) => Task.FromResult<IReadOnlyList<Guid>?>(null);

    /// <summary>Id, parent, code and name of any groups of the tenant.</summary>
    Task<IReadOnlyList<GroupNode>> NodesAsync(IEnumerable<Guid> ids, CancellationToken ct);

    /// <summary>The ancestors of a group, root first, without the group itself.</summary>
    Task<IReadOnlyList<GroupNode>> AncestorsAsync(Guid id, CancellationToken ct);

    /// <summary>The default group of the tenant (new users join it), null when there is none; an ordinary group otherwise.</summary>
    Task<Guid?> DefaultGroupIdAsync(CancellationToken ct);

    /// <summary>The users who own a group of the tenant ("account owners"), e.g. as notification recipients; empty for unknown groups.</summary>
    Task<IReadOnlyList<Guid>> OwnersAsync(Guid groupId, CancellationToken ct);
}
