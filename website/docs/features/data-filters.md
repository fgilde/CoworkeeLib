---
title: "Layered data filters for ASP.NET Core and Blazor apps"
description: "Administrators define filters per entity set on four layers (system, tenant, group, role) that users never see: how they combine, details and linked sets, realtime and the admin UI."
---

# Layered data filters

Administrators define filters per entity set that are always applied and that users never see. There are four layers: **System**, **Tenant**, **Group** and **Role**. A user's own filters, facets and counts only work on the rows that are left. Nothing tells users that rows were removed, because counts, facets, search and paging are computed on the filtered rows.

The filters apply wherever the library decides which rows a user may see: OData lists and `$count`, `$expand` targets, client entities (local copies, snapshots and deltas), global search, dynamic reports and exports. If no filter is configured for a set, no extra `Where` is added. To find that out, the server looks up the tenant's filters in the cache (or in the database, when the cache is cold and inside a transaction).

## The four layers

| Layer | Applies to | Written with |
|---|---|---|
| System | every tenant | `DataFilters.ManageSystem` (system tenant only) |
| Tenant | the own tenant | `DataFilters.ManageTenant` |
| Group | members of a group (and its sub-groups) | `DataFilters.ManageGroups` |
| Role | users acting in a role | `DataFilters.ManageRoles` |

`DataFilters.Bypass` ("see every row") switches off the Tenant, Group and Role layers for its holder, and also the System layer if the holder belongs to the system tenant. The built-in Admin role has every defined permission, so the administrators of every tenant have Bypass. They see their tenant's data without the tenant's own filters, but System filters still apply to them. Only the administrators of the system tenant see the unfiltered data.

Filters are stored as the `QueryGroup` of the [`QueryBuilder`](data.md) and translated to `$filter` on the server. When a filter is saved, it is validated against the model of the set. It is refused if it uses a property that the administrator who saves it may not read (`HideUnless`).

## How the layers combine

System, Tenant and the user's active roles combine with **AND**. If the active role switch is on and the user has chosen a role, that is the only active role. Otherwise all roles of the user are active (direct and through groups), exactly as the permission checker sees them.

The group layer only **narrows the rows that come through a group**. For a set with an `IGroupRowSource<T>` (see below) a row is visible when

```text
NOT rowsOf(active groups)
OR rowsOf(unfiltered groups)
OR (rowsOf(Gi) AND fi ...)
```

In words:

- Rows that do not reach the user through any of their active groups are left to the app's own scope.
- Rows that come through a group without filters are visible.
- Rows that come through a group with filters must pass that group's filter. One group's filter never removes the rows of another group.

Filters are inherited downwards. Rows that come through a group must pass the filters of the group **and** of all its ancestors (AND), so a child group never shows more than its parent allows.

The group layer is skipped for users with `Identity.Groups.ScopeAll`, for users who see everything according to the app's row source, and for users without groups. Sets without an `IGroupRowSource<T>` use the rule "visible when the effective filter of at least one of the user's groups lets the row through". So if one of the groups has no filter, every row is visible.

**Example.** A system filter on `ShipmentSummary` keeps the states Complete, Delivered and InProcess. The group *Customer A* additionally keeps only shipments from Hamburg or Bremen. The role *Dispatcher* keeps only Complete. A member of Customer A who acts in that role sees completed shipments of Customer A from Hamburg or Bremen, and can filter these further as before. A colleague in another group does not lose any row because of the filter of Customer A.

## Administrators: apply the filters anyway

Sometimes the data filters of a set narrow other users' rows but not your own, because you have `DataFilters.Bypass` or `Identity.Groups.ScopeAll`, or because the set's `IGroupRowSource` says that you see everything. Every `CoworkeeDataTable` over the set then shows the hint *Data filters do not apply to you (administrator).* with the switch *Apply them anyway*. The hint appears and disappears live when a filter changes.

The switch holds for the session (`DataFilterSwitch`, a client singleton), and every open table follows it. While it is on, every request to the app's own API (not to other origins) has the header `X-Coworkee-Apply-Data-Filters: 1`, and the server applies the filters to you as to anyone else. This covers OData lists, counts and facets, dynamic sets, and exports from the table (an export that turns into a job keeps the switch). A download without headers uses `?applyDataFilters=1`. Local copies are not used while the switch is on, and their sync never sends the header.

