namespace Coworkee.Contracts.Identity;

/// <param name="FixedBy">
/// The code that finds the role by its name (<c>Coworkee:Identity:FixedRoleNames</c>): its name stays, its description can change; null for other roles.
/// </param>
public sealed record RoleDto(Guid Id, string Name, string? Description, bool IsSystem, bool SelectableForRegistration = false, bool IsDefault = false, string? FixedBy = null);
