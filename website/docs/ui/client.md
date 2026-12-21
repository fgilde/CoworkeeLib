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

The admin pages of the library sit in groups below **Administration**: `NavigationGroups.Identity` (users, roles, groups, custom permissions, applications, scopes, API keys), `NavigationGroups.System` (settings, mail settings, services, tenants, editions, backups), `NavigationGroups.Communication` (mail templates, mail log), `NavigationGroups.Localization` (languages, translations) `NavigationGroups.Monitoring` (audit log, security log, request log, AI tool calls) and `NavigationGroups.UserInterface` (themes, header). The top level group `NavigationGroups.Api` (**API**) holds the entries for developers: overview, reference, SDKs, API keys, webhooks, MCP and web components (see [the navigation group API](../web/http-api.md#the-navigation-group-api)). Nested groups sort within their top level group, which keeps the place `OrderGroup` gives it.

The menu is a `MudExTreeView`: groups are nodes, the filter box highlights matches and opens their groups, and the view can switch between tree, list and flat list. Pinned, the drawer stays as an icon strip under the app bar and the menu button widens it; unpinned, it opens as an overlay and hides again. Whether one group or several stay open is a second toggle. Both choices are stored in the browser.

Entries with `HostOnly: true` serve the whole installation and show only to users of the system tenant; the library marks Tenants, Editions, Applications, Scopes, Services and Backups that way, and the settings page shows its typed tabs and the System tab only there. The client knows the tenant from `/bff/user` (`SystemTenant`, from the `system_tenant` claim of the auth server); sign-ins from before that claim show everything as before.

For pure UI cases an entry can decide itself: `Visible: sp => sp.GetRequiredService<MyTips>().HasAnyAsync()` hides it when the callback answers false. The menu and the command palette ask it whenever they build (after sign-in, permission and feature changes), so keep it cheap and cache what it loads. It only hides; when the server must agree, use a [computed permission](../security/permissions.md#computed-permissions) instead.

![Collapsed navigation](../assets/screenshots/mini-drawer.png){ .shot }

### Navigation editor

Under *Administration → User interface → Navigation* (`/admin/navigation`, same permission as the header page) an administrator arranges the menu without code. The editor is a tree as the menu shows it (`MudExTreeEdit` of MudBlazor.Extensions): **sections** (the menu's groups) are its folders, nested sections their sub-folders, every link the contributors provide and every own entry a leaf with its icon, title, address, *Visible for* summary, a sign for a hidden link and the open-in-new sign. Links and sections are dragged into their order, into a section or out of it; Ctrl and the arrow keys move the focused one (Ctrl+↑ and Ctrl+↓ among its neighbours, Ctrl+→ a section into the section above it, Ctrl+← out of its section), and the menu of each node does the same (*Move up*, *Move down*, *Indent*, *Outdent*, *Move to the top level*, *Move into* with every section as a submenu; the last two also for links) besides *Edit…* (title and icon; for an own link also the address and how it opens, see [How an entry opens](#how-an-entry-opens)), *Visible for…* (permissions and identity groups, the same sheet as in the header) and *Hide*/*Show*. A hidden link keeps its section and place and only leaves the menu; contributed links can only be hidden, own entries are deleted (*Delete*, or the Delete key). A section is deleted only when it holds no sub-section and no link that shows; links hidden in it move up to its parent. As in the menu, the links of a section stay before its sub-sections. *Add section*, *Add link* (any address) and *Add entry* (a report, a CMS page or another target of a module, each with who may open it under its title) add into the selected section; a new section gets a name not yet used beside it. *Expand all* and *Collapse all* sit above the tree. Menus close before their dialogs open. *Save* stores the tree, *Discard changes* goes back to the stored one, *Reset to defaults* asks first and then puts the default tree in the editor (*Save* stores it as an empty setting); the three sit in a bar that sticks to the bottom of the window while the tree scrolls. When another administrator saves, the page shows it at once, unless it holds unsaved changes; while an *Edit…* or *Visible for…* dialog is open it waits and shows the save when the dialog closes. A save keeps what this client does not know: rows of links whose module is missing from this client build stay at their place, and properties of a row a newer version wrote stay with it, also when the row was stored under a link's former address (`FormerHrefs`). A contributed link that is not available in this app at all (no module of the app defines its permission or its feature) shows greyed with *Not available*; it can still be moved and hidden, so its place is ready when the module comes back. The navigation is the installation's, so the mark never depends on the administrator's tenant (its feature values) or on a link's own `Visible` check for him. The editor says *section* for the menu's groups; *group* always means an identity group. Like the header page, the editor opens only for users of the system tenant (`HostOnly`): the setting is global.

Visible for only narrows: a link keeps its permission, feature, `HostOnly` and `Visible` checks, a report entry shows only to users who can open the report, and an emptied section does not show. Hiding is cosmetic, pages and APIs keep their own checks. Home stays first and is not configurable. A saved navigation reaches every signed-in user at once. The groups of *Visible for* are groups of the tenant the setting is evaluated in: in an installation with several tenants a group limit hides the entry in every other tenant. The [command palette](command-palette.md) lists the same entries the user sees in the menu (`VisibleNavigation`), and both the palette and the assistant's *navigate* open an entry as the menu does (see [How an entry opens](#how-an-entry-opens)); the assistant's page list still names the contributed links as the code declares them.

The arrangement is the global setting `Navigation.Items`, a JSON list in menu order. A row without `key` is a section row (`section` is its path, `A/B` nests; `title` its display name), a row with `key` places a link: the `key` of a link is its `Href`, own entries use `link:<n>` (with `href`) or `kind:id` such as `report:7` (with `target`). The `href` of an own link is a relative address (`/docs`) or one starting with `http://` or `https://`; a row with any other address (`javascript:`, `data:`, `//host`) is ignored. A link row without `section` sits at the top level. A section row needs `section`, a link row `key`; everything else is optional. Icons (here, in the header and on CMS pages, `NavIcons.Safe`) are one of: a MudBlazor icon string (plain SVG shapes); the name of a Material icon, drawn as its SVG (`HelpOutline` in the library's outlined style, `Filled.Help`, `Rounded.Help`, `Sharp.Help`, `TwoTone.Help`, also `Icons.Material.Filled.Help`; case does not matter); or icon font classes with a hyphen or a space (`fas fa-home`, `bi-house`). A single word that names no Material icon gets the default icon, as does other markup:

```json
[
  {"section": "Insights", "icon": "..."},
  {"key": "/shipments", "section": "Shipping", "title": "Shipments", "hidden": false,
   "permissions": ["Shipping.Shipments.View"], "match": "Any", "groups": ["<group id>"]},
  {"key": "report:7", "target": "report:7", "section": "Insights", "title": "Volumes 2026"},
  {"key": "link:2", "href": "https://example.com", "openMode": "InLayout", "title": "Help"}
]
```

`openMode` (`Default`, `InLayout`, `Standalone`; left out: `Default`) is how a row's entry opens, for contributed links, targets and own links alike. Rows saved before it with `"newTab": true` read as `Standalone`; the next save writes `openMode` only.

Links the list does not name keep their place from code and follow their default neighbour; names of links that are gone are ignored; contributed links on the same address are one entry (the first wins); an empty or invalid setting is the navigation from code. The code-level `NavigationMenuOptions` (`Place`, `Hide`, `OrderGroup`, `IconForGroup`) stay the defaults the setting starts from, so an app keeps declaring its menu in code and administrators only deviate from it.

A module adds its own kinds of entries (the reporting client does it for `report`, the [CMS client](../modules/cms.md#navigation-header-and-footer) for `page`; each kind is registered once) with an `INavigationTargetProvider`: the kind, what the administrator may pick, which of given ids the current user may open, the address of an id, and an event when that changes (a report shared or deleted). `OpenMode(id)` is how an entry of the target opens by default (a default interface method: in the layout); it is asked after `PickableAsync` or `OpenableAsync`, so a provider answers from what it loaded and raises `Changed` when it changes. Navigation and header both use all registered providers; `Access` is a read-only text of who may open a target, shown in *Visible for…*, and null means everyone who may use the module.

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

Every entry has an open mode (`NavOpenMode`): *Default*, *In the layout* or *In a new tab*, chosen under *Opens* in the entry's edit dialog. *Default* shows what it resolves to, e.g. *Default (in the layout)*, and follows the target:

| Entry | Default |
|---|---|
| a page of the app | in the layout |
| a contributed link | as the code declares it (`new CoworkeeNavItem(..., OpenMode: NavOpenMode.Standalone)`); without a declaration like an own link, by its address; the library's *Reference* (API) and *Workflow designer* open in a new tab |
| a target of a module | as its provider says (`INavigationTargetProvider.OpenMode(id)`, in the layout unless the provider overrides it): a [CMS page without the app's layout](../modules/cms.md#without-layout) opens in a new tab and follows the page when it changes |
| an own link | to another site (`https://…`) in a new tab, to a page of the app (`/docs`) in the layout |

*In a new tab* opens the entry in a new tab (`noopener`), and the menu shows a small open-in-new sign at the end of the entry, in the tree, the mini strip and its section menus. A page of the app opens with `embed=1` (its other query parameters kept), so it shows [without app bar, navigation and footer](#embedded-pages); a page of the server (`ForceLoad`) and another site open as they are.

*In the layout* goes to a page of the app as usual. A page of the server or another site shows in a frame inside the layout, on the page `/view?entry=<key>` (page key `view`), with the entry's icon and title and *Open in a new tab* at the top right. The page takes only the entry's key from the address and shows what that entry of the navigation the current user sees points to; an entry he may not see (*Visible for*, permissions, a target he may not open), an unknown key and an entry that does not open in the layout show *This entry of the navigation does not exist, or you may not open it.* No address from the query string is ever framed. The frame gets the sandbox of the embed widget (`allow-scripts allow-same-origin allow-popups allow-forms`; another site also no referrer); only a contributed page of the app's own server runs without one, so the API reference keeps working. Own links are always sandboxed, also on the app's origin. The page follows the navigation: a changed or removed entry updates it at once. Like every page of the library it moves with `Pages.Replace("view", "/frame")`; with `Pages.Disable("view")` such entries open as they are, in the same tab.

Another site shows in the frame only when it allows it (`X-Frame-Options`, `frame-ancestors` of its Content-Security-Policy); the edit dialog says so when such a link opens in the layout. The content security policy of the app's pages must allow it too: `UseCoworkeeSecurityHeaders` adds to `frame-src` of the app's pages for signed-in users the origins of the entries the administrator set to show another site in the layout, own links, contributed links and own items of the app bar (see [Security headers of the web app](../security/authentication.md#security-headers-of-the-web-app)). A contributed link the code declares in the layout gets its origin from the app: add it to `Coworkee:Bff:SecurityHeaders:Sources` (`frame-src`). A page loaded before the change keeps its earlier policy: when the browser blocks the frame (or it does not load within 15 seconds), the frame page says so and offers *Reload* and *Open in a new tab*.

Own items of the app bar follow the same rules (see [App bar](#app-bar)), and so do the [command palette](command-palette.md), the assistant's *navigate* and the [footer](#footer): an entry for a new tab opens there, another site or a page of the server in the layout on the frame page. The assistant answers after the click that asked, so the browser may block its new tab as a popup: the current page then stays as it is, and the assistant's note in the chat is a link *Open … in a new tab* that opens the entry on the user's click. The assistant only opens pages of the app this way; another site never opens from its answer. When the frame page goes to another entry, a hint that the browser blocked the previous frame goes with it.

![The edit dialog of a navigation link with its open mode, and the open-in-new sign at the entries that open in a new tab](../assets/screenshots/nav-open-mode-light.webp){ .shot loading=lazy }

![Another site in the layout on the frame page, with Open in a new tab](../assets/screenshots/nav-open-mode-frame-dark.webp){ .shot loading=lazy }

![The navigation editor as a tree: sections with their links, the menu of a link with Move into, the save bar at the bottom of the window](../assets/screenshots/nav-tree-editor-light.webp){ .shot loading=lazy }

![Links whose module is not part of this app marked Not available, and the Add entry menu with a report and CMS pages, each with who may open it](../assets/screenshots/cms-nav-add-entry-dark.webp){ .shot loading=lazy }

## App bar

The app bar shows the search button of the [command palette](command-palette.md) (Ctrl+K), the theme menu, right to left switch, dark mode, notifications, user menu, *Open in a new tab without layout* (id `standalone`: the current page with `embed=1` in a new tab, on the frame page the framed page itself; a page without layout has no app bar, so it never shows there) and the about dialog; on phones the secondary entries share one menu, see [Phones, installable app and push](phones-and-pwa.md). Add your own components:

```csharp
internal sealed class LanguageBar : IAppBarContributor
{
    public IEnumerable<AppBarItem> Items => [new AppBarItem(typeof(LanguageSwitch), Order: 10, Id: "language-switch", Title: "Language switch")];
}
```

App items sit between the search and the language menu, ordered by `Order`. `Id` is the item's key in the header configuration (the component's type name when left out; keep it stable), `Title` its name on the admin page.

### Managed header

Under *Administration → User interface → Header* (`/admin/header`, `Settings.Manage`, system tenant only) an administrator first picks the edge of the window the app bar sits on (top, right, bottom or left; left and right are narrow columns of icons) and, if wanted, a second app bar at another edge; a small picture of the window shows the result. Then every item of the bars, the library's and the apps', goes to a bar, its overflow menu (⋮) or nowhere. The items are a tree (`MudExTreeEdit`) whose folders are the fixed areas (*App bar*, *More menu of the app bar*, the same for the second bar, *Hidden*): an item is dragged within or between them, moved with Ctrl and the arrow keys, or with its menu (*Move up*, *Move down*, an area, *Edit…*, *Visible for…*). Only spacers and own items are deleted; the areas stay in place. Menus close before their dialogs open, and another administrator's save shows at once unless the page holds unsaved changes (while a dialog is open, after it closes). Deleting an own item also deletes its *Visible for*. Properties of an item a newer version stored (`HeaderItemSetting.Extra`) stay with it through a save. *Visible for…* opens a sheet from the right that limits the item to users with permissions: with several, either any or all of them are needed. Without permissions everyone sees it; the restriction comes on top of an item's own rules (notifications and assistant still need a signed-in user), and it follows changes of the user's permissions at once. The account menu always stays in one of the bars and visible to everyone. *Reset to defaults* asks first and then goes back to one bar at the top with the built-in order (stored with *Save*); it sits with *Discard changes* and *Save* in a bar at the bottom of the window that stays in view while the list scrolls.

![The app bar editor: the areas of the bars as a tree, a second bar at the right, the save bar at the bottom of the window](../assets/screenshots/header-tree-editor-dark.webp){ .shot loading=lazy }

The edges are the global settings `Header.Position` and `Header.SecondPosition` (`Top`, `Bottom`, `Left`, `Right`; no second position, no second bar); the items are the global setting `Header.Items`, a JSON list in bar order with the placements `Bar`, `Overflow`, `SecondBar`, `SecondOverflow` and `Hidden` (without a second bar its items stay in the first):

```json
[{"id":"search","placement":"Bar"},{"id":"about","placement":"Overflow","permissions":["Settings.Manage","Audit.View"],"match":"All"},{"id":"rtl","placement":"Hidden"}]
```

`permissions` and `match` (`Any`, the default, or `All`) are optional; values saved without them keep working.

*Visible for…* also takes identity groups: the item then shows only to members of one of the chosen groups or of one of their sub-groups (a member of a child group of *Liebherr (Global)* sees what is limited to *Liebherr (Global)*). With permissions and groups both, both must pass. This does not depend on the setting *A membership includes the sub-groups*, which is about data reach. It only narrows: it never shows what the item's own rules hide, and it never replaces the checks of the page or API behind it. The client learns the user's groups and their ancestors from `GET /api/v1/identity/groups/mine/lineage` (`GroupLineage`, scoped, reloads on the identity signals). `groups` is optional in the JSON like `permissions`: `{"id":"about","placement":"Bar","groups":["<group id>"]}`.

*Add entry* and *Add link* put own entries into the bars: a report, a CMS page or another target of a module (the menu shows who may open it under its title), or any address (internal or external) as an icon button with a tooltip, in an overflow menu as a menu entry. *Edit…* in an item's menu changes its title, icon, address and how it opens, by the rules of the navigation ([How an entry opens](#how-an-entry-opens)): another site by default in a new tab, a page of the app in the layout, a target as its provider says; an item for a new tab shows the open-in-new sign, and one that shows another site in the layout goes to the frame page with the key `header:<id>`. They are items with the ids `report:<id>` and `link:<n>` and a `link` object in `Header.Items`, e.g. `{"id":"link:1","placement":"Bar","link":{"title":"Help","icon":"...","href":"https://example.com","openMode":"Standalone"}}` or `"link":{"title":"Volumes","icon":"...","target":"report:7"}`. A report item shows only to users who can open the report; *Visible for…* narrows that further and shows the report's own sharing read-only above the choice. The address of a link is relative or http(s), as in the navigation, and its icon a MudBlazor icon string or an icon font name; a link with another address does not show, other icon markup falls back to the link icon.

The library's ids are `search`, `language`, `theme`, `rtl`, `dark-mode`, `notifications`, `role`, `user`, `assistant` and `about`; `role` is the switch of the [active role](../modules/realtime.md#active-role), shown to users with several roles. Items the list does not name (an app added later) appear after the item before them in the default order; names of items that are gone are ignored; an invalid value falls back to the default header. Saved values reach open pages at once. Hidden or in the overflow menu, the search keeps Ctrl+K. *Add spacer* puts a spacer into the first bar; dragged to its place it pushes the items after it to the other end of the bar, so items can sit at the far left and the far right (at the top and the bottom of a side bar). A bar may have several, in an overflow menu a spacer is a line, and the menu of a spacer removes it. Without a spacer a bar across the window keeps its items at its end, after the app's name, and a side bar at its top. Spacers are entries of `Header.Items` with the ids `spacer`, `spacer-2` and so on. Menus open away from the edge of their bar and from the end of the bar their item sits at: below an item at the start of a top bar from its left edge, at the end from its right edge, upwards from a bottom bar and sideways from a side bar. They are told by `HeaderMenuOrigins`, which the bar cascades to every item; an app's item with a menu of its own reads it as `[CascadingParameter] HeaderMenuOrigins? Origins` and uses `Origins.Anchor` and `Origins.Transform`. Tooltips of a side bar open beside the icon, away from the edge (below on bars at the top and bottom); an app's item with a tooltip sets `Placement="@Origins.Tooltip"`. The floating assistant and the chat dock keep clear of side and bottom bars. In a right-to-left layout everything mirrors: a bar at the left edge sits at the right and its menus open to the left. On phones there is one bar at the top: language, theme, direction, colour mode and about still fold into the overflow menu, the second bar's items join it. Without a bar across the top, or with the theme option `NavBesideAppBar`, the navigation carries the app's name and the menu button in its head.

The same page sets where the [assistant](../modules/ai.md#where-the-assistant-shows) shows.

The user menu holds *My profile*, *My settings*, *Password and security* (the account pages of the auth server), *Install app* while the browser offers it, and *Sign out*. While someone is [signed in as another user](../features/identity.md#log-in-as-another-user), the app bar shows *Impersonated by …* and the menu *Back to my account*.

![About dialog](../assets/screenshots/about.png){ .shot }

## Footer

`CoworkeeLayout` shows a footer below every page when a module has links for it, also for visitors who are not signed in; without links nothing is rendered. A module contributes with an `IFooterContributor` (scoped): its links for the current user and an event when they change. The footer orders the links of all contributors by `FooterLink.Order`, then title; a contributor that fails leaves only its own links out, and when links change twice in quick succession the newest answer wins. On a short page the footer sits at the bottom of the window: the main content (`.cw-main`) is a flex column at least as high as the window and the page (`.cw-page`) takes the room; a bare page keeps its plain layout. The [CMS pages](../modules/cms.md#navigation-header-and-footer) contribute the pages marked *Link in the footer*. `FooterLink.OpenMode` follows the rules of the navigation ([How an entry opens](#how-an-entry-opens)): *Default* opens another site in a new tab and a page of the app in place, `Standalone` a page of the app with `embed=1` in a new tab, `InLayout` in place; another site in the layout shows on the frame page with the key `footer:<address>`, which takes it only from the footer links the current user sees. Footer links come from code in the browser, so the server cannot add their origins to `frame-src` itself: add each such site to `Coworkee:Bff:SecurityHeaders:Sources` (`frame-src`), otherwise the frame page says the browser blocked it. A CMS page without the app's layout opens in a new tab. Links written with `NewTab = true` read as `Standalone` (obsolete).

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

Every dialog of the library takes its options (`DialogOptionsEx` of MudBlazor.Extensions) from one place, `DialogOptionsContributor`, by kind (`DialogPart`):

| Part | Used for | Library default |
|---|---|---|
| `SideSheet` | edit forms (`ShowEditAsync`), `ShowSideSheetAsync`, file preview, history | full height, slides in from the side the user clicked on |
| `RightSheet` | about dialog, version history, mail preview | narrow, full height, slides in from the right |
| `Small` | confirmations (`ConfirmAsync`) and other small centered dialogs | flips in |
| `Fullscreen` | code editor | whole screen |
| `Progress` | export progress | cannot be closed |
| `ListItem` | an item of a list in a settings form | resizable, draggable |

An app changes parts by deriving from the contributor and registering it (the template has an empty `MyAppDialogOptions`):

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

Each method returns a new instance. Own dialogs get the same options with `EditDialogExtensions.Small()`, `RightSheet()`, `await SideSheetAsync()` or `CoworkeeDialogOptions.For(DialogPart.X)`.

### Dialog options for administrators

With `public override bool AdminEditable => true;` the navigation gets *Administration → User interface → Dialog options* (`/admin/dialog-options`, `Settings.Manage`, system tenant only): one tab per part with all options in an object editor, *Preview* to open a dialog with them and *Reset to the app's options*. Only parts that differ from the app are saved, in the global setting `Dialogs.Options` (JSON per part, e.g. `{"Small":{"maxWidth":"Large"}}`); a saved part replaces the app's part as a whole, and a side sheet still opens on the clicked side. Saved values reach open pages at once. Without `AdminEditable` (the default) the page is not listed and the setting is ignored.

### Local copies for administrators

Apps with [client entities](client-entities.md) get *Administration → System → Data types* (`/admin/local-copies`, page key `local-copies`, `Settings.Manage`, system tenant only): every entity set that could have a copy in the browser, with copy (server only, memory, SQLite), row limit, batch, parallel pages, refresh interval and default mode, each with what decided it, editable per set and reset to the code. See [Change it at runtime](client-entities.md#change-it-at-runtime-the-page-local-copies).

## Head script

With `AddCoworkeeHeadScript()` on the server, administrators keep a script such as a tag manager in a setting ([Settings](../modules/settings.md#head-script)), and `CoworkeeLayout` puts it into the page; the client needs nothing. Once the app has started (theme and client settings loaded) and when `HeadScript.Enabled` is on and `HeadScript.Value` is not empty, the layout hands the HTML to `coworkee.js` once per page load:

- inline JavaScript (`<script>` without `src`, without a type or of a JavaScript type) runs in the global scope through `eval`; an error is written to the browser console as a warning and does not stop the app,
- `<script src>` and scripts of other types become new tags in `<head>` with their attributes (`async`, `id`, ...),
- `<noscript>` and `<iframe>` go to the end of `<body>`.

A marker (`<meta name="cw-head-script">`) keeps it to one injection per page load, so a changed script applies after a reload. Pages opened with `?embed=1` get it as well. The script runs after the app has rendered: snippets that rely on `document.write` or `document.currentScript` do not work.

**Content-Security-Policy**: the policy of `UseCoworkeeSecurityHeaders` allows no inline script, but `'unsafe-eval'` (Blazor's libraries need it), which is why inline code runs through `eval`. A script loaded from another host (`https://www.googletagmanager.com`) needs that host in `script-src`, and whatever it sends or shows needs `connect-src`, `img-src` or `frame-src`: `Coworkee:Bff:SecurityHeaders:Sources`, see [security headers of the web app](../security/authentication.md#security-headers-of-the-web-app). An own policy without `'unsafe-eval'` runs no inline head script.

## Embedded pages

`?embed=1` on the first address shows only the page: no app bar, menu or assistant, less padding. Windows of another client use it, for example [pages of the web app in AirWorks](../web/airworks.md#pages-of-the-web-app-embedapp). The layout keeps the mode while the user navigates inside the frame.

A page asks for the same itself through the scoped `LayoutState`: `SetBare(true)` hides app bar, navigation, footer and assistant until the user goes to another page (another query on the same page keeps it); a CMS page without layout does this.

```csharp
[Inject] private LayoutState Layout { get; set; } = null!;

protected override void OnParametersSet() => Layout.SetBare(true);   // only this page, without the chrome
```

A page that knows only after a load whether it wants the layout (a CMS page asks the server) carries `[LayoutAfterLoad]` (a page of the app or of the library; what counts is the page the router renders at the address). When the app starts on it, the layout shows only the page until it calls `SetBare`: a page without layout never starts the app bar and navigation, nor their loads. Reached later inside the app, the chrome stays until the page decides.

Signed out (a public CMS page), the layout asks the server nothing that needs a sign-in: no client settings, no themes to choose from, no permissions (`PermissionStore` answers none), no groups (`GroupScopeState`) and no realtime hub (`RealtimeClient` neither connects nor retries; signing in loads the app anew). The organisation's theme (`/api/v1/themes/current`) and the anonymous reads of a page still load, so a public page keeps the tenant's look.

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

Bodies go out and come back with `CoworkeeJson.Web`: enums are written by name and read from names or numbers, as the API's minimal APIs accept and send them (see [OData from the Blazor client](../web/odata.md#from-the-blazor-client)). An own controller (MVC) of the app reads names in a body only when its `JsonOptions` have a `JsonStringEnumConverter`.

`Snackbar.RunAsync(() => api.SaveAsync(...), "Saved")` runs a call and shows success or the validation messages of a failure.

The message of an `ApiException` is readable as it is: the validation messages (`errors`), else the problem's `title`, else its `code`, else the status (*Request failed with status 413.*). A component that shows only `exception.Message`, like the error line of `MudExFileManager`, names the rule that refused the call, for example *The file is larger than 10 MB.* instead of *validation*. `Code`, `Errors`, `Title` and `Status` stay for code that decides by them.

## Current user

`ClientUser.From(user)` reads the signed-in user from a `ClaimsPrincipal` (`IsAuthenticated`, `UserId`, `TenantId`, `Email`, `DisplayName`); with the cascading authentication state that is all a page needs. Services and pages without it inject the scoped `CurrentUserInfo` (registered by `AddCoworkeeClient`):

```csharp
var me = await currentUser.GetAsync();
if (me.UserId is { } userId) { ... }
currentUser.Changed += user => ...; // sign-in, sign-out, permission reissue
```

Do not parse the `sub` claim yourself.

## People

`UserAvatar` shows a user's picture or initials with the presence dot (`ShowPresence`), `UserCard` picture and name with an optional second line. For other people the avatar opens a menu with *Chat* and *Profile* when the user may chat; set `OfferChat="false"` where it sits in something that reacts to clicks. Both load in batches and update for everyone the moment someone changes name or picture on the profile page (`tenant:users` realtime topic). Without an uploaded picture the avatar shows the user's [Gravatar](https://gravatar.com), if there is one, else the initials. The server puts the SHA-256 of the trimmed, lower-case email address into the user card (`UserCardDto.GravatarHash`, none for users with a picture) and the browser loads `https://gravatar.com/avatar/{hash}?s=256&d=404`; a 404 keeps the initials. So gravatar.com learns that hash and the viewer's IP address. The setting `Theme.Gravatar` (*Gravatar pictures*, on by default; system, tenant or user, see [Theming](../modules/theming.md#settings-permission-and-endpoints)) switches it off: then no browser asks gravatar.com, and open pages follow the change at once.

![Profile page](../assets/screenshots/profile.png){ .shot }

```razor
<UserCard UserId="entry.ActorId">@entry.CreatedAt.ToString("g")</UserCard>
<UserAvatar UserId="message.FromUserId" Size="Size.Small" ShowTooltip="true" />
```

## Places the assistant can show

The [assistant](../modules/ai.md#guiding-the-user) shows the user where things are with a coach mark (`highlight`). The layout marks its places: menu entries and groups (`data-nav`, `data-nav-group`; the drawer and the groups above an entry open first), app bar items (`appbar:<id>`), the tab hosts of settings, account and user detail (`data-guide-tabs`, tab buttons `cw-guide-tab-<tab>`), every settings field (`setting:<tab>:<name>`, the tab being the section of an app setting, `system`, `tenant` or `user`) and the *New* buttons of the admin pages (`action:<page>:new`). Mark your own with `GuideAnchor`; it renders `display: contents` and keeps the layout:

```razor
<GuideAnchor Key="action:orders:import" Label="@L["Import orders"]">
    <MudButton OnClick="ImportAsync">@L["Import"]</MudButton>
</GuideAnchor>
```

`SettingsFormRules.Apply(meta, anchorOf)` marks the fields of a settings form of your own.

## Account page

`/profile` holds the tabs Profile (picture, name, phone, address), Security, Notifications, Settings and Privacy (keys `security`, `notifications`, `settings`, `privacy`); `/profile/{key}` opens one directly. Register a `ProfileTab` to add your own:

```csharp
builder.Services.AddSingleton(new ProfileTab("Documents", "documents", typeof(MyDocuments), DocumentPermissions.Documents.View));
```

## Building blocks

| Component | Use |
|---|---|
| `PageHeader` | title, description, actions on the right; sets the browser title. Pass text keys (`Title="Brands"`), it translates them itself; so does `CreateText` of `CoworkeeDataTable` |
| `StickyMergeTabs` | wraps a `<MudTabs>`: its tab bar sticks at `--cw-sticky-top` (below the top app bar, at the very top when the header sits left, right or at the bottom, plus the notch of a phone) with the surface as background and a shadow while stuck. Once a sticky `MudExObjectEditForm` toolbar of the open panel reaches the same line, the tabs shrink to their width and sit at the start of the toolbar, as high as it, which leaves them their room; on phones only that toolbar sticks. Content of the tab bar (`<Header>` of `MudTabs`, e.g. a save bar) sticks with it |
| `StickyActions` | the save, discard and reset buttons of a long settings page in a toolbar that sticks to the bottom of the window (`Label` names it for screen readers, `Class` adds classes): `<StickyActions Label="@L["Actions"]"><MudButton …>@L["Save"]</MudButton></StickyActions>`. The navigation and header editors and the AI, mail, dialog and webhook settings pages use it |
| `SettingField` | one setting of a `SettingsModel` as a control of its type for pages that arrange settings by hand: switch, number with `Unit`, `Min` and `Max`, select (`ChoiceLabels`), text. Renders nothing when the app defines no such setting for the scope; a value the host fixes shows read-only with the hint why |
| `PermissionGate`, `PermissionView` | render content only with a permission |
| `PermissionPicker` | picks permissions, see below |
| `FeatureGate` | renders content only while a bool feature is on (`Disabled` for the other case) |
| `GroupScopePicker` | lets users narrow lists to some of their groups, see [group tree and scope](../features/identity.md#group-tree-and-scope) |
| `RealtimeSubscription` | calls back when the server publishes on a topic, e.g. `type:Brand` |
| `EntityWatch` | keeps a detail page in step with its entry, goes back when it is deleted |
| `NotAllowed` | what the router shows instead of a forbidden page, with a switch to a role that grants it |
| `ActiveRoleMenu` | the header item `role`: the [active role](../modules/realtime.md#active-role) (`Nested` in the overflow menu) |
| `CoworkeeDataTable<T>` | [data tables](data-table.md) |
| `ShowEditAsync` | edit dialog generated from a model |
| `AuditTimeline`, `VersionHistory` | change history of an entity |
| `ResourcePermissionsPanel` | grants on a single resource |
| `LocalizedTextField` | a text per language in one input, see below |
| `FormulaField`, `FormulaFieldExplorer` | a formula with completion, checks and a field explorer, see [formulas](../modules/dynamic-entities.md#formulas) |

### Texts in several languages

`LocalizedTextField` (`Coworkee.Client.Blazor.Components.Fields`) edits a text per language (`IReadOnlyDictionary<string, string>`, a language without text has no entry) in one input. It shows the language of the UI first; the flag button at its start opens the app's languages with a mark for those that have a text, the row of flags below switches between them (a dot: no text yet), and an empty language shows the text that stands in for it (English, else the first one) greyed as placeholder. Where the app has a translation service (*Settings → Translation*), the menu offers *Translate the missing ones* (`POST /api/v1/localization/translate`, for users with `Localization.Translate`, into the languages of the app, under the rate limit policy `ai`). `Lines` > 1 makes it a growing multi-line input; `Required` asks for at least one language.

```razor
<LocalizedTextField @bind-Value="_titles" Label="@L["Title"]" Required="true" />
<LocalizedTextField @bind-Value="_descriptions" Label="@L["Description"]" Lines="3" MaxLength="2000" />
```

![One input for the title in every language: the flag menu with marks for the filled languages, the chips below](../assets/screenshots/localized-text-field-light.webp){ .shot loading=lazy }

### Permission picker

`PermissionPicker` lists the permission definitions of the server (`GetPermissionDefinitionsAsync`, the same the role page shows, custom ones included) by group with their display names and a search; the chosen ones show as removable chips, permissions that no longer exist by their name. With `ShowMatch` and two or more chosen it also asks whether any or all of them are needed. `PermissionStore.HasAsync(permissions, match)` checks such a choice for the signed-in user.

```razor
<PermissionPicker @bind-Value="_permissions" ShowMatch="true" @bind-Match="_match" />

@code {
    private IReadOnlyList<string> _permissions = [];
    private PermissionMatch _match;
}
```