The switch only ever adds filters. For users to whom the filters apply anyway, it changes nothing.

![A filtered set for an administrator: the hint above the table, the switch on and the rows the filter lets through](../assets/screenshots/data-filters-apply-anyway-light.webp){ .shot loading=lazy }

`GET /api/v1/data-filters/exemption?entitySet=Gadgets` answers `{ "exempt": true }` when the filters of the set would narrow the user's rows but do not apply to that user (false for a set the user may not read). On the server `DataFilterScope.Apply()` does the same for code (`DataFilterScope.IsApplied(services)` says whether it is on), and `DataFilterResolver.IsExemptAsync(set)` answers the question.

## Details and key reads

Every filter has an **Applies to details too** switch, which is on by default. When it is on, a link or key access to a filtered-out record answers "not found". When it is off, the list hides the record but key access still returns it.

Code that reads a single record by key runs inside `DataFilterScope.ByKey()`. The OData pipeline does this for key requests and `IODataQueries.GetByKeyAsync` for key reads in process. Whatever a record expands is still a list and stays filtered.

```csharp
using (DataFilterScope.ByKey())
{
    var shipment = await visible.FirstOrDefaultAsync(s => s.Id == id, ct);
}
```

## Linked sets

Two sets can hold the same data with different properties (`Shipment` and `ShipmentSummary`). On the admin page you link such sets by their shared key: *(set, property) → target set*. You then write the filter once, on the set that has the properties. A linked set is narrowed by key: a `Shipment` row is visible only when the `ShipmentSummary` row with that key passes the target's filters (and its own link, so chains work).

Both sets must be in the same `DbContext`, the property must have the type of the target's key, and a chain of links must not lead back to a set that is already in it. Otherwise the link cannot be saved. If the target, property or key of a link no longer exists, the linked set shows no rows.

## Invalid filters show no rows

A stored filter that no longer translates (a property was renamed or removed) means "no rows" for its layer and set. The admin page shows it as invalid and gives the reason. Users get no error, and no rows are let through by mistake.

## Which rows come through a group: `IGroupRowSource<T>`

The library cannot know how an app relates rows to groups, so an app registers one source per set that is reached through groups:

```csharp
[RegisterAs(typeof(IGroupRowSource<Shipment>))]
internal sealed class ShipmentRowsOfGroups(IOrgCodes codes, IPermissionChecker permissions) : IGroupRowSource<Shipment>
{
    public async Task<Expression<Func<Shipment, bool>>> RowsOfAsync(IReadOnlyCollection<Guid> groupIds, CancellationToken ct)
    {
        var org = await codes.OfGroupsAsync(groupIds, ct);
        return s => org.Contains(s.OrganisationCode);
    }

    public Task<bool> SeesAllAsync(CancellationToken ct) => permissions.IsGrantedAsync("Shipments.ViewAll", ct);
}
```

`IOrgCodes` and `OfGroupsAsync` stand for the app's own service that maps groups to the codes in its rows. `RowsOfAsync` returns a predicate that EF Core translates, for the rows of exactly these groups. It does not include their sub-groups; the layer handles the sub-groups the user reaches with their own filters. A set without a source uses the "any group's filter" rule.

Pay attention to rows whose group link is null. For users the group layer applies to, and on sets with group filters, the group part negates the "reached through a group" predicate (`NOT rowsOf(active groups)`). With EF's default null semantics, a row with a null group link counts as "not through a group" and is left to the app's own scope. With `UseRelationalNulls(true)`, `NOT(NULL)` stays NULL, so such rows are not shown.

## Role filters need `GetRoleIdsAsync`

Role filters apply to the user's active roles, read through `IPermissionChecker.GetRoleIdsAsync`. A custom permission checker that does not implement it returns no roles, so **role filters do not apply** for its users. Implement it when you replace the checker.

## Preview

The editor shows how many rows a draft filter lets through before it is saved. `POST /api/v1/data-filters/preview` takes the same fields as saving a filter, but stores nothing:

