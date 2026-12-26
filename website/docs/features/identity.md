---
title: "Identity and permissions for ASP.NET Core apps"
description: "Users, roles, groups and permissions down to single resources, an OpenIddict auth server with BFF, Keycloak or any OIDC provider, API keys and data export."
---

# Identity and security

Sign-in runs on its own host, an OpenID Connect server built on OpenIddict. The web host acts as a backend for frontend: it handles the code flow with PKCE, keeps the tokens in a server-side session and hands the browser a cookie. The API checks bearer tokens. The browser never holds an access token.

The tenant, administrator and roles of a new installation are either seeded by the migrations service (the template does that) or entered in a setup wizard on first start (Sharemee does that).

![Role page: name and description edited in place, the permission matrix grouped by module](../assets/screenshots/role-permissions.webp){ .shot loading=lazy }

## Who may do what

Permissions are strings that modules define. They are granted to roles, to groups or to one user, and the role editor shows them as a matrix with a toggle per group. A request declares what it needs with `[RequiresPermission]`, and the dispatcher checks it before the handler runs.

You can also grant a permission on a single resource, one folder for example. It is then inherited down a hierarchy that you describe with `IResourceHierarchy`. Blazor pages hide buttons and menu entries the user can't use, but this is only cosmetic. The server always checks.

