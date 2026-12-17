namespace Coworkee.Client.Blazor.Data.Admin;

/// <summary>A row of the OData set "Users" with the user's direct roles and his group memberships, to tell how he has a role.</summary>
public sealed record RoleUserRow(Guid Id, string Email, string? FirstName, string? LastName, bool IsActive,
    IReadOnlyList<RoleUserRow.RoleLink>? Roles = null, IReadOnlyList<RoleUserRow.GroupLink>? Groups = null)
{
    public string Name => $"{FirstName} {LastName}".Trim();

    /// <summary>The user has <paramref name="roleId"/> himself, not only through a group.</summary>
    public bool HasDirectly(Guid roleId) => Roles?.Any(r => r.RoleId == roleId) == true;

    public sealed record RoleLink(Guid RoleId);

    public sealed record GroupLink(Guid GroupId);
}