```http
POST /api/v1/data-filters/preview
{ "entitySet": "Orders", "layer": "Tenant", "layerKey": null, "query": "{...}" }

200 { "passing": 4, "total": 10, "timedOut": false }
```

`total` counts the rows that you, the editor, can see. The app's own row filters apply, and so does every data filter that binds you, except the one you are editing (its stored version; a new draft has none). It counts across all your groups, whatever the group selection says. If you have **See all rows**, it counts every row in the system tenant, and elsewhere the rows that the System filters leave. `passing` counts how many of these rows also pass the draft.

The preview therefore only counts what you can see. A tenant administrator bound by System filters, or a group or role manager, never learns how many rows the other layers hide. The request needs the permission of its layer, the read permission of the set and the same property checks as a save (400 for unknown or protected properties).

Counting stops after `CoworkeeODataOptions.DataFilterPreviewTimeout` (default 5 seconds) and answers `{ "passing": null, "total": null, "timedOut": true }`. In code, `DataFilterScope.Off()` switches the data filters off for the current flow; the app's own row filters still apply.

## Overview

`GET /api/v1/data-filters/overview` returns for each entity set how many filters the administrator's layer has and whether the set is linked:

```http
GET /api/v1/data-filters/overview

200 { "layer": "Tenant", "tenantName": "Acme", "sets": [ { "entitySet": "Orders", "layerFilters": 1, "linked": false } ] }
```

The layer is `System` in the system tenant (needs `DataFilters.ManageSystem`) and `Tenant` elsewhere (needs `DataFilters.ManageTenant`). Links are only included in the system tenant.

## Realtime

Every change to a filter reloads open tables and resynchronises local copies.

The partition of a client copy includes a fingerprint of all filters that matter for the user: those of the tenant and the System ones (ids and versions, links included), the active roles that have a role filter and, when there are group filters, the active groups. So when a filter changes, or the user switches to another role or group, the copy is dropped and the visible rows are fetched again. Without filters nothing is added to the partition.

Changes are published as signals without a payload (no entity name, id or filter content) and without an actor. Entities implement `IHasRealtimeSignals` to name the topics, and the event type is `RealtimeEventTypes.Signal`. Tenant, group and role filters signal on `tenant:data-filters` (their own tenant only), System filters and links on `global:data-filters`. "Signal" is a reserved event name, so an app must not use it for its own events.

Filters, memberships and roles take effect for signed-in users without a reload. These changes also signal `tenant:data-filters`, once per save, through `IRealtimeTopicMapper.SignalsFor`: assigning a role, adding or removing a group member, changing the roles of a group, moving a group and switching the active role. Open tables, reports and local copies follow. A local copy whose partition has changed is dropped, and the tables that show it load again.

## Admin UI