Permissions can also come from data. `services.AddComputedPermission(...)` grants one as long as a check of your own is true (the user leads a team, for example), and it counts wherever a role grant does ([computed permissions](../security/permissions.md#computed-permissions)).

`IPermissionChecker.UsersGrantedAsync` and `GET /api/v1/identity/users/granted` list who has a permission through roles, own grants and group grants ([who holds a permission](../security/permissions.md#who-holds-a-permission)). `ISystemDispatcher` runs a request as the system with exactly the permissions you name ([acting as the system](../security/permissions.md#acting-as-the-system)).

Administrators edit everything about a user on one page, from the email address to lockout and two-step verification reset. User managers who are not administrators can only edit users who have no permission that they lack themselves, and never an administrator. They can only hand out permissions they have ([other accounts](../security/permissions.md#other-accounts-and-handing-out-permissions)).

*Sign out everywhere* and *Lock* take effect at once. Tokens contain a hash of the security stamp, which the API compares on every request, and with Redis the other instances are told immediately. Open tabs of the ended sessions are notified over realtime (`SessionRevoked`) and sign out at once. Users change their own password on the account page or with `PUT /api/v1/identity/me/password`. Their other sessions end, the calling one stays ([signing out everywhere](../security/clients.md#signing-out-everywhere-and-locking)).

Every sign-in is a [session](../security/clients.md#sessions). *Administration › Monitoring › Sessions* lists who is signed in where (device, browser, IP address, app, last activity, the number per user), and you can end one session or all sessions of a user there. The user page shows the sessions of that user, and users can end their other sessions on the account page. The browser of an ended session is signed out at once.

The setting *Sessions per user* (default unlimited) and a user's own limit decide how many sessions a user may have. A sign-in beyond the limit ends the oldest sessions or is refused.

## User administration

*Administration › Users* lists the accounts. The menu at the end of a row holds everything you can do with that user. Each entry only shows if you have its permission.

- *Roles…*, *Groups…*, *Permissions…* and *Sessions…* open the matching part of the user's page in a side sheet with a title such as *Roles of Bob*, where you can edit right away.
- *Send password reset*, *Sign out everywhere*, *Lock* or *Unlock*, *Log in as* and *Delete user* act on the account.

The roles column shows the roles; you change them through *Roles…*.

*Import* (with `Identity.Users.Manage`) creates and updates users from a CSV, Excel or JSON file with their groups and roles, by the same rules as *New user*. Passwords are not imported; new users get the invitation mail. See [importing users](../web/import-export.md#users).

![A user import without a mail server: two new users, the hint that they get no invitation and *Undo import*, dark (Code)](../assets/screenshots/import-users-result-dark.webp){ .shot loading=lazy }

In *New user* (with `Identity.Groups.ManageMembers`) you pick the groups in a searchable group picker. The field opens the group tree with a search. The tree loads lazily, so it also works with thousands of groups. The chosen groups are listed below as chips, and closing a chip removes only that group. You can use the same `GroupPickerField` as a component in your app:

```razor
<GroupPickerField Label="Groups" @bind-Value="groupIds" ShowIncludeSubgroups="true" Max="100" />
```

`Value` is an `IEnumerable<Guid>` (declare `groupIds` as that). In the lazy tree the chips show the groups checked in this session. Sub-groups that were included and preset ids without a known name count in the summary and against `Max`, but they get no chip.

With `Nodes` you give the field a fixed set of groups instead of the lazy tree. If more than `Max` groups are chosen, it shows an error (`HasError`) and makes a surrounding `MudForm` (a MudEx edit dialog) invalid, so the form cannot be saved.

The user's page has the status and the account actions on top and tabs below:

- **General**: the profile form, language, picture, the ways to sign in, *Delete user*.
- **Roles**: all roles of the tenant as one checklist, with a count (*3 of 12 assigned*). The user's roles are ticked and on top, the others are below, each part sorted by name. The filter field narrows both parts. Tick a role to assign it, untick it to remove it. Changing roles needs `Identity.Users.Manage`. Without it the checkboxes are disabled, but anyone with `Identity.Roles.View` still sees all roles.
- **Groups**: at the top, under *Member of*, are the groups the user is a direct member of, as chips with their path (*Customer A / Hamburg*). Closing a chip removes the user from that group. Below is the same group tree as on the groups page. It loads level by level and searches on the server, so it works with thousands of groups. The user's memberships are ticked and in bold. Tick a group to add the user, untick it to remove them; each click saves at once. A membership already reaches the sub-groups of a group, so there is no *with sub-groups* switch (with [*A membership includes the sub-groups*](#does-a-membership-reach-the-sub-groups) off, tick each sub-group the user works in). Changing memberships needs `Identity.Groups.ManageMembers`; without it only the chips show.
- **Permissions**: everything the user has through all their roles, and where it comes from: *Role X*, *Role X through group Y*, *Group Y* (a grant to the group), *Granted directly* or *Computed* ([computed permissions](../security/permissions.md#computed-permissions)). If one permission is implied by another, the source of that other one is shown. With `Identity.Permissions.Manage` there is a checkbox per permission that grants it to the user directly. *Held only* switches between the permissions the user has and all permissions. In this tab you can only change direct grants; what comes from a role or group is changed on that role or group. Like the other tabs it has the filter at the top and says *Read only* if you may not change it.
- **Sessions**: the user's sessions, live, with their session limit (`Identity.Sessions.View`).
- **Files** (with `Coworkee.Files`, `Files.View`): the files the user uploaded, with name, size and date. Registration documents are listed separately under *Registration documents* (you need `Files.Registrations.View` to see them, see [registration](../security/registration.md)), the rest under *Other files*. A click opens the preview in a side sheet, and the button at the end downloads the file. The list reloads live when files change.

Modules and apps can add their own tabs after these. Each one only shows to users with its permission. The component gets the user's id:

```csharp
builder.Services.AddUserDetailTab<UserDocuments>("Documents", DocumentPermissions.Documents.ManageAll, Icons.Material.Outlined.Description, order: 200);
// UserDocuments has [Parameter] public Guid UserId { get; set; }
```

Added tabs are sorted by `order`; the library's *Files* tab has 100.

Every tick and every removal is saved at once. The change shows before the server answers. The saves run one after another in the background and the page stays usable, so you can tick ten groups in a row. In the Groups tab the chips follow the clicks at once, and a change by another administrator appears as a chip and a tick. If the server refuses a save, only that one change is taken back, and the snackbar says why.

Each click sends one change, not the whole list: `POST`/`DELETE /api/v1/identity/users/{id}/roles/{roleId}`, `POST /api/v1/identity/groups/{id}/members/add` and `remove`, `POST`/`DELETE /api/v1/identity/permissions/grants/User/{id}/{name}`. Two administrators who edit the same user therefore never undo each other's changes, and the open tabs reload when anyone changes roles, groups or grants (`RealtimeTopics.TenantPermissions`).

`GET /api/v1/identity/users/{id}/permissions/sources` returns the permissions with their sources (`UserPermissionsDto`, `Identity.Users.View`). `ICoworkeeApi` has `AddUserRoleAsync`, `RemoveUserRoleAsync`, `AddGrantAsync`, `RemoveGrantAsync` and `GetUserPermissionsAsync`.

The tabs are separate components in `Coworkee.Client.Blazor.Components.Users`. They only need the user's id, so you can use them anywhere in your app, on a page or in a dialog:

```razor
<UserRolesTab UserId="userId" />
<UserGroupsTab UserId="userId" />
<UserPermissionsTab UserId="userId" />
```

```csharp
await dialogs.ShowComponentInDialogAsync<UserGroupsTab>("Groups", string.Empty, t => t.UserId = userId, await EditDialogExtensions.SideSheetAsync());
```

## Log in as another user

With *Log in as*, support staff see what a user sees without knowing the password. The action is on the users list and on the user's page and needs `Identity.Users.Impersonate` ("Sign in as other users", implies `Users.View`, not part of `Users.Manage`). These rules apply:

- The target is another active, unlocked user of the same tenant. Nobody can impersonate a user while already impersonating someone.
- The target has **no permission the caller lacks**. What counts are the effective permissions of all roles on both sides, whatever role either has picked as active role. A permission on a single resource (`ResourcePermission`) counts unless the caller has it globally or on the same resource.
- Every group the target is a direct member of must be one of the caller's groups or below one of them (also when memberships do not [reach the sub-groups' data](#does-a-membership-reach-the-sub-groups)). `Identity.Groups.ScopeAll` lifts this rule.

A support user of one customer group therefore cannot sign in as a user of another. A member of a parent group can sign in as members of its sub-groups. The API checks the rules when it issues the ticket (`POST /api/v1/identity/users/{id}/impersonation`, `ICoworkeeApi.StartImpersonationAsync`). The auth server checks them again when it redeems the ticket and on every authorization and token refresh of the impersonation.

The ticket is valid for one minute and only for the signed-in user who asked for it. It is part of the query string (`/bff/impersonate?ticket=...` to the auth server page `/Account/Impersonate`), so it can end up in request logs and the browser history. Outside the impersonator's own sign-in it is worthless, and after a minute anyway. The auth server signs the browser in as the target and comes back through `/bff/login`, so the app session switches too.

From then on every token has the target as `sub` plus `impersonator` (user id) and `impersonator_name`. The access token also has `impersonator_stamp` (a hash of the impersonator's security stamp) and `impersonation_started`. `ICurrentUser.ImpersonatorId` reads the impersonator on the API, and the audit log records them next to the user (`AuditEntry.ImpersonatorId`, "impersonated by" on the audit page, `GET /api/v1/audit?impersonatorId=...`). The id is also passed on to background jobs, outbox messages, integration events and Elsa workflows started by the user (`JobEnvelope`, `OutboxMessage`, `IntegrationMessage`, `ImpersonatedUser(userId, tenantId, impersonatorId)`), so their changes name the impersonator too.

The app bar shows who signed in as the user. *Back to my account* in the user menu (`/bff/stop-impersonation` to `/Account/StopImpersonation`) revokes the refresh tokens of the impersonation and signs the impersonator in again, persistently if their own sign-in was persistent. Start and stop are logged.

The impersonation ends at the next authorization or token refresh, with its tokens revoked and the browser signed out, when:

- the impersonator signs out everywhere, gets a new password, is locked or deactivated (their security stamp no longer matches `impersonator_stamp`); *Back to my account* then signs the browser out instead of in;
- the rules no longer hold: the impersonator lost `Identity.Users.Impersonate`, the target got a permission, group or resource grant the impersonator lacks, or was locked;
- it lasts longer than `Coworkee:Auth:MaxImpersonationDuration` (`AuthServerOptions.MaxImpersonationDuration`, 8 hours by default).

Checking the rules on every authorization and refresh costs a few queries per refresh of an impersonating session. Other sessions are not affected.

When the auth server ends an impersonation (*Back to my account*, expiry, a rule that no longer holds, signing out there), it writes `ImpersonationEnded(TargetId, ImpersonatorId, SessionId)` to the outbox. The host that processes the outbox (the api) then sends `ImpersonationEnded` with an `ImpersonationEndedPayload` on the topic of the impersonating sign-in, `session:{sid}` (`RealtimeTopics.Session`). The other tabs and apps of that sign-in are told at once instead of at their next token refresh.

Only a connection whose token has that `sid` may follow the topic, so the target's own sessions do not learn about the impersonation or who did it. Tokens and the ID token contain the `sid`, and the BFF passes it on (`BffUserDto.SessionId`). `SessionGuard` in the Blazor layout follows its session topic during an impersonation and signs in again (`/bff/login`). A single-page app follows the `session:{sid}` of its own access token the same way.

An impersonation only works in clients with `AllowImpersonation` (`Coworkee:Auth:Clients:<n>:AllowImpersonation`, default off), also on refresh. The others, such as Grafana, Kibana or AirWorks, answer `access_denied`. In the app host, `AddWeb` turns it on for the web client. An impersonator cannot give consent for the user. If a client needs explicit consent and the user has not given it, the client answers `consent_required`, and the consent page answers 403.

Some things are not possible during an impersonation:

- The account pages of the auth server (password, two-step verification, passkeys, applications, the forced password change and the consent page) answer 403.
- Signing out at the auth server (`/Account/Logout`, end session) revokes the impersonation's tokens.
- Requests marked `[NotWhileImpersonating]` are refused (`auth.impersonating`): changing one's own e-mail address or password, creating API keys, exporting personal data, deleting the account, choosing the active role, and creating or changing webhooks and report subscriptions. The check also applies in jobs and handlers that act for the user. Mark your own requests of that kind the same way.

Access tokens issued during the impersonation stay valid until they expire (`AccessTokenLifetime`, 15 minutes by default). They can therefore outlive *Back to my account* by at most that time, but the BFF no longer holds them. Impersonation stays within one tenant. Resource restrictions (`IResourceRestriction`) that take access away from the impersonator are not compared: while signed in as the user, the impersonator sees what the user sees. Work dispatched with `ISystemDispatcher` runs as the system and does not name the impersonator.

## Group tree and scope

Groups form a tree per tenant, so they can stand for organisation units: customers, subsidiaries, branches. A group has an optional parent and a `Code`, a path of 5-digit segments (`00001.00003`) that only the handlers maintain. You can create a group under a parent, move it (`PUT /api/v1/identity/groups/{id}/parent`, the subtree moves along) or delete it, which removes its sub-groups too. Names are unique among siblings, and the depth is limited to 16. Groups of an existing app become roots; the migrations host gives them their codes on the next run.

Users can be members of any number of groups. **Units grant nothing by themselves**: a group only decides what a user sees. Groups can still have roles as before (Roles tab), but sub-groups do not inherit the role of their parent.

With `Identity.Groups.ManageMembers` (implied by `Identity.Groups.Manage`) you add and remove members or move all of them to another group at once. *Add member* on the Members tab opens the [user selection](../fundamentals/event-targets.md#choosing-users-in-blazor) without *Everyone matching the filter*. It offers only users who are not members yet. You can select several (search, facets, *Add a user*), and *Add (n)* adds them with one call (`POST /api/v1/identity/groups/{id}/members/add`, `ICoworkeeApi.AddGroupMembersAsync`).

`Identity.Groups.ScopeAll` ("Work in any group") makes every group of the tenant accessible, for operators who belong to no unit. Administrators with all permissions have it. The tree endpoints (`/groups/children`, `/groups/tree`) accept `Groups.View` or `ScopeAll`.

If your units are customers, `Coworkee:Identity:GroupScopedAdministration` limits administrators without `ScopeAll` to their groups, the sub-groups and their members. The users and groups pages, the group tree (it starts at the top groups of their reach), the *New user* dialog (the new user joins one of their groups), OData, search and the AI tools only show those. Users who also belong to another unit can only be changed by someone who reaches all their groups. See [group-scoped administration](../security/permissions.md#group-scoped-administration).

With [data filters](data-filters.md) you can narrow further which rows the members of a group see. They are set per group and role, and users never see them.

On the groups page the tree loads lazily, with a search, counts, and tabs for General, Members and Roles. `?group={id}` links directly to a group. Apps can add their own tabs:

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

The setting `Groups.MembershipIncludesSubgroups` (*A membership includes the sub-groups*, group *Groups*, scopes `Global` and `Tenant`, defined by the account module) decides whether a member of a group also works in its sub-groups. It is on by default: a member of P reaches P's whole subtree.

When it is off, `AccessibleAsync` returns the memberships alone. A member of P and of its child C works in exactly P and C, never in P's other children, and with nothing selected sees only the rows of P and C. Everything built on `AccessibleAsync`, `SelectedAsync` and `ActiveAsync` follows: the picker and *All my groups*, the group part of data filters, cached queries, client copies, reports (visibility and the groups a report may be shared with), exports and `GET /groups/{id}/subtree`. If a stored selection contains a group that is now out of reach, that group is ignored. `ScopeAll` still reaches every group.

The setting changes data access, not administration. With it off, a group manager or owner of P still administers P's sub-groups and their members ([group-scoped administration](../security/permissions.md#group-scoped-administration), data filters of the sub-groups), impersonation still reaches members of sub-groups, an event target `Group(P)` still notifies the members of P's sub-groups, and P's data filters still apply to C.

An app sets its own default in configuration, `Coworkee:Settings:Defaults:Groups.MembershipIncludesSubgroups`; administrators can still change it on the settings page (System tab, and per tenant on the Tenant tab):

```json title="appsettings.json of the API host"
{ "Coworkee": { "Settings": { "Defaults": { "Groups.MembershipIncludesSubgroups": "false" } } } }
```

```csharp title="Program.cs of the API host, before builder.Build()"
builder.Configuration["Coworkee:Settings:Defaults:Groups.MembershipIncludesSubgroups"] = "false";
```

A change reaches everyone at once. The account module publishes the permission topic (`global:permissions` for the system value, `tenant:permissions` for a tenant's), and `GroupScopeState` then reloads the user's groups. It also publishes the data-filters signal, which makes open tables, reports and client copies reload. Server caches use the active groups themselves as part of the key, so they never return the old scope.

Without the account module the setting does not exist and memberships reach their sub-groups. To decide otherwise, register your own `ISubgroupMembershipSwitch` (`Coworkee.Identity.Groups`).

The server stores the selection in the app bar's picker per user (`cw.GroupSelections`). If nothing is selected, users see everything they may reach. If some groups are selected, they see exactly those; a parent does not include its sub-groups unless they are selected too. The picker's *Include sub-groups* switch (default on, remembered per user in the browser) selects or clears the whole subtree with one click. `GET /api/v1/identity/groups/{id}/subtree` (`ICoworkeeApi.GetGroupSubtreeIdsAsync`) returns the descendant ids within the caller's access.

*Select all* without a search goes back to the empty selection (every accessible group). With a search it adds the matches and, with the switch on, their sub-groups. The lazily loaded tree of `Identity.Groups.ScopeAll` is an exception: there it adds the matches only.

**New groups.** A new group is added to the stored selection of users who have its parent and all the parent's other children selected (a fully selected subtree). It is not added for users who picked a parent with children alone. A selected group without sub-groups counts as a whole subtree, so its first sub-group is added. This only happens when a group is created: moving a group below a selected one does not add it, and groups created by the group import are left out.

**Older selections.** Selections and export schedule groups that were stored before are converted once by the seed (`GroupSelection.Exact`, `ExportSchedule.GroupsExact`). It adds their sub-groups, so users keep their data. A user who lost access to a stored parent but still reaches one of its children sees that child's subtree afterwards instead of every accessible group, and has to pick groups again once.

**What the selection applies to.** A selection never widens access, and an outdated one (the user lost the membership) is ignored. It applies to interactive sign-ins only; personal API keys, MCP, service clients and background jobs see `AccessibleAsync`. Without a user every list is empty. Exceptions (a "view all" permission) are up to the app. If several selections of one user arrive at the same time (a browser sending its first one twice), they are saved one after the other. Both succeed and the later one stays, never a mix of both.

In your app you limit the rows with a filter that you write once against `ActiveAsync`:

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

The selection decides what **lists** show, not what a user may open. The library narrows collections, `$count`, facets, search, export, `QueryData`, client entities and reports by the selection.

By-key reads, the guards of attachments and social features (`VisibleIdsAsync`, so tag link counts too), history, import matching, workflow visibility and webhooks are not narrowed, so a link to a record of another unit still opens. If your own code is about access and not about listing, wrap it in `using (GroupScope.Unnarrowed())`.

Exports started in the UI remember the selection at the time of the request, and the job runs under `GroupScope.Selection(ids)`. If every remembered group is outdated by then, the file contains everything accessible. The browser copies of client entities follow the selection (`IClientEntityPartitionPart`), so changing it syncs them again.

You place `<GroupScopePicker />` in your app bar yourself; the template layout does not include it. It hides itself for users without accessible groups.

The picker has no Apply or Cancel button. The checks are a draft, and the selection is saved once, when the list closes (a click outside or on the button again). The button shows that it is saving. "Select all" checks every group the list shows (with a search: the matches, not their ancestors) and keeps the checks made before. "Deselect all" clears them, which means "All my groups" (an empty selection narrows nothing). With `ScopeAll`, "Select all" may check thousands of groups; `SelectGroups` takes them in one request. The search stays in view while the list scrolls.

Data tables reload when the selection changes (`GroupScopeState`). They also reload live when the groups the user may pick change, because an administrator adds or removes a membership or moves or deletes a group. `GroupScopeState` follows the tenant's permission topic (`RealtimeTopics.TenantPermissions`) and reloads the user's groups once for changes that arrive together. Only if the groups or the stored selection have changed does it drop the client copies of the old scope and raise `Changed`. A removed group disappears from the picker and its rows from tables and copies. For your own client-side caches, implement `IClientDataCache`.

The group tree (on the groups page, in the picker and in the group picker dialog) is one virtualized list of rows (`MudVirtualize`, a fixed row height of `GroupTree.RowHeight` pixels, indented by depth). All top groups load in one call, children when a node opens, and only the rows in view are rendered. So even thousands of top groups (an import) scroll without paging and without "Show more". A search lists its matches with their ancestors in the same list.

A click on a row selects it (in the picker it checks the row). Enter does the same, and the arrow keys open and close a node. A deep link scrolls the chosen group into view. A progress bar shows while the tree or the chosen group loads. `ListStyle` (e.g. `max-height:60vh;overflow:auto`) gives the tree a scroll area below the search field, which stays in view.

The groups page has Import and Export buttons. The import (`Groups.Manage`) takes `Name`, `Description` and `ParentPath` ("Customer A/Hamburg") and is an upsert by path: if there is a group of that name at that path, its description is updated, otherwise the group is created.

- Missing parents are not created implicitly, but an earlier row of the same file may create them. A row with an unknown parent is an error.
- A group with a `/` in its name cannot be addressed by path. Empty path segments are ignored.
- A blank description does not clear an existing one.
- A dry run cannot flag unknown paths (a real run does).

The export writes `Name`, `Description` and `ParentPath` (a computed property of the `Groups` set) in tree order, so you can import an export again, for example into another tenant.

The Users OData set exposes `Groups` (the user's memberships) for filters such as `Groups/any(m: m/GroupId eq {id})`. The `Groups` set contains `Roles` but no member list, since a group can have thousands of members. Count or list them on `Users` with that filter.

### Owners, default group and default role

**Owners** ("account owners") are members marked on the Members tab (star, `Identity.Groups.ManageMembers`) or with `PUT /api/v1/identity/groups/{id}/owners` (`ICoworkeeApi.SetGroupOwnersAsync`). The list replaces the owners; owners who are not members join the group, and leaving the group ends the ownership. An owner who is moved to another group is not an owner there. `GroupDto.OwnerIds` lists them, OData finds them with `Users?$filter=Groups/any(m: m/GroupId eq {id} and m/IsOwner)`, and server code calls `IGroupScope.OwnersAsync(groupId)`, for example for notification recipients:

```csharp
await notifier.NotifyAsync(await scope.OwnersAsync(groupId, ct), "booking.created", "New booking", text, link, ct);
```

The **default group** is the group new users join. Each tenant can have one. You set it with the switch *Default group for new users* on the General tab (`Identity.Groups.Manage`), with `PUT /api/v1/identity/groups/default` and `{ "groupId": ... }` (null clears it) or with `ICoworkeeApi.SetDefaultGroupAsync`. Every signed-in user can read its id (`GET /api/v1/identity/groups/default`, `ICoworkeeApi.GetDefaultGroupIdAsync`, `IGroupScope.DefaultGroupIdAsync`).

A filtered unique index on `cw.Groups` makes sure there is only one. If two changes arrive at the same time, one may get 409 `identity.default_group_conflict`; inside a transaction of the caller the database error is thrown instead. The seed creates the default group by name:

```csharp
services.AddCoworkeeIdentitySeed(seed =>
{
    seed.DefaultGroup = "Default Organization Unit";
    seed.Roles.Add(new SeedRole("Customer", "Every new user", [ShipmentPermissions.Shipments.View]) { IsDefault = true });
});
```

Every new user gets the **default roles** (`Role.IsDefault`, *Given to new users* on the role page, `RoleRequest.IsDefault`; null keeps the value). System roles cannot be default. To turn the flag on (or *Offered in the registration*), you need `Identity.Users.Manage` and every permission of the role; otherwise the request fails with 403 (`identity.role_offer_more_permissions`). A role that already has the flag can be renamed with `Roles.Manage` alone.

The same rule covers everything else that new users get:

- making a group the default (its roles and its own grants)
- adding roles to the default group
- adding grants to a default role, a role offered in the registration, a role of the default group or the default group itself

The caller needs `Identity.Users.Manage` and must have the permissions that are handed out. So with `Groups.Manage` or `Permissions.Manage` alone, nobody can pass on more than they have. Adding or removing roles and grants anywhere else needs the permissions involved as well ([handing out permissions](../security/permissions.md#other-accounts-and-handing-out-permissions)); assigning a default role or the default group to an existing user does not.

Both apply to **every way a user is created**: *Create user*, self registration, the completion step of an external sign-up, the first single sign-on, the seed and its development sync, a new tenant's first admin, and app code that creates users through `UserManager` or `CreateUser` (an import, for example). Global default roles apply in every tenant, tenant roles in their own. A new user joins the default group only when it joins no other group in the same save. Existing users are not changed when a role or group becomes default.

The default group is an **ordinary group** for `IGroupScope`: it is part of its members' memberships, accessible groups and active groups. The library does not hide anything in it. If records booked in the default group should only be visible to their creator, add that to your app's filter:

```csharp
var ids = (await scope.ActiveAsync(ct)).ToList();
var standard = await scope.DefaultGroupIdAsync(ct);
return query.Where(s => EF.Parameter(ids).Contains(s.GroupId) && (s.GroupId != standard || s.CreatedBy == user.UserId));
```

!!! warning "Realtime and units as customers"
    `[Realtime]` still broadcasts `type:X` to everyone with the view permission. If your units are customers in one tenant, clients of other units see the ids and changed property names of records they may not open (and reload). Topics per group do not exist yet.

Workflow approvers, mail to a group, resource permissions, group roles and owners use **direct** membership, not the tree.

## Keycloak and other providers

Users can sign in through any OpenID Connect provider. Each one has a section under `Coworkee:Auth:External:Providers`. An external login is only linked to an existing account when the provider marks the email as verified (or is configured with `TrustEmail`). In development, `options.UseKeycloak()` in the Aspire app host starts Keycloak with a realm that has the same users and passwords as the app.

People can sign in with a password, with [sign-in providers](../security/sign-in-providers.md) (Google, Microsoft, Entra ID, Apple, GitHub and more, also added by administrators at runtime) or with both. You choose this with the setting `Auth.SignInMethods`, which can be changed at runtime.

Self registration is off unless `Account.AllowRegistration` is set. New accounts always go into the system tenant; there is no switch per tenant. Registration can require activation by an administrator, a confirmed address, allowed address patterns and uploaded documents. Password rules are settings too, up to a history of 24 passwords, and every password field lists the rules in force.

With [passkeys](../security/passkeys.md) (WebAuthn), users sign in without a password and skip two-step verification. They can manage up to 20 on the account page, and administrators can remove all passkeys of a user. `Account.Passkeys.Enabled` turns passkeys on or off.

Single-page apps of other origins sign in as public clients with PKCE (`app.AddSpaClient(...)` in the [app host](../hosting/aspire.md#single-page-apps)) and call the API under the CORS policy of `Coworkee:Cors:Origins` ([CORS](../security/clients.md#cross-origin-calls-cors)).

## Keys and personal data

Scripts and AI clients use personal API keys: `cwk_` plus 64 hex characters, shown once, stored as a SHA-256 hash, valid for up to a year (the dialog offers 7 to 365 days). A key never has more permissions than its user has right now, and its scopes narrow it further. If you take a role away from the user, the key loses it on the next request.

Modules that store data about a person implement `IPersonalDataContributor`. In the *Privacy* tab of the account page, users can then download everything as `personal-data.json` or delete the account.

Above that, *Sites you allowed* lists the sites the user has allowed on the sign-in page of the web components, each with *Revoke*. The list updates live, also when a site is allowed in another tab. Each consent is stored as a client value of the user: the key is `widgets.consent.` plus a hash of the site's origin, the value is the origin itself (`https://shop.example.com`). Revoking deletes the value, and the site asks again at the next sign-in there.

**Status:** version 0.1.x, so names in this area can still change between releases; the [changelog](../reference/changelog.md) lists what to adapt.

Reference: [authentication and Keycloak](../security/authentication.md), [permissions](../security/permissions.md), [registration and sign-in rules](../security/registration.md), [clients, sessions and password rules](../security/clients.md), [sign-in pages](../security/sign-in-pages.md), [API keys](../security/api-keys.md), [privacy](../security/privacy.md).
