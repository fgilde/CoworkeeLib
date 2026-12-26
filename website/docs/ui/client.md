# Client and layout

`Coworkee.Client.Blazor` is a complete WebAssembly shell: layout, navigation, user menu, notifications, admin pages for users, groups, roles, settings, services, themes, mail templates and audit log. The app adds its pages and menu entries.

```csharp title="MyApp.Web.Client/Program.cs"
var builder = WebAssemblyHostBuilder.CreateDefault(args);
var baseAddress = new Uri(builder.HostEnvironment.BaseAddress);
builder.Services.AddCoworkeeClient(baseAddress, options =>
{
    options.AppTitle = "MyApp";
    options.AppDescription = "Modular business app for Blazor, built on Coworkee.";
    options.AboutLinks.Add(new AboutLink("Documentation", "https://framework.coworkee.de/"));
});
builder.Services.AddHttpClient<ICatalogApi, CatalogApi>(client => client.BaseAddress = baseAddress);
builder.Services.AddSingleton<INavigationContributor, MyAppNavigation>();
builder.Services.Configure<NavigationMenuOptions>(MyAppNavigation.Order);
var host = builder.Build();
await host.Services.InitializeCoworkeeClientAsync();
await host.RunAsync();
```

```razor title="Routes.razor"
@inject CoworkeeLocalizer L
<Router AppAssembly="typeof(Program).Assembly" AdditionalAssemblies="new[] { typeof(CoworkeeClientOptions).Assembly }">
    <Found Context="routeData">
        <AuthorizeRouteView RouteData="routeData" DefaultLayout="typeof(CoworkeeLayout)">
            <NotAuthorized><NotAllowed PageType="routeData.PageType" /></NotAuthorized>
        </AuthorizeRouteView>
    </Found>
    <NotFound>
        <LayoutView Layout="typeof(CoworkeeLayout)"><MudText>@L["Not found."]</MudText></LayoutView>
    </NotFound>
</Router>
```

![Dashboard of the template](../assets/screenshots/dashboard.png){ .shot }

## Navigation

```csharp
internal sealed class MyAppNavigation : INavigationContributor
{
    private const string CatalogManagement = "Catalog Management";

    public static void Order(NavigationMenuOptions menu) => menu
        .OrderGroup("Personal", 0)
        .OrderGroup(NavigationGroups.Administration, 2)
        .OrderGroup(CatalogManagement, 3);

    public IEnumerable<CoworkeeNavItem> Items =>
    [
        new("Dashboard", "/dashboard", Icons.Material.Outlined.Dashboard, CatalogPermissions.Dashboards.View, Group: "Personal"),
        new("Products", "/catalog/products", Icons.Material.Outlined.ViewCarousel, CatalogPermissions.Products.View, Group: CatalogManagement),
        new("Brands", "/catalog/brands", Icons.Material.Outlined.Sell, CatalogPermissions.Brands.View, Group: CatalogManagement, Order: 1),
    ];
}
```

| `NavigationMenuOptions` | |
|---|---|
| `OrderGroup(name, order)` | position of a group; unknown groups come last, by name |
| `Hide(hrefs)` | removes entries, also the built-in admin pages |
| `ShowHome`, `HomeTitle` | the home link at the top |
| `IconForGroup(name, icon)` | the icon of a group node |
| `Place(href, group, title?, order?)` | moves a link of the library into another group; a group path like `Administration/Localization` nests |

The library puts its admin pages into groups below **Administration**:

- `NavigationGroups.Identity`: users, roles, groups, custom permissions, applications, scopes, API keys
- `NavigationGroups.System`: settings, mail settings, services, tenants, editions, backups
- `NavigationGroups.Communication`: mail templates, mail log
- `NavigationGroups.Localization`: languages, translations
- `NavigationGroups.Monitoring`: audit log, security log, request log, AI tool calls
- `NavigationGroups.UserInterface`: themes, header