- **Data types** lists every entity set with its client entity settings. You can search by set or type name, and two chips keep only sets with a local copy or only sets with data filters. Each row ends with the same actions: a pencil (local copy), reset, and a filter icon that opens the row's filters below it. When the set is filtered, the filter icon is colored and has a badge (filters of your layer plus the link), so you see at a glance which sets are filtered. The panel is titled "Filter for all tenants" in the system tenant (the System layer and the link editor) and "Filter for tenant Acme" in every other tenant (that tenant's layer only). You edit group and role filters on the group and role pages. The counts follow changes live.
- The **Data filters** tab on the group page and the role page edits the filters of that group or role.
- The filter editor is the `QueryBuilder`. You can drag rules and groups into other groups or positions (or use the node menu: up, down, into a group, out of a group), switch a group between AND and OR, wrap ticked conditions into a new group and unwrap a group. Unwrap is offered only when the meaning stays the same: the group's logic equals its parent's, or it has at most one child, and it is not negated.
- For a key field you pick rows instead of typing Guids. That applies to a foreign key (`BrandId` next to the navigation `Brand`), the key of a navigation's target (`Brand.Id`), the set's own key and the property of a [link](#linked-sets). The picker searches the rows of the set the field points to by their text (`Name`, else `DisplayName`, `Title`, `Code`, ... or the first text property) and shows them by name, including keys that were saved earlier without a name. You can also paste a key, even if you may not read that set. The rows come from your own query of that set. In the *System* layer, which applies to every tenant, the picker therefore only offers rows of your own tenant; you paste keys of other tenants, and they are shown as keys. `GET /api/v1/data-filters/fields/{set}` names that set per field (`reference`: entity set, key, text properties).
- Fields are the set's properties and those of its single-valued navigations (`Brand.Name`). A filter saved through the API or the assistant may also contain a path with slashes (`Brand/Name`) or through more navigations (`Parent/Brand/Name`), as in an OData `$filter`. It is stored with dots, in the model's spelling. The editor offers a deeper path with the value input of its type (a number, a date, the members of an enum, the row picker of a key), as `GET /api/v1/data-filters/fields/{set}?path=Parent.Brand.Id` lists it. A path that no longer exists in the model is shown as written. A path through a collection or to an unknown property is refused (400).
- A line under the editor's title says whom the filter does not bind: holders of **See all rows** (the tenant's admins; for System filters, those of the system tenant). Under the builder there is a live preview, for example "4 of 1,200 rows you can see pass this filter". It is computed through the preview endpoint, only while someone edits, 400 ms after the last change. A list of filters that opens, or reloads after a change elsewhere, counts nothing. If the count timed out, the line says "Preview not available: counting took too long."; while the draft is invalid, there is no line.

Reading and writing needs the permission of the layer; the page and the navigation entry are visible to anyone with one of the `DataFilters.Manage*` permissions.

![Data types narrowed to sets with data filters, the filter of Products for all tenants opened below its row](../assets/screenshots/data-filters-light.webp){ .shot loading=lazy }

Here *Data types* is narrowed with the chip *With data filters only*. The filter of *Products* for all tenants is open below its row, with the rule as text under the builder.

## Group and role filters

The group tree and the roles table show which groups and roles have data filters, so you do not have to open them one by one. A group or role with filters has a colored filter icon with a badge (the number of filters). The others show nothing, which keeps a tree of thousands of groups readable.

The icon opens the **Data filters** tab of the group or role (the link `?group={id}&tab=data-filters` on the groups page, `/cw/admin/roles/{id}?tab=data-filters` on the role page). The chip **With data filters only** above the tree lists just the filtered groups, as a flat list with their path ("Customer A / Hamburg"). Above the roles table it narrows the table to the filtered roles. Icon and chip need `DataFilters.ManageGroups` or `DataFilters.ManageRoles`.

The page loads the filters once (`GetDataFiltersAsync(layer: Group)` or `Role`, counted by `LayerKey`), not once per node. It reloads them when the realtime topic `DataFilterTopics.TenantChanged` fires, and open tree nodes stay open.

![The group tree with filter badges on Europe and Germany and the Data filters tab of Germany](../assets/screenshots/data-filters-group-dark.webp){ .shot loading=lazy }

The group *Germany* is below *Europe*. Both have a filter badge in the tree, and the tab shows the filter of Germany.

![The Data filters tab of the role Product Manager with a rule and a nested OR group](../assets/screenshots/data-filters-role-light.webp){ .shot loading=lazy }

The filter of the role *Product Manager* combines a rate range with AND and a nested OR group of two conditions.

Filters are deleted together with their group or role: deleting a group (and the groups below it) or a role deletes its Group or Role filters in the same save, and everyone gets the `TenantChanged` signal. The seed contributor `DataFilterOrphansSeed` removes filters that older versions left behind after their group or role was deleted. It runs on every seed run and changes nothing once they are gone.

## Group-scoped administration

