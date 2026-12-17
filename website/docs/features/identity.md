---
title: "Identity and permissions for ASP.NET Core apps"
description: "Users, roles, groups and permissions down to single resources, an OpenIddict auth server with BFF, Keycloak or any OIDC provider, API keys and data export."
---

# Identity and security

Sign-in runs on its own host, an OpenID Connect server built on OpenIddict. The web host acts as backend for frontend: it does the code flow with PKCE, keeps the tokens in a server-side session and hands the browser a cookie. The API checks bearer tokens. The browser never holds an access token.

A new installation either seeds its tenant, administrator and roles from the migration service (the template does that) or asks for them in a setup wizard on first start, which is how Sharemee comes up.

![Role page: name and description edited in place, the permission matrix grouped by module](../assets/screenshots/role-permissions.webp){ .shot loading=lazy }

## Who may do what

Permissions are strings that modules define. They are granted to roles, to groups or to one user, and the role editor shows them as a matrix with a toggle per group. A request declares what it needs with `[RequiresPermission]`, and the dispatcher checks it before the handler runs.

Grants can also target a single resource, one folder for example, and inherit down a hierarchy you describe with `IResourceHierarchy`. Blazor pages hide buttons and menu entries the user can't use, but that is cosmetic. The server decides.

Permissions can also come from data: `services.AddComputedPermission(...)` grants one while a check of your own holds (the user leads a team, say), and it counts wherever a role grant does ([computed permissions](../security/permissions.md#computed-permissions)). `IPermissionChecker.UsersGrantedAsync` and `GET /api/v1/identity/users/granted` list who holds a permission through roles, own and group grants ([who holds a permission](../security/permissions.md#who-holds-a-permission)), and `ISystemDispatcher` runs a request as the system with exactly the permissions it names ([acting as the system](../security/permissions.md#acting-as-the-system)).

Administrators edit everything about a user on one page, from the email address to lockout and two-step verification reset. User managers who are no administrators reach only users who hold no permission they lack, never an administrator, and hand out only permissions they hold ([other accounts](../security/permissions.md#other-accounts-and-handing-out-permissions)). *Sign out everywhere* and *Lock* act at once: tokens carry a hash of the security stamp, the API compares it on every request, and with Redis the other instances hear about it immediately. Open tabs of the ended sessions learn it over realtime (`SessionRevoked`) and sign out at once. Users change their own password on the account page or with `PUT /api/v1/identity/me/password`; their other sessions end, the calling one stays ([signing out everywhere](../security/clients.md#signing-out-everywhere-and-locking)).

Every sign-in is a [session](../security/clients.md#sessions): *Administration › Monitoring › Sessions* lists who is signed in where (device, browser, IP address, app, last activity, the number per user) and ends one session or all of a user, the user page shows his, and users end their other sessions on the account page; the browser of an ended session is signed out at once. The setting *Sessions per user* (default unlimited) and a user's own limit decide how many he may have; a sign-in beyond it ends the oldest sessions or is refused.

## User administration

*Administration › Users* lists the accounts. The menu at the end of a row holds what can be done with one user, each entry only with its permission: *Roles…*, *Groups…*, *Permissions…* and *Sessions…* open the same parts as the user's page in a side sheet, titled *Roles of Bob* and so on, ready to click; *Send password reset*, *Sign out everywhere*, *Lock* or *Unlock*, *Log in as* and *Delete user* act on the account. The roles column shows the roles; they change through *Roles…*.

*Import* (with `Identity.Users.Manage`) creates and updates users from a CSV, Excel or JSON file with their groups and roles, by the same rules as *New user*; passwords are not imported, new users get the invitation mail. See [importing users](../web/import-export.md#users).

![A user import without a mail server: two new users, the hint that they get no invitation and *Undo import*, dark (Code)](../assets/screenshots/import-users-result-dark.webp){ .shot loading=lazy }

*New user* (with `Identity.Groups.ManageMembers`) picks the groups in a searchable group picker: the field opens the group tree with a search (it loads lazily, so thousands of groups are fine) and chips below list the chosen groups; closing a chip removes only that group. The same `GroupPickerField` is a component of its own:

```razor
<GroupPickerField Label="Groups" @bind-Value="groupIds" ShowIncludeSubgroups="true" Max="100" />
```

`Value` is an `IEnumerable<Guid>` (declare `groupIds` as that). In the lazy tree chips show the groups checked in this session; sub-groups taken along and preset ids without a known name count in the summary and against `Max` but get no chip. `Nodes` gives it a fixed set of groups instead of the lazy tree, `Max` shows an error (`HasError`) above that many and makes a surrounding `MudForm` (a MudEx edit dialog) invalid, so it cannot be saved.

The user's page has the status and the account actions on top and tabs below:

- **General**: the profile form, language, picture, the ways to sign in, *Delete user*.
- **Roles**: all roles of the tenant as one checklist: his roles ticked on top, the others below, each part by name, with a count (*3 of 12 assigned*). The filter field narrows both parts. Ticking gives a role, unticking takes it away. Changing roles needs `Identity.Users.Manage`; without it the checkboxes are disabled and a reader with `Identity.Roles.View` still sees all roles.
- **Groups**: on top, under *Member of*, the groups he is a direct member of as chips with their path (*Customer A / Hamburg*); closing a chip takes the user out of that group. Below, the shared group tree (the one of the groups page): it loads level by level and searches on the server, so it works with thousands of groups; ticked groups are his memberships, in bold. Ticking adds the user, unticking takes him out, each click saves at once. Membership of a group already reaches its sub-groups, so there is no *with sub-groups* switch (with [*A membership includes the sub-groups*](#does-a-membership-reach-the-sub-groups) off, tick each sub-group the user works in). Changing memberships needs `Identity.Groups.ManageMembers`; without it only the chips show.
- **Permissions**: everything he holds through all his roles, with where it comes from: *Role X*, *Role X through group Y*, *Group Y* (a grant to the group), *Granted directly* or *Computed* ([computed permissions](../security/permissions.md#computed-permissions)). A permission another one implies shows the source of that one. With `Identity.Permissions.Manage` a checkbox per permission grants it to the user directly; *Held only* switches between what he holds and all permissions. The tab only grants: what roles and groups give changes on the role or group. Like the other tabs it has the filter on top and says *Read only* to who may not change it.
- **Sessions**: his sessions, live, with his session limit (`Identity.Sessions.View`).
- **Files** (with `Coworkee.Files`, `Files.View`): the files he uploaded, his registration documents apart under *Registration documents* (those need `Files.Registrations.View`, see [registration](../security/registration.md)), the rest under *Other files*, each with name, size and date. A click opens the preview in a side sheet, the button at the end downloads it; the list reloads live when files change.

Modules and apps add their own tabs after these, each shown only with its permission. The component gets the user's id:

```csharp
builder.Services.AddUserDetailTab<UserDocuments>("Documents", DocumentPermissions.Documents.ManageAll, Icons.Material.Outlined.Description, order: 200);
// UserDocuments has [Parameter] public Guid UserId { get; set; }
```

Added tabs follow each other by `order`; the library's *Files* tab has 100.

Every tick and every remove saves on its own at once. The change shows before the server answers, the saves run one after another in the background and the page stays usable, so an administrator can tick ten groups in a row. In the Groups tab the chips follow the clicks at once, another administrator's change appears as a chip and a tick. A save the server refuses takes back only its own item and the snackbar says why. Each click sends one change, not the whole list: `POST`/`DELETE /api/v1/identity/users/{id}/roles/{roleId}`, `POST /api/v1/identity/groups/{id}/members/add` and `remove`, `POST`/`DELETE /api/v1/identity/permissions/grants/User/{id}/{name}`. Two administrators editing the same user therefore never undo each other, and the open tabs reload when anyone changes roles, groups or grants (`RealtimeTopics.TenantPermissions`). `GET /api/v1/identity/users/{id}/permissions/sources` returns the permissions with their sources (`UserPermissionsDto`, `Identity.Users.View`); `ICoworkeeApi` has `AddUserRoleAsync`, `RemoveUserRoleAsync`, `AddGrantAsync`, `RemoveGrantAsync` and `GetUserPermissionsAsync`.

The tabs are components of their own in `Coworkee.Client.Blazor.Components.Users` that need only the user's id, so an app can place them anywhere, on a page or in a dialog:

```razor
<UserRolesTab UserId="userId" />
<UserGroupsTab UserId="userId" />
<UserPermissionsTab UserId="userId" />
```

```csharp
await dialogs.ShowComponentInDialogAsync<UserGroupsTab>("Groups", string.Empty, t => t.UserId = userId, await EditDialogExtensions.SideSheetAsync());
```

## Log in as another user

Support staff see what a user sees without knowing the password: *Log in as* on the users list and on the user's page needs `Identity.Users.Impersonate` ("Sign in as other users", implies `Users.View`, not part of `Users.Manage`). The target is another active, unlocked user of the same tenant, and nobody impersonates while impersonating already. The target holds **no permission the caller lacks**: effective permissions of all roles on both sides, whatever role either has picked as active role. A permission on a single resource (`ResourcePermission`) counts unless the caller holds it globally or on the same resource. Every group the target is a direct member of must lie in the caller's groups or their subtrees (also when memberships do not [reach the sub-groups' data](#does-a-membership-reach-the-sub-groups)); `Identity.Groups.ScopeAll` waives that. A support user of one customer group therefore cannot sign in as a user of another, a member of a parent group can sign in as members of its sub-groups. The API checks this when it issues the ticket (`POST /api/v1/identity/users/{id}/impersonation`, `ICoworkeeApi.StartImpersonationAsync`), the auth server again when it redeems it and on every authorization and token refresh of the impersonation.

The ticket is valid for a minute and only for the signed-in user who asked for it. It travels in the query string (`/bff/impersonate?ticket=...` to the auth server page `/Account/Impersonate`), so request logs and the browser history may hold it; outside the impersonator's own sign-in it is worthless, and after a minute anyway. The auth server signs the browser in as the target and comes back through `/bff/login`, so the app session switches too. From then on every token has the target as `sub` plus `impersonator` (user id) and `impersonator_name`, the access token also `impersonator_stamp` (a hash of the impersonator's security stamp) and `impersonation_started`. `ICurrentUser.ImpersonatorId` reads it on the API, and the audit log records it next to the user (`AuditEntry.ImpersonatorId`, "impersonated by" on the audit page, `GET /api/v1/audit?impersonatorId=...`). Background jobs, outbox messages, integration events and Elsa workflows started by the user carry it along (`JobEnvelope`, `OutboxMessage`, `IntegrationMessage`, `ImpersonatedUser(userId, tenantId, impersonatorId)`), so their changes name the impersonator too. The app bar shows who signed in as the user; *Back to my account* in the user menu (`/bff/stop-impersonation` to `/Account/StopImpersonation`) revokes the refresh tokens of the impersonation and signs the impersonator in again, persistent if his own sign-in was. Start and stop are logged.

The impersonation ends at the next authorization or token refresh, with its tokens revoked and the browser signed out, when:

- the impersonator signs out everywhere, gets a new password, is locked or deactivated (his security stamp no longer matches `impersonator_stamp`); *Back to my account* then signs the browser out instead of in;
- the rules no longer hold: the impersonator lost `Identity.Users.Impersonate`, the target got a permission, group or resource grant the impersonator lacks, or was locked;
- it lasts longer than `Coworkee:Auth:MaxImpersonationDuration` (`AuthServerOptions.MaxImpersonationDuration`, 8 hours by default).

The rules run again on every authorization and refresh: a few queries per refresh of an impersonating session, nothing for other sessions.

Whenever the auth server ends an impersonation (*Back to my account*, expiry, a rule that no longer holds, signing out there), it writes `ImpersonationEnded(TargetId, ImpersonatorId, SessionId)` to the outbox. The host that processes the outbox (the api) sends `ImpersonationEnded` with an `ImpersonationEndedPayload` on the topic of the impersonating sign-in, `session:{sid}` (`RealtimeTopics.Session`), so its other tabs and apps learn it at once instead of at their next token refresh. Only a connection whose token carries that `sid` may follow the topic, so the target's own sessions learn nothing of the impersonation or who did it. Tokens and the ID token carry the `sid`, the BFF passes it on (`BffUserDto.SessionId`), and `SessionGuard` of the Blazor layout follows its session topic while impersonated and signs in again (`/bff/login`). A single-page app follows `session:{sid}` of its own access token the same way.

Only clients with `AllowImpersonation` (`Coworkee:Auth:Clients:<n>:AllowImpersonation`, default off) serve an impersonation, also on refresh; the others, such as Grafana, Kibana or AirWorks, answer `access_denied`. In the app host, `AddWeb` turns it on for the web client. An impersonator never consents for the user: a client with explicit consent that the user has not allowed himself answers `consent_required`, and the consent page answers 403.

While impersonating, the account pages of the auth server (password, two-step verification, passkeys, applications, the forced password change and the consent page) answer 403, signing out at the auth server (`/Account/Logout`, end session) revokes the impersonation's tokens, and requests marked `[NotWhileImpersonating]` are refused (`auth.impersonating`): changing the own e-mail address or password, creating API keys, exporting personal data, deleting the account, choosing the active role, and creating or changing webhooks and report subscriptions. The check also holds in jobs and handlers that act for the user. Mark own requests of that kind the same way. Access tokens issued during the impersonation stay valid until they expire (`AccessTokenLifetime`, 15 minutes by default), so at most that long after *Back to my account*, but the BFF no longer holds them. Impersonation stays within one tenant. Resource restrictions (`IResourceRestriction`) that take access away from the impersonator are not compared: as the user he sees what the user sees. Work dispatched with `ISystemDispatcher` runs as the system and does not name the impersonator.

## Group tree and scope

Groups form a tree per tenant, so they can stand for organisation units: customers, subsidiaries, branches. A group has an optional parent and a `Code`, a path of 5-digit segments (`00001.00003`) that only the handlers maintain. Create a group under a parent, move it (`PUT /api/v1/identity/groups/{id}/parent`, the subtree moves along) or delete it, which removes its sub-groups too. Names are unique among siblings, the depth is limited to 16. Groups of an existing app become roots; the migrations host gives them their codes on the next run.

Users are members of any number of groups. **Units grant nothing by themselves**: a group only decides what a user sees. Groups can still carry roles as before (Roles tab), but a parent's role is not inherited by its sub-groups. Members are added, removed or moved all at once to another group with `Identity.Groups.ManageMembers` (implied by `Identity.Groups.Manage`). *Add member* on the Members tab opens the [user selection](../fundamentals/event-targets.md#choosing-users-in-blazor) without *Everyone matching the filter*: it offers only users who are not members yet, takes several at once (search, facets, *Add a user*) and adds them with one call when you click *Add (n)* (`POST /api/v1/identity/groups/{id}/members/add`, `ICoworkeeApi.AddGroupMembersAsync`). `Identity.Groups.ScopeAll` ("Work in any group") makes every group of the tenant accessible, for operators who belong to no unit; administrators with all permissions have it. The tree endpoints (`/groups/children`, `/groups/tree`) accept `Groups.View` or `ScopeAll`.

When units are customers, `Coworkee:Identity:GroupScopedAdministration` limits administrators without `ScopeAll` to their groups, the sub-groups and their members: the users and groups pages, the group tree (it starts at the top groups of their reach), the *New user* dialog (the new user joins one of their groups), OData, search and the AI tools show only those, and users who also belong to another unit are changed only by someone reaching all their groups. See [group-scoped administration](../security/permissions.md#group-scoped-administration).

Which rows the members of a group see can be narrowed further with [data filters](data-filters.md): filters per group and role that users never see.

On the groups page the tree loads lazily, with a search, counts, and tabs for General, Members and Roles. `?group={id}` deep-links to a group. Apps add their own tabs:

```csharp
services.AddGroupDetailTab<OrganisationCodes>("Organisation codes", ShipmentPermissions.Shipments.View);
// the component has [Parameter] public Guid GroupId { get; set; }
```

### Which groups a user sees

`IGroupScope` (namespace `Coworkee.Application.Groups`, no Identity reference needed) answers per request:

| Method | Result |
|---|---|
| `MembershipsAsync` | the groups the user belongs to directly |
| `AccessibleAsync` | memberships and all their sub-groups (only the memberships when the setting below is off); every group of the tenant with `ScopeAll` |
| `SelectedAsync` | the user's selection, limited to what is accessible |
| `ActiveAsync` | exactly the selected groups (a parent alone is only that group); `AccessibleAsync` when nothing is selected |
| `NodesAsync`, `AncestorsAsync` | `GroupNode(Id, ParentId, Code, Name)` of groups or the path above one (root first) |

#### Does a membership reach the sub-groups?

The setting `Groups.MembershipIncludesSubgroups` (*A membership includes the sub-groups*, group *Groups*, scopes `Global` and `Tenant`, defined by the account module) decides whether a member of a group also works in its sub-groups. It is on by default: a member of P reaches P's whole subtree. Off, `AccessibleAsync` is the memberships alone: a member of P and of its child C works in exactly P and C, never in P's other children, and with nothing selected sees P's and C's rows only. Everything built on `AccessibleAsync`, `SelectedAsync` and `ActiveAsync` follows: the picker and *All my groups*, the group part of data filters, cached queries, client copies, reports (visibility and the groups a report may be shared with), exports and `GET /groups/{id}/subtree`. A stored selection of a group out of reach is ignored. `ScopeAll` still reaches every group.

The setting changes data access, not administration. With it off, a group manager or owner of P still administers P's sub-groups and their members ([group-scoped administration](../security/permissions.md#group-scoped-administration), data filters of the sub-groups), impersonation still reaches members of sub-groups, an event target `Group(P)` still notifies the members of P's sub-groups, and P's data filters still apply to C.

An app sets its own default in configuration, `Coworkee:Settings:Defaults:Groups.MembershipIncludesSubgroups`; administrators can still change it on the settings page (System tab, and per tenant on the Tenant tab):

```json title="appsettings.json of the API host"
{ "Coworkee": { "Settings": { "Defaults": { "Groups.MembershipIncludesSubgroups": "false" } } } }
```

```csharp title="Program.cs of the API host, before builder.Build()"
builder.Configuration["Coworkee:Settings:Defaults:Groups.MembershipIncludesSubgroups"] = "false";
```

A change reaches everyone at once: the account module publishes the permission topic (`global:permissions` for the system value, `tenant:permissions` for a tenant's), on which `GroupScopeState` reloads the user's groups, and the data-filters signal, on which open tables, reports and client copies reload. Server caches are keyed by the active groups themselves, so they never serve the old scope. Without the account module the setting does not exist and memberships reach their sub-groups; register your own `ISubgroupMembershipSwitch` (`Coworkee.Identity.Groups`) to decide otherwise.

The picker in the app bar stores the selection per user on the server (`cw.GroupSelections`): nothing selected means everything the user may reach, some groups selected means exactly those, a parent without its sub-groups unless they are selected too. The picker's *Include sub-groups* switch (default on, remembered per user in the browser) selects or clears the whole subtree with one click; `GET /api/v1/identity/groups/{id}/subtree` (`ICoworkeeApi.GetGroupSubtreeIdsAsync`) returns the descendant ids within the caller's access. A new group joins the stored selection of users who hold its parent and all the parent's other children (a fully selected subtree), not of users who picked a parent with children alone; a selected group without sub-groups counts as a whole subtree, so its first sub-group joins. Only creating joins: moving a group below a selected one does not, and groups created by the group import are left out. *Select all* without a search goes back to the empty selection (every accessible group), with a search it adds the matches and, with the switch on, their sub-groups (not in the lazily loaded tree of `Identity.Groups.ScopeAll`, which adds the matches only). Selections and export schedule groups stored before are converted once by the seed (`GroupSelection.Exact`, `ExportSchedule.GroupsExact`), which adds their sub-groups so users keep their data; a user who lost access to a stored parent but still reaches one of its children sees that child's subtree afterwards instead of every accessible group, and picks groups again once. A selection never widens access, and a stale one (the user lost the membership) is ignored. It applies to interactive sign-ins only; personal API keys, MCP, service clients and background jobs see `AccessibleAsync`. Without a user every list is empty; bypasses (a "view all" permission) are the app's business. Selections of one user that arrive at once (a browser sending its first one twice) are saved one after the other: both succeed, the later one stays, never a mix of both.

Apps scope their rows with a filter written once against `ActiveAsync`:

```csharp
using Coworkee.Application.Groups;
using Coworkee.OData;
using Microsoft.EntityFrameworkCore;

internal sealed class ShipmentFilter(IGroupScope scope) : IODataEntityFilter<Shipment>
{
    public async Task<IQueryable<Shipment>> ApplyAsync(IQueryable<Shipment> query, CancellationToken ct)
    {
        var ids = (await scope.ActiveAsync(ct)).ToList();
        return query.Where(s => EF.Parameter(ids).Contains(s.GroupId));
    }
}

// in the module
services.AddScoped<IODataEntityFilter<Shipment>, ShipmentFilter>();
```

`EF.Parameter` matters on SQL Server, which rejects more than 2100 parameters from a plain `Contains`.

The selection decides what **lists** show, not what a user may open. The library narrows collections, `$count`, facets, search, export, `QueryData`, client entities and reports by the selection. By-key reads, the guards of attachments and social features (`VisibleIdsAsync`, so tag link counts too), history, import matching, workflow visibility and webhooks run unnarrowed, so a link to a record of another unit still opens. Code of your own that means access, not listing, wraps in `using (GroupScope.Unnarrowed())`. Exports started in the UI capture the selection when requested and the job runs under `GroupScope.Selection(ids)`; if every captured group is stale by then, the file falls back to everything accessible. The client-entity mirror follows the selection (`IClientEntityPartitionPart`), so changing it resyncs the browser copy.

Place `<GroupScopePicker />` in your app bar yourself; the template layout does not include it, and it hides itself for users without accessible groups. Its checks are a draft: the selection is saved once, when the list closes (a click outside or on the button again), and the button shows the save. It has no Apply or Cancel button. "Select all" checks every group the list shows (with a search: the matches, not their ancestors) and keeps the checks made before; "Deselect all" clears them, which is "All my groups" (an empty selection narrows nothing). With `ScopeAll` "Select all" may check thousands of groups; `SelectGroups` takes them in one request. The search stays in view while the list scrolls. Data tables reload when the selection changes (`GroupScopeState`). So do they, live, when the groups the user may pick change: an administrator adds or removes a membership, moves or deletes a group. `GroupScopeState` follows the tenant's permission topic (`RealtimeTopics.TenantPermissions`), reloads the user's groups once per burst and, only if they or the stored selection changed, drops the client copies of the old scope and raises `Changed`; a removed group disappears from the picker and its rows from tables and copies. And `IClientDataCache` is the seam for your own client-side caches.

The group tree (the groups page, the picker, the group picker dialog) is one virtualized list of rows (`MudVirtualize`, a fixed row height of `GroupTree.RowHeight` pixels, indented by depth): all top groups load in one call, children when a node opens, and only the rows in view are rendered, so thousands of top groups (an import) scroll freely, with no paging and no "Show more". A search lists its matches with their ancestors in the same list. A click on a row selects it (in the picker: checks it); Enter does the same, the arrow keys open and close a node. A deep link scrolls the chosen group into view. A bar shows while the tree or the chosen group loads. `ListStyle` (e.g. `max-height:60vh;overflow:auto`) gives the tree a scroll area below the search field, which stays in view.

Group import (`Groups.Manage`) takes `Name`, `Description` and `ParentPath` ("Customer A/Hamburg") and is an upsert by path: a group of that name at that path gets its description updated, otherwise it is created. Missing parents are not created implicitly (an earlier row of the same file may create them); an unknown parent is an error row. A `/` in a name cannot be addressed by path, empty path segments are ignored, a blank description does not clear an existing one, and a dry run cannot flag unknown paths (a real run does). The groups page has Import and Export buttons; the `Groups` set has a computed `ParentPath`, and the export writes `Name`, `Description` and `ParentPath` in tree order, so an export imports again, for example into another tenant. The Users OData set exposes `Groups` (the user's memberships) for filters such as `Groups/any(m: m/GroupId eq {id})`. The `Groups` set carries `Roles` but no member list, since a group can have thousands of members: count or list them on `Users` with that filter.

### Owners, default group and default role

**Owners** ("account owners") are members marked on the Members tab (star, `Identity.Groups.ManageMembers`) or with `PUT /api/v1/identity/groups/{id}/owners` (`ICoworkeeApi.SetGroupOwnersAsync`). The list replaces the owners; owners who are not members join the group, and leaving the group ends the ownership. Moving members does not carry ownership along. `GroupDto.OwnerIds` lists them, OData finds them with `Users?$filter=Groups/any(m: m/GroupId eq {id} and m/IsOwner)`, and server code asks `IGroupScope.OwnersAsync(groupId)`, for example for notification recipients:

```csharp
await notifier.NotifyAsync(await scope.OwnersAsync(groupId, ct), "booking.created", "New booking", text, link, ct);
```

The **default group** is the group new users join. One group per tenant can be it (a filtered unique index on `cw.Groups` enforces that; of two concurrent changes one may get 409 `identity.default_group_conflict`; inside a transaction of the caller the database error is thrown instead): the switch *Default group for new users* on the General tab (`Identity.Groups.Manage`), `PUT /api/v1/identity/groups/default` with `{ "groupId": ... }` (null clears it) or `ICoworkeeApi.SetDefaultGroupAsync`. Every signed-in user can read its id (`GET /api/v1/identity/groups/default`, `ICoworkeeApi.GetDefaultGroupIdAsync`, `IGroupScope.DefaultGroupIdAsync`). The seed creates it by name:

```csharp
services.AddCoworkeeIdentitySeed(seed =>
{
    seed.DefaultGroup = "Default Organization Unit";
    seed.Roles.Add(new SeedRole("Customer", "Every new user", [ShipmentPermissions.Shipments.View]) { IsDefault = true });
});
```

A **default role** (`Role.IsDefault`, *Given to new users* on the role page, `RoleRequest.IsDefault`; null keeps the value) is given to every new user. System roles cannot be default. Turning the flag on (and *Offered in the registration*) needs `Identity.Users.Manage` and every permission of the role; otherwise the request fails with 403 (`identity.role_offer_more_permissions`). A role that already has the flag can be renamed with `Roles.Manage` alone. The same rule covers everything else new users get: making a group the default (its roles and its own grants), adding roles to the default group, and adding grants to a default role, a role offered in the registration, a role of the default group or the default group itself. The caller needs `Identity.Users.Manage` and must hold what is handed out, so `Groups.Manage` or `Permissions.Manage` alone cannot pass on more than the caller has. Adding or removing roles and grants anywhere else needs the permissions involved as well ([handing out permissions](../security/permissions.md#other-accounts-and-handing-out-permissions)); assigning a default role or the default group to an existing user does not.

Both apply to **every way a user is created**: *Create user*, self registration, the completion step of an external sign-up, the first single sign-on, the seed and its development sync, a new tenant's first admin, and app code that creates users through `UserManager` or `CreateUser` (an import, for example). Global default roles apply in every tenant, tenant roles in their own. A new user joins the default group only when it joins no other group in the same save. Existing users are not changed when a role or group becomes default.

The default group is an **ordinary group** for `IGroupScope`: its members have it in their memberships, accessible and active groups. The library does not hide anything in it. An app whose records booked in the default group stay private to their creator adds that to its filter:

```csharp
var ids = (await scope.ActiveAsync(ct)).ToList();
var standard = await scope.DefaultGroupIdAsync(ct);
return query.Where(s => EF.Parameter(ids).Contains(s.GroupId) && (s.GroupId != standard || s.CreatedBy == user.UserId));
```

!!! warning "Realtime and units as customers"
    `[Realtime]` still broadcasts `type:X` to everyone with the view permission. When units are customers in one tenant, clients of other units see the ids and changed property names of records they may not open (and reload). Per-group topics are a follow-up.

Workflow approvers, mail to a group, resource permissions, group roles and owners use **direct** membership, not the tree.

## Keycloak and other providers

Any OpenID Connect provider can sign users in; each one is a section under `Coworkee:Auth:External:Providers`. An external login joins an existing account only when the provider marks the email as verified (or is configured with `TrustEmail`). In development, `options.UseKeycloak()` in the Aspire app host starts Keycloak with a realm that has the same users and passwords as the app.

Whether people sign in with a password, with [sign-in providers](../security/sign-in-providers.md) (Google, Microsoft, Entra ID, Apple, GitHub and more, also added by administrators at runtime) or both is the setting `Auth.SignInMethods`, changeable at runtime. Self registration (off unless `Account.AllowRegistration` is set; new accounts always go into the system tenant, there is no switch per tenant) can require activation by an administrator, a confirmed address, allowed address patterns and uploaded documents. Password rules are settings too, up to a history of 24 passwords, and every password field lists the rules in force.

[Passkeys](../security/passkeys.md) (WebAuthn) sign in without a password and skip two-step verification; users manage up to 20 on the account page, administrators can remove all of a user's, and `Account.Passkeys.Enabled` turns them off. Single-page apps of other origins sign in as public clients with PKCE (`app.AddSpaClient(...)` in the [app host](../hosting/aspire.md#single-page-apps)) and call the API under the CORS policy of `Coworkee:Cors:Origins` ([CORS](../security/clients.md#cross-origin-calls-cors)).

## Keys and personal data

Scripts and AI clients use personal API keys: `cwk_` plus 64 hex characters, shown once, stored as a SHA-256 hash, valid for up to a year (the dialog offers 7 to 365 days). A key never has more than its user has right now, and its scopes narrow it further; take a role away from the user and the key loses it on the next request.

Modules that store data about a person implement `IPersonalDataContributor`. The *Privacy* tab of the account page then downloads everything as `personal-data.json`, or deletes the account. Above them, *Sites you allowed* lists the sites the user allowed on the sign-in page of the web components, each with *Revoke*; the list updates live, also when a site is allowed in another tab. Each consent is a client value of the user: the key `widgets.consent.` plus a hash of the site's origin, the value the origin itself (`https://shop.example.com`). Revoking deletes the value, and the site asks again at the next sign-in there.

**Status:** version 0.0.1.x, so names in this area can still change between releases; the [changelog](../reference/changelog.md) lists what to adapt.

Reference: [authentication and Keycloak](../security/authentication.md), [permissions](../security/permissions.md), [registration and sign-in rules](../security/registration.md), [clients, sessions and password rules](../security/clients.md), [sign-in pages](../security/sign-in-pages.md), [API keys](../security/api-keys.md), [privacy](../security/privacy.md).
