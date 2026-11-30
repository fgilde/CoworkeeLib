namespace Coworkee.Identity.Groups;

/// <summary>
/// Whether a membership of a group gives access to its sub-groups (<see cref="Application.Groups.IGroupScope.AccessibleAsync"/>); on without a
/// registration, the account module ties it to the setting <c>Groups.MembershipIncludesSubgroups</c>. Off, a user works in his direct groups only.
/// </summary>
public interface ISubgroupMembershipSwitch
{
    Task<bool> IsEnabledAsync(CancellationToken cancellationToken);
}