With [group-scoped administration](../security/permissions.md#group-scoped-administration) on, the Group and Role layers follow the administrator's reach (`IDataFilterReach` in `Coworkee.Application.Groups`, built by the identity module from `AdminReach`):

| Caller | Group filters | Role filters |
|---|---|---|
| tenant-wide: administrators, holders of `Identity.Groups.ScopeAll`, the system, or the setting off | every group of the tenant | every role of the tenant |
| scoped, with `DataFilters.ManageGroups` or `DataFilters.ManageRoles` | lists those of the groups within reach; saves, previews and deletes those of the groups **below** the caller's own top groups | none: `403 data_filters.forbidden` |

- **An administrator above you sets the filters of your own top groups.** Your top groups are your memberships (the default group aside) without another membership above them. Their filters narrow what you see. You can read them, but you cannot save, preview or delete them (`403 data_filters.forbidden`); otherwise you could widen your own view. A group below one of your top groups that you are a member of (e.g. one you created and joined) is an ordinary sub-group. A member of every group is scoped here too; only the callers in the first row are tenant-wide.
- Groups out of reach are missing from `GET /api/v1/data-filters`. Saving or previewing a filter for one answers `403 data_filters.forbidden`, with the same code and message as for an id that does not belong to any group. This way nobody can find out which ids exist. Deleting a filter of such a group answers `404 data_filters.not_found`.
- A scoped administrator whose only group is the default group sees no group filters (an empty list) and saves none.
- **Keys must exist:** a tenant-wide caller who saves or previews a Group or Role filter whose `LayerKey` names no group (`IGroupScope.NodesAsync`) or role of the tenant gets `400` with the field `layerKey` ("There is no such group or role.").

**What a scoped group administrator sees on the admin pages.** The Groups page loads the administrator's own top groups once (`GET /api/v1/identity/groups/locked`, `ICoworkeeApi.GetLockedGroupIdsAsync`: their ids, empty for tenant-wide callers; `Identity.Groups.View`) and again when groups change (realtime). `GroupDto.Locked` carries the same flag in the group list.

- On the administrator's own top groups the **Data filters** tab shows the filters as text under the hint "Set by an administrator above you" ("No data filters." when there are none), without the builder, Save, Remove or "Add a filter for". On the groups below them the filters can be edited as usual.
- **Move** (General tab and node menu) and **Delete** (node menu) are disabled on the own top groups, with the tooltip "Your own top group: an administrator above you moves or deletes it."; the **Roles** tab is read-only there and says why. Renaming is still allowed. A move or delete that reaches the server anyway (an outdated page) shows the translated error `identity.root_group_locked`.
- The **Data filters** tab of a role page lists nothing for a scoped administrator. The list request answers `403`, and the tab says "Only an administrator of the whole tenant manages these filters." instead of an error.

`DataFilterList` has the same switch for your own pages:

```razor
<DataFilterList Layer="DataFilterLayer.Group" LayerKey="group.Id" ReadOnly="group.Locked" />
```

Example: the manager of group P (sub-group S, sibling top group Q out of reach) with `DataFilters.ManageGroups`:

```http
PUT /api/v1/data-filters  { "entitySet": "Shipments", "layer": "Group", "layerKey": "<S>", "query": "…" }  → 200
PUT /api/v1/data-filters  { "entitySet": "Shipments", "layer": "Group", "layerKey": "<P>", "query": "…" }  → 403 data_filters.forbidden (set above them)
PUT /api/v1/data-filters  { "entitySet": "Shipments", "layer": "Group", "layerKey": "<Q>", "query": "…" }  → 403 data_filters.forbidden (same answer as an unknown id)
GET /api/v1/data-filters?layer=Group                                                                       → the filters of P and S
GET /api/v1/data-filters?layer=Role                                                                        → 403 (with ManageRoles only)
```

Without the identity module `IDataFilterReach` is tenant-wide (the OData module registers the default with `TryAdd`, the identity module replaces it). If you write requests of your own that change Group filters, check them the same way:

```csharp
var reach = await dataFilterReach.GetAsync(ct);                               // read once per request
if (!reach.TenantWide && !reach.Editable.Contains(groupId)) return Forbidden; // not a group below their top groups
var visible = reach.TenantWide ? filters : filters.Where(f => reach.Readable.Contains(f.GroupId));
```

## Moving to a version with data filters

The tables `cw.DataFilters` and `cw.DataFilterLinks` must exist before the app starts: every entity-set read looks them up on a cold cache. So first add an app migration (`coworkee migrations add AddDataFilters`) and apply it; the library ships no migration of its own. The query model moved to `Coworkee.Contracts.Query`; see the [changelog](../reference/changelog.md).
