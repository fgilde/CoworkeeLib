using Coworkee.Contracts.DataFilters;
using Coworkee.Contracts.Realtime;
using Coworkee.Domain;
using Coworkee.Identity.Roles;
using Microsoft.AspNetCore.Identity;

namespace Coworkee.Identity.Domain;

// ponytail: every permission-relevant change reloads the permissions of the whole organisation; per-user topics when organisations get large.
// The data-filters signal (SignalsFor) costs one manifest check per signed-in client and a reload of open tables and reports; every UserGroup save
// sends it, also creates, renames and description edits that change nobody's filters, and a group import saves (and signals) once per row. The
// clients debounce it (ClientEntities, tables, reports). Narrow it to parent moves (and deletes) once the mapper sees the entry state.
internal sealed class IdentityRealtimeTopics : IRealtimeTopicMapper
{
    public IEnumerable<string> TopicsFor(object entity) => entity switch
    {
        IdentityUserRole<Guid> userRole => [RealtimeTopics.Type(nameof(User)), RealtimeTopics.Entity(nameof(User), userRole.UserId), RealtimeTopics.TenantPermissions],
        UserGroupMember member => [RealtimeTopics.Type(nameof(UserGroup)), RealtimeTopics.Entity(nameof(UserGroup), member.GroupId), RealtimeTopics.TenantPermissions],
        UserGroupRole groupRole => [RealtimeTopics.Type(nameof(UserGroup)), RealtimeTopics.Entity(nameof(UserGroup), groupRole.GroupId), RealtimeTopics.TenantPermissions],
        PermissionGrant or Role or UserGroup => [RealtimeTopics.TenantPermissions],
        IdentityUserClaim<Guid> { ClaimType: ActiveRole.ClaimType } => [RealtimeTopics.TenantPermissions],
        CustomPermission => [RealtimeTopics.GlobalPermissions],
        _ => [],
    };

    // roles, memberships, group moves and the active role decide which role and group filters apply: open tables, reports and client copies follow.
    // Rows without a TenantId (memberships, group roles, user roles, the active-role claim) signal the actor's tenant: identity handlers only reach
    // rows of the actor's own tenant (query filter, AddGroupMembers checks the user's tenant; impersonation acts as the target tenant). A future
    // cross-tenant admin feature must resolve the tenant from the group or user instead.
    public IEnumerable<string> SignalsFor(object entity) =>
        entity is IdentityUserRole<Guid> or UserGroupMember or UserGroupRole or UserGroup or IdentityUserClaim<Guid> { ClaimType: ActiveRole.ClaimType }
            ? [DataFilterTopics.TenantChanged]
            : [];
}