The top level group `NavigationGroups.Api` (**API**) holds the entries for developers: overview, reference, SDKs, API keys, webhooks, MCP and web components (see [the navigation group API](../web/http-api.md#the-navigation-group-api)). Nested groups are sorted within their top level group, which keeps the place `OrderGroup` gives it.

The menu is a `MudExTreeView`: groups are nodes, the filter box highlights matches and opens their groups, and the view can switch between tree, list and flat list. When the drawer is pinned, it stays as an icon strip under the app bar and the menu button widens it. When it is not pinned, it opens as an overlay and hides again. A second toggle decides whether one group or several stay open. Both choices are stored in the browser.

Entries with `HostOnly: true` concern the whole installation and only appear for users of the system tenant. In the library these are Tenants, Editions, Applications, Scopes, Services and Backups. The settings page, too, shows its typed tabs and the System tab only there. The client gets the tenant from `/bff/user` (`SystemTenant`, from the `system_tenant` claim of the auth server); sessions from before that claim existed show everything as before.

If it is only about the UI, an entry can decide for itself: `Visible: sp => sp.GetRequiredService<MyTips>().HasAnyAsync()` hides it when the callback returns false. The menu and the command palette call it whenever they are built (after sign-in, permission and feature changes), so keep it cheap and cache what it loads. This only hides the entry. If the server has to enforce the rule, use a [computed permission](../security/permissions.md#computed-permissions) instead.

![Collapsed navigation](../assets/screenshots/mini-drawer.png){ .shot }

### Navigation editor

Under *Administration → User interface → Navigation* (`/cw/admin/navigation`, same permission as the header page) an administrator arranges the menu without code. The editor shows the menu as a tree (`MudExTreeEdit` of MudBlazor.Extensions). Its folders are the **sections** (the menu's groups), and nested sections are sub-folders. Every link the contributors provide and every own entry is a leaf with its icon, title, address and *Visible for* summary, plus a sign if the link is hidden or opens in a new tab. The editor says *section* for the menu's groups; *group* always means an identity group.

**Moving**: drag links and sections into their order, into a section or out of it, or use the keyboard or the menu of the node:

- Ctrl+↑ and Ctrl+↓ move the focused entry among its neighbours, Ctrl+→ moves a section into the section above it, and Ctrl+← moves the entry out of its section.
- The menu of each node has *Move up*, *Move down*, *Indent*, *Outdent*, *Move to the top level* and *Move into* with every section as a submenu. The last two also exist for links.
- As in the menu, the links of a section stay before its sub-sections.

**Editing**: the menu of a node also has these commands:

- *Edit…* changes title and icon, and for an own link also the address and how it opens, see [How an entry opens](#how-an-entry-opens).
- *Visible for…* limits the entry to permissions and identity groups, in the same sheet as for the header.
- *Hide*/*Show*: a hidden link keeps its section and place and only disappears from the menu.
- *Delete* (or the Delete key) removes own entries; contributed links can only be hidden. A section can only be deleted when it holds no sub-section and no visible link. Links hidden in it move up to its parent.

**Adding**: *Add section*, *Add link* (any address) and *Add entry* add to the selected section. *Add entry* offers a report, a CMS page or another target of a module, each with a note under its title on who may open it. A new section gets a name that is not used beside it yet. *Expand all* and *Collapse all* are above the tree. Menus close before their dialogs open.

**Saving**: *Save*, *Discard changes* and *Reset to defaults* are in a bar that stays at the bottom of the window while the tree scrolls.

- *Save* stores the tree, *Discard changes* goes back to the stored one.
- *Reset to defaults* asks first and then puts the default tree into the editor; *Save* then stores it as an empty setting.
- When another administrator saves, the page shows it at once, unless it has unsaved changes. While an *Edit…* or *Visible for…* dialog is open, it waits until the dialog closes.
- Saving keeps what this client does not know. Rows of links whose module is missing from this client build stay in their place. Properties that a newer version wrote to a row stay with it, also when the row was stored under a former address of the link (`FormerHrefs`).

A contributed link that is not available in this app at all (no module of the app defines its permission or its feature) is greyed out and marked *Not available*. You can still move and hide it, so its place is ready when the module comes back. The navigation applies to the whole installation. The mark therefore never depends on the administrator's tenant (its feature values) or on the result of a link's own `Visible` check for that administrator. For the same reason the editor, like the header page, only opens for users of the system tenant (`HostOnly`): the setting is global.

*Visible for* can only narrow: a link keeps its permission, feature, `HostOnly` and `Visible` checks, a report entry only appears for users who can open the report, and an empty section is not shown. Hiding is cosmetic; pages and APIs keep their own checks. Home always comes first and cannot be configured. A saved navigation reaches every signed-in user at once.

The groups of *Visible for* belong to the tenant the setting is evaluated in. In an installation with several tenants, a group limit therefore hides the entry in every other tenant.

The [command palette](command-palette.md) lists the same entries the user sees in the menu (`VisibleNavigation`), and both the palette and the assistant's *navigate* open an entry as the menu does (see [How an entry opens](#how-an-entry-opens)). The assistant's page list still names the contributed links as the code declares them.

The arrangement is stored in the global setting `Navigation.Items`, a JSON list in menu order:

- A row without `key` is a section row. `section` is its path (`A/B` nests) and `title` its display name.
- A row with `key` places a link. The `key` of a contributed link is its `Href`; own entries use `link:<n>` (with `href`) or `kind:id` such as `report:7` (with `target`). A link row without `section` is at the top level.
- The `href` of an own link is a relative address (`/docs`) or one that starts with `http://` or `https://`. A row with any other address (`javascript:`, `data:`, `//host`) is ignored.

A section row needs `section`, a link row `key`; everything else is optional.

Icons (here, in the header and on CMS pages, `NavIcons.Safe`) can be given in three ways:

- a MudBlazor icon string (plain SVG shapes)
- the name of a Material icon, drawn as its SVG: `HelpOutline` in the library's outlined style, `Filled.Help`, `Rounded.Help`, `Sharp.Help`, `TwoTone.Help`, also `Icons.Material.Filled.Help`; case does not matter
- icon font classes with a hyphen or a space (`fas fa-home`, `bi-house`)

A single word that is not the name of a Material icon gets the default icon, and so does any other markup. An example of the setting:

```json
[
  {"section": "Insights", "icon": "..."},
  {"key": "/shipments", "section": "Shipping", "title": "Shipments", "hidden": false,
   "permissions": ["Shipping.Shipments.View"], "match": "Any", "groups": ["<group id>"]},
  {"key": "report:7", "target": "report:7", "section": "Insights", "title": "Volumes 2026"},
  {"key": "link:2", "href": "https://example.com", "openMode": "InLayout", "title": "Help"}
]
```

`openMode` (`Default`, `InLayout`, `Standalone`; `Default` if left out) says how the entry of a row opens, for contributed links, targets and own links alike. Older rows with `"newTab": true` are read as `Standalone`; the next save writes only `openMode`.

A few rules apply when the list and the code differ:

- Links the list does not name keep their place from the code, next to their default neighbour.
- Names of links that no longer exist are ignored.
- Contributed links with the same address are one entry; the first one is used.
- With an empty or invalid setting, the navigation from the code applies.

The `NavigationMenuOptions` in the code (`Place`, `Hide`, `OrderGroup`, `IconForGroup`) remain the defaults. An app keeps declaring its menu in code, and administrators only deviate from it.

A module can add its own kinds of entries with an `INavigationTargetProvider`. The reporting client does this for `report`, the [CMS client](../modules/cms.md#navigation-header-and-footer) for `page`; each kind is registered once. The provider supplies the kind, what the administrator may pick, which of the given ids the current user may open, the address of an id, and an event for changes (a report shared or deleted).

`OpenMode(id)` says how an entry of the target opens by default (a default interface method: in the layout). It is called after `PickableAsync` or `OpenableAsync`, so a provider answers from what it has already loaded and raises `Changed` when that changes. Navigation and header both use all registered providers. `Access` is a read-only text on who may open a target, shown in *Visible for…*; null means everyone who may use the module.

```csharp
internal sealed class DocumentTargets(IDocumentsApi documents, RealtimeClient realtime) : INavigationTargetProvider
{
    public string Kind => "document";
    public string Label => "Document";
    public string Icon => Icons.Material.Outlined.Article;
    public event Action? Changed;

    public async Task<IReadOnlyList<NavigationTarget>> PickableAsync(CancellationToken ct = default) =>
        (await documents.ListAsync(ct)).Select(d => new NavigationTarget(d.Id, d.Title, d.AccessText)).ToList();

    public async Task<IReadOnlySet<string>> OpenableAsync(IEnumerable<string> ids, CancellationToken ct = default) =>
        (await documents.OpenableAsync(ids, ct)).ToHashSet();

    public string Href(string id) => $"/documents/{id}";

    // call once (e.g. from the first PickableAsync): a document shared or deleted rebuilds navigation and header
    public Task FollowAsync() => realtime.SubscribeAsync(RealtimeTopics.Type("Document"), _ =>
    {
        Changed?.Invoke();
        return Task.CompletedTask;
    });
}

services.AddScoped<INavigationTargetProvider, DocumentTargets>();
```

#### How an entry opens

Every entry has an open mode (`NavOpenMode`): *Default*, *In the layout* or *In a new tab*, chosen under *Opens* in the entry's edit dialog. *Default* also shows what it currently means, e.g. *Default (in the layout)*, and follows the target:

| Entry | Default |
|---|---|
| a page of the app | in the layout |
| a contributed link | as the code declares it (`new CoworkeeNavItem(..., OpenMode: NavOpenMode.Standalone)`); without a declaration it follows its address, like an own link; the library's *Reference* (API) and *Workflow designer* open in a new tab |
| a target of a module | as its provider says (`INavigationTargetProvider.OpenMode(id)`, in the layout unless the provider overrides it): a [CMS page without the app's layout](../modules/cms.md#without-layout) opens in a new tab and follows the page when it changes |
| an own link | to another site (`https://…`) in a new tab, to a page of the app (`/docs`) in the layout |

*In a new tab* opens the entry in a new tab (`noopener`), and the menu shows a small open-in-new sign at the end of the entry, in the tree, the mini strip and its section menus. A page of the app opens with `embed=1` (its other query parameters are kept), so it appears [without app bar, navigation and footer](#embedded-pages); a page of the server (`ForceLoad`) and another site open as they are.

*In the layout* goes to a page of the app as usual. A page of the server or another site appears in a frame inside the layout, on the page `/view?entry=<key>` (page key `view`), with the entry's icon and title and *Open in a new tab* at the top right.

The page takes only the entry's key from the address and shows the target of that entry in the navigation of the current user. No address from the query string is ever framed. *This entry of the navigation does not exist, or you may not open it.* appears in these cases: the user may not see the entry (*Visible for*, permissions, a target they may not open), the key is unknown, or the entry does not open in the layout.

The frame gets the sandbox of the embed widget (`allow-scripts allow-same-origin allow-popups allow-forms`; another site also gets no referrer). Only a contributed page of the app's own server runs without a sandbox, so that the API reference keeps working. Own links are always sandboxed, also on the app's origin.

The page follows the navigation: if an entry is changed or removed, the page updates at once. Like every page of the library, you can move it with `Pages.Replace("view", "/frame")`. With `Pages.Disable("view")` such entries open as they are, in the same tab.

Another site only appears in the frame if it allows that (`X-Frame-Options`, `frame-ancestors` of its Content-Security-Policy). The edit dialog points this out when such a link opens in the layout.

The Content-Security-Policy of the app's own pages must allow it too. For signed-in users, `UseCoworkeeSecurityHeaders` adds the origins of all entries that the administrator set to show another site in the layout to `frame-src`: own links, contributed links and own items of the app bar (see [Security headers of the web app](../security/authentication.md#security-headers-of-the-web-app)). If the code declares a contributed link to open in the layout, the app has to add its origin to `Coworkee:Bff:SecurityHeaders:Sources` (`frame-src`).

A page loaded before the change keeps its earlier policy. If the browser blocks the frame, or it does not load within 15 seconds, the frame page says so and offers *Reload* and *Open in a new tab*.

Own items of the app bar follow the same rules (see [App bar](#app-bar)), and so do the [command palette](command-palette.md), the assistant's *navigate* and the [footer](#footer): an entry for a new tab opens in one, and another site or a page of the server in the layout opens on the frame page.

The assistant only answers some time after the user's click, so the browser may block its new tab as a popup. The current page then stays as it is, and the assistant's note in the chat is a link *Open … in a new tab* that opens the entry when the user clicks it. The assistant only opens pages of the app this way; its answer never opens another site.

When the frame page switches to another entry, a hint that the browser blocked the previous frame disappears.

![The edit dialog of a navigation link with its open mode, and the open-in-new sign at the entries that open in a new tab](../assets/screenshots/nav-open-mode-light.webp){ .shot loading=lazy }

![Another site in the layout on the frame page, with Open in a new tab](../assets/screenshots/nav-open-mode-frame-dark.webp){ .shot loading=lazy }

![The navigation editor as a tree: sections with their links, the menu of a link with Move into, the save bar at the bottom of the window](../assets/screenshots/nav-tree-editor-light.webp){ .shot loading=lazy }

![Links whose module is not part of this app marked Not available, and the Add entry menu with a report and CMS pages, each with who may open it](../assets/screenshots/cms-nav-add-entry-dark.webp){ .shot loading=lazy }

## App bar

The app bar shows the search button of the [command palette](command-palette.md) (Ctrl+K), the theme menu, the right-to-left switch, dark mode, notifications, the user menu and the about dialog. It also has *Open in a new tab without layout* (id `standalone`), which opens the current page with `embed=1` in a new tab, or on the frame page the framed page itself. A page without layout has no app bar, so the button never appears there. On phones the secondary entries share one menu, see [Phones, installable app and push](phones-and-pwa.md). Add your own components:

```csharp
internal sealed class LanguageBar : IAppBarContributor
{
    public IEnumerable<AppBarItem> Items => [new AppBarItem(typeof(LanguageSwitch), Order: 10, Id: "language-switch", Title: "Language switch")];
}
```

App items sit between the search and the language menu, ordered by `Order`. `Id` is the item's key in the header configuration (the component's type name if you leave it out; don't change it later), `Title` its name on the admin page.

### Managed header

Under *Administration → User interface → Header* (`/cw/admin/header`, `Settings.Manage`, system tenant only) an administrator first picks the edge of the window where the app bar sits: top, right, bottom or left (left and right are narrow columns of icons). A second app bar at another edge is optional. A small picture of the window shows the result.

Every item of the bars, whether from the library or the apps, then goes into a bar, into its overflow menu (⋮) or nowhere. The items are a tree (`MudExTreeEdit`) whose folders are the fixed areas: *App bar*, *More menu of the app bar*, the same for the second bar, and *Hidden*. An item can be dragged within or between them, moved with Ctrl and the arrow keys, or moved with its menu (*Move up*, *Move down*, an area, *Edit…*, *Visible for…*). Only spacers and own items can be deleted; the areas stay in place. Deleting an own item also deletes its *Visible for*. Menus close before their dialogs open.

*Visible for…* opens a sheet from the right that limits the item to users with certain permissions. If you pick several, you decide whether any or all of them are needed. Without permissions everyone sees the item. The restriction comes on top of an item's own rules (notifications and assistant still need a signed-in user) and follows changes of the user's permissions at once. The account menu always stays in one of the bars and visible to everyone.

*Reset to defaults*, *Discard changes* and *Save* are in a bar at the bottom of the window that stays in view while the list scrolls. *Reset to defaults* asks first and then goes back to one bar at the top with the built-in order (stored with *Save*). When another administrator saves, the page shows it at once unless it has unsaved changes; while a dialog is open, it waits until the dialog closes. Properties of an item that a newer version stored (`HeaderItemSetting.Extra`) are kept when you save.

![The app bar editor: the areas of the bars as a tree, a second bar at the right, the save bar at the bottom of the window](../assets/screenshots/header-tree-editor-dark.webp){ .shot loading=lazy }

The edges are the global settings `Header.Position` and `Header.SecondPosition` (`Top`, `Bottom`, `Left`, `Right`; without a second position there is no second bar). The items are the global setting `Header.Items`, a JSON list in bar order. Their placements are `Bar`, `Overflow`, `SecondBar`, `SecondOverflow` and `Hidden` (without a second bar its items stay in the first):

```json
[{"id":"search","placement":"Bar"},{"id":"about","placement":"Overflow","permissions":["Settings.Manage","Audit.View"],"match":"All"},{"id":"rtl","placement":"Hidden"}]
```

`permissions` and `match` (`Any`, the default, or `All`) are optional; values saved without them still work.

*Visible for…* also accepts identity groups. The item is then only shown to members of one of the chosen groups or of one of their sub-groups: a member of a child group of *Liebherr (Global)* sees what is limited to *Liebherr (Global)*. If you set both permissions and groups, both must be met. This does not depend on the setting *A membership includes the sub-groups*, which is about access to data.

*Visible for…* can only narrow. It never shows what the item's own rules hide, and it never replaces the checks of the page or API behind it. The client gets the user's groups and their ancestors from `GET /api/v1/identity/groups/mine/lineage` (`GroupLineage`, scoped, reloads on the identity signals). `groups` is optional in the JSON like `permissions`: `{"id":"about","placement":"Bar","groups":["<group id>"]}`.

With *Add entry* and *Add link* you put your own entries into the bars: a report, a CMS page or another target of a module (the menu shows under its title who may open it), or any address, internal or external. In a bar the entry is an icon button with a tooltip, in an overflow menu a menu entry.

*Edit…* in an item's menu changes its title, icon, address and how it opens. The rules are those of the navigation ([How an entry opens](#how-an-entry-opens)): by default another site opens in a new tab, a page of the app in the layout, and a target as its provider says. An item for a new tab shows the open-in-new sign. An item that shows another site in the layout goes to the frame page with the key `header:<id>`.

In `Header.Items` these are items with the ids `report:<id>` and `link:<n>` and a `link` object, e.g. `{"id":"link:1","placement":"Bar","link":{"title":"Help","icon":"...","href":"https://example.com","openMode":"Standalone"}}` or `"link":{"title":"Volumes","icon":"...","target":"report:7"}`. A report item only appears for users who can open the report. *Visible for…* narrows that further and shows the report's own sharing read-only above the choice.

As in the navigation, the address of a link is relative or http(s); a link with another address is not shown. The icon is a MudBlazor icon string or an icon font name; with other icon markup the link icon is used.

The library's ids are `search`, `language`, `theme`, `rtl`, `dark-mode`, `notifications`, `role`, `user`, `assistant` and `about`. `role` is the switch of the [active role](../modules/realtime.md#active-role), shown to users with several roles. Items the list does not name (an app added later) appear after the item that comes before them in the default order. Names of items that no longer exist are ignored, and an invalid value gives the default header. Saved values reach open pages at once. Even when the search is hidden or in the overflow menu, Ctrl+K still works.

**Spacers**: *Add spacer* puts a spacer into the first bar. Drag it to its place, and it pushes the items after it to the other end of the bar. That way items can be at the far left and the far right (at the top and the bottom of a side bar). A bar may have several spacers. In an overflow menu a spacer is a line. You remove a spacer with its menu. Without a spacer, a horizontal bar has its items at its end, after the app's name, and a side bar has them at its top. Spacers are entries of `Header.Items` with the ids `spacer`, `spacer-2` and so on.

**Menus and tooltips** open away from the edge of their bar and from the end of the bar where their item sits. In a top bar, a menu opens below its item, from the left edge for an item at the start and from the right edge for one at the end. From a bottom bar menus open upwards, from a side bar sideways. `HeaderMenuOrigins` holds these directions, and the bar cascades it to every item. If an app's item has a menu of its own, it reads it as `[CascadingParameter] HeaderMenuOrigins? Origins` and uses `Origins.Anchor` and `Origins.Transform`. Tooltips of a side bar open beside the icon, away from the edge, and those of bars at the top and bottom open below it; an app's item with a tooltip sets `Placement="@Origins.Tooltip"`.

**Layout**: the floating assistant and the chat dock keep their distance from side and bottom bars. In a right-to-left layout everything is mirrored: a bar at the left edge sits at the right, and its menus open to the left. On phones there is one bar at the top; language, theme, direction, colour mode and about still move into the overflow menu, and so do the items of the second bar. Without a bar across the top, or with the theme option `NavBesideAppBar`, the app's name and the menu button are in the head of the navigation.

The same page sets where the [assistant](../modules/ai.md#where-the-assistant-shows) shows.

The user menu contains *My profile*, *My settings*, *Password and security* (the account pages of the auth server), *Install app* as long as the browser offers it, and *Sign out*. While someone is [signed in as another user](../features/identity.md#log-in-as-another-user), the app bar shows *Impersonated by …* and the menu *Back to my account*.

![About dialog](../assets/screenshots/about.png){ .shot }

## Footer

`CoworkeeLayout` shows a footer below every page when a module has links for it, also for visitors who are not signed in. Without links nothing is rendered. A module contributes with an `IFooterContributor` (scoped), which supplies its links for the current user and an event for when they change. The [CMS pages](../modules/cms.md#navigation-header-and-footer) contribute the pages marked *Link in the footer*.

The footer sorts the links of all contributors by `FooterLink.Order`, then by title. If a contributor fails, only its own links are missing. If links change twice in quick succession, the latest answer is used. On a short page the footer sits at the bottom of the window: the main content (`.cw-main`) is a flex column at least as high as the window, and the page (`.cw-page`) takes the remaining room. A page without layout keeps its plain layout.

`FooterLink.OpenMode` follows the rules of the navigation ([How an entry opens](#how-an-entry-opens)):

- `Default` opens another site in a new tab and a page of the app in place.
- `Standalone` opens a page of the app with `embed=1` in a new tab.
- `InLayout` opens a page of the app in place and another site on the frame page with the key `footer:<address>`. The frame page only accepts the address if it is among the footer links the current user sees.

A CMS page without the app's layout opens in a new tab. Links written with `NewTab = true` are read as `Standalone` (obsolete). Footer links come from code in the browser, so the server cannot add their origins to `frame-src` itself. Add each such site to `Coworkee:Bff:SecurityHeaders:Sources` (`frame-src`), otherwise the frame page says that the browser blocked it.

```csharp
internal sealed class LegalLinks(CoworkeeLocalizer l) : IFooterContributor
{
    public Task<IReadOnlyList<FooterLink>> LinksAsync(CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<FooterLink>>([
            new(l["Status"], "https://status.example.com", Order: 10),   // shown as given: localize in the contributor; another site opens in a new tab
            new(l["Contact"], "/contact", Order: 20),
        ]);

    public event Action? Changed;   // raise it when the links change (e.g. on a realtime signal): the footer asks again
}

builder.Services.AddScoped<IFooterContributor, LegalLinks>();
```

A page without layout (`LayoutState.Bare`, `?embed=1`) shows no footer.

## Dialogs

Every dialog of the library gets its options (`DialogOptionsEx` of MudBlazor.Extensions) from one place, the `DialogOptionsContributor`, according to its kind (`DialogPart`):

| Part | Used for | Library default |
|---|---|---|
| `SideSheet` | edit forms (`ShowEditAsync`), `ShowSideSheetAsync`, file preview, history | full height, slides in from the side the user clicked on |
| `RightSheet` | about dialog, version history, mail preview | narrow, full height, slides in from the right |
| `Small` | confirmations (`ConfirmAsync`) and other small centered dialogs | flips in |
| `Fullscreen` | code editor | whole screen |
| `Progress` | export progress | cannot be closed |
| `ListItem` | an item of a list in a settings form | resizable, draggable |

To change parts, derive from the contributor and register your class (the template has an empty `MyAppDialogOptions`):

```csharp
internal sealed class MyAppDialogOptions : DialogOptionsContributor
{
    public override DialogOptionsEx Small() => Perspective(base.Small());
    public override DialogOptionsEx Fullscreen() => Perspective(base.Fullscreen());
    public override DialogOptionsEx Progress() => Perspective(base.Progress());
    public override DialogOptionsEx ListItem() => Perspective(base.ListItem());

    private static DialogOptionsEx Perspective(DialogOptionsEx options)
    {
        options.Animations = [AnimationType.Perspective3d];
        return options;
    }
}

builder.Services.AddSingleton<DialogOptionsContributor, MyAppDialogOptions>();
```

Each method returns a new instance. Your own dialogs get the same options with `EditDialogExtensions.Small()`, `RightSheet()`, `await SideSheetAsync()` or `CoworkeeDialogOptions.For(DialogPart.X)`.

### Dialog options for administrators

With `public override bool AdminEditable => true;` the navigation gets *Administration → User interface → Dialog options* (`/cw/admin/dialog-options`, `Settings.Manage`, system tenant only). The page has one tab per part with all options in an object editor. *Preview* opens a dialog with them, *Reset to the app's options* undoes the changes.

Only parts that differ from the app are saved, in the global setting `Dialogs.Options` (JSON per part, e.g. `{"Small":{"maxWidth":"Large"}}`). A saved part replaces the app's part as a whole, but a side sheet still opens on the clicked side. Saved values reach open pages at once. Without `AdminEditable` (the default) the page is not listed and the setting is ignored.

### Local copies for administrators

Apps with [client entities](client-entities.md) get the page *Administration → System → Data types* (`/cw/admin/local-copies`, page key `local-copies`, `Settings.Manage`, system tenant only). It lists every entity set that could have a copy in the browser, with its copy (server only, memory, SQLite), row limit, batch, parallel pages, refresh interval and default mode. For each value it shows what decided it. You can edit the values per set and reset them to the code. See [Change it at runtime](client-entities.md#change-it-at-runtime-the-page-local-copies).

## Head script

With `AddCoworkeeHeadScript()` on the server, administrators keep a script such as a tag manager in a setting ([Settings](../modules/settings.md#head-script)), and `CoworkeeLayout` puts it into the page. You don't have to change anything in the client. Once the app has started (theme and client settings loaded), the layout passes the HTML to `coworkee.js` once per page load, provided `HeadScript.Enabled` is on and `HeadScript.Value` is not empty:

- inline JavaScript (`<script>` without `src`, without a type or of a JavaScript type) runs in the global scope through `eval`; an error is written to the browser console as a warning and does not stop the app,
- `<script src>` and scripts of other types become new tags in `<head>` with their attributes (`async`, `id`, ...),
- `<noscript>` and `<iframe>` go to the end of `<body>`.

A marker (`<meta name="cw-head-script">`) makes sure that the script is only inserted once per page load, so a changed script applies after a reload. Pages opened with `?embed=1` get it as well. The script runs after the app has rendered: snippets that rely on `document.write` or `document.currentScript` do not work.

**Content-Security-Policy**: the policy of `UseCoworkeeSecurityHeaders` does not allow inline scripts, but it does allow `'unsafe-eval'`, because Blazor's libraries need it. That is why inline code runs through `eval`. A script loaded from another host (`https://www.googletagmanager.com`) needs that host in `script-src`, and whatever it sends or shows needs `connect-src`, `img-src` or `frame-src`: `Coworkee:Bff:SecurityHeaders:Sources`, see [security headers of the web app](../security/authentication.md#security-headers-of-the-web-app). With a policy of your own that lacks `'unsafe-eval'`, inline head scripts do not run.

## Embedded pages

With `?embed=1` on the first address, only the page is shown: no app bar, menu or assistant, less padding. Windows of another client use it, for example [pages of the web app in AirWorks](../web/airworks.md#pages-of-the-web-app-embedapp). The mode stays on while the user navigates inside the frame.

A page can request the same itself through the scoped `LayoutState`: `SetBare(true)` hides app bar, navigation, footer and assistant until the user goes to another page (another query on the same page keeps it); a CMS page without layout does this.

```csharp
[Inject] private LayoutState Layout { get; set; } = null!;

protected override void OnParametersSet() => Layout.SetBare(true);   // only this page, without the chrome
```

Some pages only know after loading whether they want the layout; a CMS page, for example, asks the server. Such a page gets `[LayoutAfterLoad]` (a page of the app or of the library; what counts is the page the router renders at the address). When the app starts on it, the layout shows only the page until it calls `SetBare`. A page without layout therefore never starts the app bar and the navigation, nor what they load. If the user reaches the page later inside the app, the chrome stays until the page decides.

When nobody is signed in (a public CMS page), the layout does not ask the server for anything that needs a sign-in: no client settings, no themes to choose from, no permissions (`PermissionStore` returns none), no groups (`GroupScopeState`) and no realtime hub (`RealtimeClient` neither connects nor retries; signing in reloads the app). The organisation's theme (`/api/v1/themes/current`) and the anonymous reads of a page still load, so a public page has the tenant's look.

## Calling your API

Typed clients derive from `ApiClientBase`. It sends the CSRF header the BFF requires and turns problem details into `ApiException`:

```csharp
internal sealed class CatalogApi(HttpClient http) : ApiClientBase(http), ICatalogApi
{
    public Task<DashboardDto> GetDashboardAsync(CancellationToken cancellationToken = default) => GetAsync<DashboardDto>("api/v1/dashboard", cancellationToken);

    public Task DeleteBrandsAsync(IReadOnlyList<Guid> ids, CancellationToken cancellationToken = default) =>
        SendAsync(HttpMethod.Post, "api/v1/brands/delete", new IdsRequest(ids), cancellationToken);
}
```

Request and response bodies use `CoworkeeJson.Web`: enums are written by name and read from names or numbers, just as the API's minimal APIs accept and send them (see [OData from the Blazor client](../web/odata.md#from-the-blazor-client)). A controller (MVC) of your own only reads enum names in a body if its `JsonOptions` have a `JsonStringEnumConverter`.

`Snackbar.RunAsync(() => api.SaveAsync(...), "Saved")` runs a call and shows success or the validation messages of a failure.

You can show the message of an `ApiException` as it is. It consists of the validation messages (`errors`), otherwise the problem's `title`, otherwise its `code`, otherwise the status (*Request failed with status 413.*). A component that only shows `exception.Message`, like the error line of `MudExFileManager`, therefore names the rule that refused the call, for example *The file is larger than 10 MB.* instead of *validation*. `Code`, `Errors`, `Title` and `Status` are there for code that has to tell errors apart.

## Current user

`ClientUser.From(user)` reads the signed-in user from a `ClaimsPrincipal` (`IsAuthenticated`, `UserId`, `TenantId`, `Email`, `DisplayName`); with the cascading authentication state that is all a page needs. Services and pages without it inject the scoped `CurrentUserInfo` (registered by `AddCoworkeeClient`):

```csharp
var me = await currentUser.GetAsync();
if (me.UserId is { } userId) { ... }
currentUser.Changed += user => ...; // sign-in, sign-out, permission reissue
```

Don't parse the `sub` claim yourself.

## People

`UserAvatar` shows a user's picture or initials with the presence dot (`ShowPresence`), `UserCard` shows picture and name with an optional second line. For other people the avatar opens a menu with *Chat* and *Profile* if the user may chat; set `OfferChat="false"` where it sits inside something that reacts to clicks itself. Both load in batches. When someone changes their name or picture on the profile page, everyone sees it at once (`tenant:users` realtime topic).

If no picture was uploaded, the avatar shows the user's [Gravatar](https://gravatar.com) if there is one, otherwise the initials. The server puts the SHA-256 of the trimmed, lower-case email address into the user card (`UserCardDto.GravatarHash`, none for users with a picture), and the browser loads `https://gravatar.com/avatar/{hash}?s=256&d=404`. On a 404 the initials stay. gravatar.com therefore learns that hash and the viewer's IP address. You can switch this off with the setting `Theme.Gravatar` (*Gravatar pictures*, on by default; system, tenant or user, see [Theming](../modules/theming.md#settings-permission-and-endpoints)). Then no browser asks gravatar.com, and open pages apply the change at once.

![Profile page](../assets/screenshots/profile.png){ .shot }

```razor
<UserCard UserId="entry.ActorId">@entry.CreatedAt.ToString("g")</UserCard>
<UserAvatar UserId="message.FromUserId" Size="Size.Small" ShowTooltip="true" />
```

## Places the assistant can show

The [assistant](../modules/ai.md#guiding-the-user) shows the user where things are with a coach mark (`highlight`). The layout marks these places for it:

- menu entries and groups (`data-nav`, `data-nav-group`; the drawer and the groups above an entry open first)
- app bar items (`appbar:<id>`)
- the tabs of settings, account and user detail (`data-guide-tabs`, tab buttons `cw-guide-tab-<tab>`)
- every settings field (`setting:<tab>:<name>`; the tab is the section of an app setting, `system`, `tenant` or `user`)
- the *New* buttons of the admin pages (`action:<page>:new`)

Mark your own places with `GuideAnchor`. It renders `display: contents` and does not affect the layout:

```razor
<GuideAnchor Key="action:orders:import" Label="@L["Import orders"]">
    <MudButton OnClick="ImportAsync">@L["Import"]</MudButton>
</GuideAnchor>
```

`SettingsFormRules.Apply(meta, anchorOf)` marks the fields of a settings form of your own.

## Account page

`/profile` has the tabs Profile (picture, name, phone, address), Security, Notifications, Settings and Privacy (keys `security`, `notifications`, `settings`, `privacy`); `/profile/{key}` opens one directly. Register a `ProfileTab` to add your own:

```csharp
builder.Services.AddSingleton(new ProfileTab("Documents", "documents", typeof(MyDocuments), DocumentPermissions.Documents.View));
```

## Building blocks

| Component | Use |
|---|---|
| `PageHeader` | title, description, actions on the right; sets the browser title. Pass text keys (`Title="Brands"`), the component translates them itself, as `CoworkeeDataTable` does with `CreateText` |
| `StickyMergeTabs` | wraps a `<MudTabs>`: its tab bar sticks at `--cw-sticky-top` (below the top app bar, at the very top when the header sits left, right or at the bottom, plus the notch of a phone) with the surface as background and a shadow while stuck. Once a sticky `MudExObjectEditForm` toolbar of the open panel reaches the same line, the tabs shrink to their width and sit at the start of the toolbar, as high as it, which leaves them their room; on phones only that toolbar sticks. Content of the tab bar (`<Header>` of `MudTabs`, e.g. a save bar) sticks with it |
| `StickyActions` | the save, discard and reset buttons of a long settings page in a toolbar that sticks to the bottom of the window (`Label` names it for screen readers, `Class` adds classes): `<StickyActions Label="@L["Actions"]"><MudButton …>@L["Save"]</MudButton></StickyActions>`. The navigation and header editors and the AI, mail, dialog and webhook settings pages use it |
| `SettingField` | one setting of a `SettingsModel` as a control of its type for pages that arrange settings by hand: switch, number with `Unit`, `Min` and `Max`, select (`ChoiceLabels`), text. Renders nothing when the app defines no such setting for the scope; a value fixed by the host is read-only and shows why |
| `PermissionGate`, `PermissionView` | render content only with a permission |
| `PermissionPicker` | picks permissions, see below |
| `FeatureGate` | renders content only while a bool feature is on (`Disabled` for the other case) |
| `GroupScopePicker` | lets users narrow lists to some of their groups, see [group tree and scope](../features/identity.md#group-tree-and-scope) |
| `RealtimeSubscription` | runs a callback when the server publishes on a topic, e.g. `type:Brand` |
| `EntityWatch` | keeps a detail page in sync with its entry and goes back when the entry is deleted |
| `NotAllowed` | what the router shows instead of a forbidden page, with a switch to a role that grants it |
| `ActiveRoleMenu` | the header item `role`: the [active role](../modules/realtime.md#active-role) (`Nested` in the overflow menu) |
| `CoworkeeDataTable<T>` | [data tables](data-table.md) |
| `ShowEditAsync` | edit dialog generated from a model |
| `AuditTimeline`, `VersionHistory` | change history of an entity |
| `ResourcePermissionsPanel` | grants on a single resource |
| `LocalizedTextField` | a text per language in one input, see below |
| `FormulaField`, `FormulaFieldExplorer` | a formula with completion, checks and a field explorer, see [formulas](../modules/dynamic-entities.md#formulas) |

### Texts in several languages

With `LocalizedTextField` (`Coworkee.Client.Blazor.Components.Fields`) users edit a text per language in one input (`IReadOnlyDictionary<string, string>`, a language without text has no entry). It shows the language of the UI first. The flag button at its start opens the app's languages and marks those that have a text. The row of flags below switches between them; a dot means there is no text yet. An empty language shows the text that is used instead (English, otherwise the first one) greyed out as placeholder.

If the app has a translation service (*Settings → Translation*), the menu offers *Translate the missing ones* (`POST /api/v1/localization/translate`, for users with `Localization.Translate`, into the languages of the app, under the rate limit policy `ai`). With `Lines` > 1 it becomes a multi-line input that grows with the text; `Required` asks for at least one language.

```razor
<LocalizedTextField @bind-Value="_titles" Label="@L["Title"]" Required="true" />
<LocalizedTextField @bind-Value="_descriptions" Label="@L["Description"]" Lines="3" MaxLength="2000" />
```

![One input for the title in every language: the flag menu with marks for the filled languages, the chips below](../assets/screenshots/localized-text-field-light.webp){ .shot loading=lazy }

### Permission picker

`PermissionPicker` lists the permission definitions of the server by group, with their display names and a search (`GetPermissionDefinitionsAsync`, the same list as on the role page, including custom ones). The chosen ones appear as removable chips; permissions that no longer exist appear with their name. With `ShowMatch` and two or more chosen, it also asks whether any or all of them are needed. `PermissionStore.HasAsync(permissions, match)` checks such a choice for the signed-in user.

```razor
<PermissionPicker @bind-Value="_permissions" ShowMatch="true" @bind-Match="_match" />

@code {
    private IReadOnlyList<string> _permissions = [];
    private PermissionMatch _match;
}
```