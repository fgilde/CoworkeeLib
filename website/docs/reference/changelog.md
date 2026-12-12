# Changelog

Changes that need action in apps built on Coworkee. Newest first.

## 0.1.55 (2026-12-12)

- Web components: the files of the widgets app (`/widgets/_framework/…`, `/_content/…`, `MapStaticAssets` on the API) carry `Access-Control-Allow-Origin: *` on every answer, also to a request without `Origin`; CORS added it only when the request named an origin. The browser keeps a fingerprinted file for a year and hands its copy to every page of the same site. Where the web app and the API are sister domains of one site (Azure Container Apps), the developer portal's external preview loaded the runtime same-origin, without the header, and the *As me* preview (`/bff/widgets/frame`, the web app's origin) then got that copy and refused it: the runtime never started and the component kept its skeleton. No action needed; update the packages. Browsers that cached the files before keep those copies for a year, so the *As me* frame (`cw.config.bff`) loads the runtime's files under addresses of their own (`?cw-cors=1`, through `loadBootResource`): nobody has to clear a cache. Foreign sites have caches of their own and keep the plain addresses. See [Web components](../web/web-components.md#endpoints).

## 0.1.54 (2026-12-11)

- MudBlazor.Extensions 9.14.6: the navigation and header editors (`MudExTreeEdit`) are a tree for screen readers in every view mode: `role="tree"`, nodes as `treeitem` with `aria-expanded` (the real open state), `aria-selected`, `aria-level` and their position; Right opens a section or moves to its first entry, Left closes it or moves to its parent. No action needed.
- Web components inside the app (CMS pages, `AddCoworkeeCmsWidgets`): a component that asked for the captcha (`CaptchaTokenAsync`) failed with `JSException: The value 'cw._captcha' is not a function`, and the page showed *The web component <…> failed* instead of it. `cw-bus.js` had only the event bus of the loader. The captcha dialog and the proof-of-work solver now live in one file, `Coworkee.Widgets/wwwroot/cw-captcha.js`: `cw-bus.js` imports it on the first captcha (dark mode from the app's background, the language the component shows), and the API serves `cw.js` with it inlined, so foreign sites still load one classic script. `CaptchaTokenAsync` passes the component's language to `cw._captcha`. A test checks that every `cw.` function the widgets call exists in `cw.js` and, outside the loader-only classes, in `cw-bus.js`. No action needed; update the packages. See [CMS pages](../modules/cms.md).
- Tests: the bUnit tests of the client, reporting and client entities click in dialogs and popovers with the find and the click in one turn of the renderer (`dialogs.InvokeAsync(() => dialogs.Find(...).ClickAsync(...))`; after `WaitForElement` the element is found again inside it). A dialog or popover that rendered again between the two removed the button's handler, and the click failed with `UnknownEventHandlerIdException` now and then (as `EditorTranslationTests.Removing_a_translation_saves_the_page_without_it` in the 0.1.53 release run). Same for the save clicks of the CMS translation tests. No action needed; app tests that click in dialogs right after they open do the same.
- PWA: the service worker handles only page loads of the window (`request.destination === 'document'`), no longer frames. Its own fetch of a frame dropped the browser's `Sec-Fetch-Dest: iframe`, so the developer portal's *As me* preview (`/bff/widgets/frame`) got 400 and Chrome showed `ERR_INVALID_RESPONSE` in apps with the PWA. No action needed; open pages pick up the new worker after the update prompt. See [Phones and PWA](../ui/phones-and-pwa.md).
- New component `StickyActions`: a toolbar that keeps a page's save, discard and reset buttons at the bottom of the window while a long editor scrolls. The navigation and header editors and the AI, mail, dialog and webhook settings pages use it, so *Save* no longer scrolls out of view (the buttons keep their `data-testid`). See [Building blocks](../ui/client.md#building-blocks).
- CMS: the visual mode of the page editor keeps the layout of a designed page. Containers (`div`, `section`, `header`, `footer`, `nav`, `main`, `article`, `aside`, `figure`, `blockquote`), lists, inline elements and images stay elements with their classes, `role`, `aria-*` and other attributes, so their text is editable in place, and saving after a text change writes the same structure back; before, a page with one root element was one protected chip. Web components, tables, forms, scripts, event handlers and an element with text and blocks side by side stay chips; a page that would be a single chip opens in Source with a hint. The editor shows the content with the page's styles. `MailBodyEditor` with `Placeholders="false"` runs this layout mode on TipTap (new `TiptapLayoutModule`, `tiptap-layout.js`), also when `Editors.RichTextEditor` is Quill, and has the new parameter `ContentClass`; `MailMentionHtml.ToMentions` and `MailVisualMode.Allowed` take `layout`. Mail templates are unchanged. No action needed. See [CMS pages](../modules/cms.md#writing-pages).
- CMS visual editor: the toolbar's list buttons work on lists kept as written (the same button takes an item out, the other one switches `ul`/`ol` with the list's attributes) and the link button edits or removes a kept link's address (keeping class and the other attributes); two equal spans side by side stay two instead of merging. Formatting whitespace between tags is still not kept, tables and `data:` images stay chips.

## 0.1.53 (2026-12-11)

- CMS pages keep `class` on all allowed elements (only tokens of letters, digits, `-`, `_` and `:`; other tokens are dropped), `role` and `aria-*`, so an app's CSS can style page content and pages stay accessible. `id`, `name`, `data-*`, `style` rules and event handlers stay removed as before. No action needed; pages that used classes before lost them on render and show them now. See [CMS pages](../modules/cms.md#rendering-and-sanitizing).
- **Security:** publishable keys are checked against the publishable-key rules (`PublishableDeniedGroups`, `PublishableScopes`, view permissions only) on every request, not only when created. A scope a key stored while it was allowed, and that the rules refuse now (a permission moved into a denied group, a group added to the deny list), no longer counts in any permission check. Personal keys are unaffected. Keys created before need no action; they simply lose such scopes. See [API keys](../security/api-keys.md#publishable-keys).
- Web components: `cw-record` has `hide-empty-values` (leaves out fields without a value, label and value), `layout` (`List` as before, `Grid`, `Groups` as expansion panels, `Tabs`) and `groups` (`Group A:Name,Price;Group B:Notes`; the other fields follow as *Other*, without `groups` one group *Details*). The developer portal and the CMS dialog edit `groups` with a builder (name and columns of the set per group): a parameter declares it with `[WidgetFormat(WidgetFormats.ODataGroups + "set")]` (`WidgetFormats.ParseGroups`, `FormatGroups`). New CSS parts `cw-record__grid`, `__groups`, `__group`, `__tabs`, `__tab`. New texts in all 22 language files. See [Web components](../web/web-components.md#record-layouts).
- Navigation: every entry has an open mode (`NavOpenMode`: `Default`, `InLayout`, `Standalone`), chosen under *Opens* in the entry's edit dialog of the navigation editor; it replaces the *New tab* switch of own links. *Default* follows the target and the dialog shows what it resolves to: pages of the app in the layout, contributed links as their code declares (new optional `CoworkeeNavItem.OpenMode`; the API *Reference* and the *Workflow designer* open in a new tab), targets of a module as their provider says (new default interface method `INavigationTargetProvider.OpenMode(id)`; a CMS page without the app's layout opens in a new tab and follows the page live, `CmsVisiblePageDto.WithLayout`), own links to other sites in a new tab. In a new tab, a page of the app opens with `embed=1`, server pages and other sites as they are, and the menu shows a small open-in-new sign at the entry (tree, mini strip, section menus). In the layout, a server page or another site shows in a frame on the new page `/view?entry=<key>` (page key `view`), which takes only the entry's key and shows what that entry of the user's navigation points to, never an address from the query. `UseCoworkeeSecurityHeaders` adds the origins of own links that open another site in the layout to `frame-src` of the pages of signed-in users. The app bar has the new item *Open in a new tab without layout* (`HeaderItems.Standalone`). `Navigation.Items` rows carry `openMode`; rows saved with `"newTab": true` read as `Standalone` and the next save writes `openMode` only. The menu and the frame page share the new `VisibleNavigation` (scoped, registered by `AddCoworkeeClient`); bUnit tests that build the client services by hand register it. `NavEntry.NewTab`, `NavigationEntry.NewTab` and `NavItemSetting.NewTab` are now `OpenMode`. See [How an entry opens](../ui/client.md#how-an-entry-opens).
- Navigation, follow-up: own items of the app bar open by the same rules as the navigation. `HeaderLink.NewTab` is now `HeaderLink.OpenMode` (positional order `Title, Icon, Href, Target, OpenMode`); links saved with `"newTab": true` read as `Standalone`. The header editor has *Edit…* for own items (title, icon, address, how it opens) and shows the open-in-new sign; another site in the layout opens on the frame page with the key `header:<id>`. `NavLinkInput.NewTab` and the dialog's *New tab* switch are gone. `NavigationSettings.FrameSources` takes the app bar's items as a second parameter and also counts contributed links the administrator set in the layout; sources are bare origins (new `NavigationSettings.Origin`: scheme, punycode host, port). Contributed links to another site without a declared open mode now open in a new tab. The command palette lists the navigation the user sees (the administrator's arrangement, own links and targets included) and, like the assistant's *navigate*, opens entries as the menu does. The frame page sandboxes own links also on the app's origin, says when the browser blocked the frame (offering *Reload* and *Open in a new tab*), and the app bar's *Open in a new tab without layout* opens the framed page itself there. `WidgetPreviewFrame` waits on the registered `TimeProvider`. New texts in all 22 language files.
- Navigation editor: a tree (`MudExTreeEdit`, MudBlazor.Extensions 9.14.5) as the menu shows it: sections are folders (nested sections sub-folders), links leaves with icon, title, address, *Visible for* summary, hidden and open-in-new signs. Drag and drop before, after and into a node, Ctrl and the arrow keys, and the node menu (*Move up*, *Move down*, *Indent*, *Outdent*, *Move to the top level*, *Move into* (a submenu of the sections), *Edit…*, *Visible for…*, *Hide*/*Show*, *Delete*). A hidden link keeps its section and place; contributed links are only hidden, own entries deleted; a section goes only without sub-sections and links that show, its hidden links move up. Links stay before sub-sections as in the menu. New links, entries and sections go into the selected section, a new section gets a free name. The stored `Navigation.Items` keep their format. See [Navigation editor](../ui/client.md#navigation-editor).
- Header editor: the items are a tree whose folders are the fixed areas of the bars (drag and drop, Ctrl and the arrow keys, the item's menu with the areas, *Edit…*, *Visible for…*); only spacers and own items are deleted. The tree's own entries are limited to what applies (`Actions`: no indent or outdent in the flat list of an area, no rename or add of the tree's own in either editor); entries a node cannot use are left out instead of greyed (`HideDisallowedActions`). `Header.Items` keeps its format.
- Navigation and header editor: menus close before their dialogs open (*Edit…* and *Visible for…* left the menu open behind the dialog), and another administrator's save shows at once unless the page holds unsaved changes.
- `FooterLink` is `(Title, Href, Order, NavOpenMode OpenMode = Default)` and opens by the rules of the navigation (`FooterLink.Opens`): another site in a new tab, a page of the app in place, `Standalone` a page of the app with `embed=1` in a new tab. `NewTab` stays as an obsolete init-only property that sets `Standalone`; the named constructor argument `NewTab: true` no longer compiles (`coworkee update` rewrites it). A CMS page without the app's layout opens from the footer in a new tab, as from the navigation.
- Assistant: *navigate* to an entry for a new tab says when the browser blocked the tab as a popup and leaves the current page as it is: its note in the chat is a link *Open … in a new tab* (`AssistantActionResult.Href`) that opens the entry on the user's click; before, it reported *Opened … in a new tab* also when nothing opened. `coworkee.openTab` opens only pages of the app's own origin. The frame page drops the hint that the browser blocked a frame when it goes to another entry, and ignores a late report of the frame before (`watch` reports a token; `NavFrame.OnBlocked(reason, token)`).
- Navigation editor: a save keeps the stored rows of links this client does not know (a module missing from its build) at their place and the unknown properties of a row (`NavItemSetting.Extra`), also of a row stored under a link's former address. Contributed links whose permission or feature no module of the app defines show *Not available* and stay movable and hideable. The header editor keeps unknown properties of an item too (`HeaderItemSetting.Extra`). A section with one link says *1 link*.
- Navigation and header editor: another administrator's save waits while an *Edit…* or *Visible for…* dialog is open and shows after it closes. The header editor deletes the *Visible for* of a deleted item, and a change made during a save stays unsaved.
- Footer: a `FooterLink` to another site `InLayout` shows on the frame page (key `footer:<address>`, `FooterLink.FrameKey`), taken only from the footer links the user sees. **Action** for such links: add their origins to `Coworkee:Bff:SecurityHeaders:Sources` (`frame-src`).
- `coworkee update` has rules for 0.1.53: `NewTab: true` and `NewTab = true` become `OpenMode … Standalone`, and it points at remaining `NewTab` reads, positional `NavItemSetting`, `HeaderLink` and `NavEntry` calls and test bases without `VisibleNavigation`.
- New texts in all 22 language files; the texts of the old editors are gone.

## 0.1.52 (2026-12-11)

- Web components: the library component `cw-language-switch` (anonymous) lets the visitor choose the language of the page's components from the languages switched on in the app, each in its own name; `languages="de,en"` narrows and orders them. A choice emits `culture-changed` and switches every component of the page without a reload; it is kept in the page's `localStorage` (`cw.culture`) and wins over `data-culture` while the app offers the language (a stored language switched off since is removed). The loader has `cw.setCulture(culture)`, which takes only languages switched on in the app (`de-AT` finds `de`; another one rejects) and raises `cw-culture-changed` on the document; a site with a URL per language navigates on that event. `GET /api/v1/widgets/boot` brings the languages (`WidgetBootDto.Languages`). Components read and switch the language through the new `IWidgetLanguages` and render again after a switch; `WidgetTestContext` has `Languages` and `CultureSwitches`. The developer portal and the CMS pick `languages` from the app's languages (`WidgetFormats.Languages`, usable on own parameters with `[WidgetFormat]`). On a CMS page inside the app the switch changes the app's language (kept, saved as the user's setting when signed in), as the language menu and the command palette do through the new `CoworkeeLocalizer.ChooseAsync(api, culture, signedIn)`. An app hosting widgets in a runtime of its own may register an `IWidgetLanguages`; without one, components keep `Config.Culture` as before. See [Web components](../web/web-components.md#library-components).
- CMS: pages have optional translations per language (title and content, rendered and sanitized like the page; `SaveCmsPageRequest.Translations`, `CmsPageDto.Translations`, `CmsPageVersionDto.Translations`, `CmsPageTranslationDto`). The editor's *Language* picker edits them; versions keep them and a restore brings them back. Visitors, the navigation, the header and the footer get the translation of the request's culture, else of its neutral culture, else the default content (`CmsPageViewDto.Culture` names the one shown). An update without `Translations` keeps them. See [CMS pages](../modules/cms.md#languages).
- CMS: *Full width* in the page editor (`SaveCmsPageRequest.FullWidth`, `CmsPageDto.FullWidth`, `CmsPageViewDto.FullWidth`, off by default) shows the content over the whole width instead of the readable column, with or without the app's layout: for a map or a wide table. See [CMS pages](../modules/cms.md#without-layout).
- **Action** for apps with `Coworkee.Cms`: add a migration for the new columns `Translations`, `TranslatedTitles` (JSON) and `FullWidth` of `cw.CmsPages` and `Translations` of `cw.CmsPageVersions` (`coworkee migrations add CmsTranslations`); existing pages keep showing their content in every language, in the readable column. Apps that keep an OpenAPI snapshot or generated clients refresh them (new members of the CMS DTOs and of `WidgetBootDto`).
- Web components, developer portal: the preview's *The data could not be loaded.* came from a set name typed by hand (`Shipments` for the set `Shipment`: the API answered 404) or a column it does not have (400). `cw-data-table` and `cw-record` now say *There is no data set …* or *The data set … has no such column, or the filter or order is not valid.*, and the editor picks the set from those the user may read and the columns from its properties (in picked order), in the portal and in the CMS dialog *Insert web component*. A parameter declares its value source with `[WidgetFormat(WidgetFormats.ODataSet)]` or `[WidgetFormat(WidgetFormats.ODataColumns + "set")]` (manifest `format`); `GET /api/v1/widgets?columns=true` adds each readable set's columns (`WidgetsInfoDto.Columns`). App components with set or column attributes can add the attribute.
- Developer portal: the preview runs *As me* by default: the app's backend serves the frame page on the app's origin (`GET /bff/widgets/frame`, new in `MapCoworkeeBff`, forwards to `/widgets/frame?bff=1` without the session, only for a frame of the app's own pages by the browser's Fetch Metadata), and the web component calls the API through the backend's forwarders with the session cookie and the `X-CSRF` header (`WidgetConfig.Bff`, `data-bff` of `cw.js`); no token reaches a script. *External site* shows it as a foreign site sees it, *Open externally in a new tab* opens that frame alone. Before, the frame lost the popup sign-in at every attribute change. The frame page loads `cw.js` and `hostile.css` from the absolute widgets address now. Apps with their own BFF host get the route with `MapCoworkeeBff`; the route forwards to the API's default widgets path `/widgets`: an app that moved `Coworkee:Widgets:BasePath` gets no *As me* preview (404 in the frame) and uses *External site*.
- CMS page editor: *Pages* at the top left goes back to the list (asks first with unsaved changes); a click on a web component's chip in the visual editor opens its attributes, *Apply* rewrites only its attributes in the tag (class, id, style, data-* and children stay). `MailBodyEditor.EditChip` makes chips editable on own pages too.

## 0.1.51 (2026-12-11)

- Signed out, the layout of the web app asks the server nothing that needs a sign-in. A public CMS page called about seven endpoints that answered 401 (client settings, the themes to choose from, the permissions, the groups, the API docs, three times the realtime hub, which then retried forever). `RealtimeClient` connects only for a signed-in user (no retries without a session), `PermissionStore` answers no permissions, `GroupScopeState` loads no groups and `ThemeService` reads neither client settings nor the themes to choose from; the organisation's theme (`themes/current`) still loads. A page that decides on its layout after a load carries `[LayoutAfterLoad]` (the CMS page does): when the app starts on the page the router renders there, `CoworkeeLayout` shows only the page until it called `LayoutState.SetBare`; a CMS page that fails to load (server or network error) shows the layout with the error and *Try again* instead of throwing, so a CMS page without layout no longer starts the app bar and navigation for a moment (the navigation of a page with layout still asks for the API docs, which may be public). Nothing to do in apps; an own page with the same need adds the attribute.
- Auth server: the account pages no longer raise "InvalidStateError: Transition was aborted because of invalid state. ViewTransition opt-in disabled" in Chromium. The opt-in to the cross-document view transition (`@view-transition`) moved from `auth.css` into `<head>` of `_Layout.cshtml`: Chromium decides when the body starts and on the first frame, and a style sheet that arrived later skipped the transition with that error. `auth.js` skips the transition into a page of the server without the opt-in (OpenIddict's form_post answer after the sign-in). Apps with their own `Pages/_Layout.cshtml` copy the inline `<style>` and the `data-account` attribute of `<body>` from the library's layout ([Sign-in pages](../security/sign-in-pages.md)); tests that filtered this message can drop the filter.

## 0.1.50 (2026-12-11)

- Captcha: the self-hosted provider *Proof of work* (`CaptchaProviderType.ProofOfWork`). The auth server signs a puzzle (SHA-256, HMAC with a key it generates and never shows, 10 minutes, bound to the form's action), the browser solves it in a Web Worker, and the server takes each solution once (across instances with Redis, apart from a window of milliseconds, once per instance without). No account, no keys, no external script, no origin in the content security policy; *Difficulty* is configurable (default 200,000, about half a second to a second on a mid-range phone). Works on the sign-in, the registration, the admin test and in web components (`CaptchaTokenAsync`, `GET /api/v1/widgets/captcha` answers the puzzle in `proofOfWork`). `ProofOfWorkSolver` in `Coworkee.Testing` solves a puzzle in tests. Apps with their own `Login.cshtml` or `Register.cshtml` render `_Captcha` as before; an app that replaces the page model itself adds `OnGetChallengeAsync` for the fresh puzzle (see [Captcha](../security/captcha.md)); nothing to do otherwise.

## 0.1.49 (2026-12-10)

- Web components: a widgets boot survives a failed request. The .NET runtime downloads a file again when its request fails (Blazor turns that off); a network change (VPN, Wi-Fi, on Linux also a container starting or stopping) fails the requests Chrome has queued, and a boot fetches about 200 files. When a file of the runtime does not load at all, `cw.ready` now rejects ("the .NET runtime stopped while it started"; the console names the file) instead of never settling.
- CI and release workflows run the browser tests (`Coworkee.Widgets.E2E.Tests`) in a step of their own: run in parallel with the other test projects, Chrome failed their requests with `ERR_NETWORK_CHANGED` whenever a test container brought `docker0` up or down. `-p:SkipBrowserTests=true` leaves them out of a solution run.
- Template: reading products reads their brands and reading documents their types (`Products.View` implies `Brands.View`, `Documents.View` implies `DocumentTypes.View`). The product and document lists expand the lookup, and since 0.0.1.42 an `$expand` into a set the user may not read answers 403: users with only the document permissions every role gets (the seed) got 403 on the document list, and the generated `CatalogTests.Documents_are_uploaded_previewed_and_kept_private` failed. Side effect: whoever may read products or documents now also reads brands or document types, so the Brands and Document types entries of the navigation, their lists and the lookups show for them (read only; changing them still needs the edit permissions). Apps made from the template make the same change in their `CatalogPermissionDefinitions` and `DocumentPermissionDefinitions`.
- Template: the page tests register the client APIs the dashboard (`IReportsApi` and `ReportingOptions` with the reports) and the shared file preview (`IFilesApi`) need; `The_dashboard_shows_the_counts` and `A_pdf_is_previewed_in_the_shared_preview_and_the_list_follows_realtime` failed in every generated app. Apps add these registrations to their `PageTests`.
- `coworkee module add`, `entity add` and specs: the View permission of a generated entity implies the View permission of the entities it references in the same module, so its list (which expands them) no longer answers 403 to users with only that permission. For a reference into another module the CLI prints a `note` naming the permission to grant. Entities generated earlier keep their definitions; add the implied permission to their `<Entity>PermissionDefinitions` by hand.
- `coworkee new --everything`: every option on, the same values as the preset *Everything* of Studio (`OptionCatalog.Everything`, derived from the option list).
- The developer portal and the CMS show the title, group and description of web components in the user's language; the library's components have their texts in all 22 language files, apps translate their own in their language files. Action: add the `Title`, `Group` and `Description` texts of the app's own web components to every `MyApp.Contracts/Localization/<culture>.json`, else they show in English.
- The services page lists a service once when the app host gives its address and a module adds a health check of the same name (Gotenberg with the PDF module): one tile with the address and the worse state.
- Background jobs: a host with `Coworkee:Jobs:RunServer` off no longer holds up its start while the `hangfire` schema does not exist yet (Postgres creates it only in a host that processes jobs). Each attempt to write the recurring jobs blocked a thread for 15 s and failed with a misleading `PostgreSqlDistributedLockException` (Hangfire.PostgreSql retries the failing lock insert until its timeout), every 20 s, until a job server created the schema. The scheduler now checks the storage first and retries every 5 s: one warning, then an information once the jobs are written.
- Web components: `cw.ready` rejects with the file that did not load when the boot fails (the manifest answers an error, `blazor.webassembly.js` or a script of the app does not load), instead of an error event without a name; the page sees why the widgets do not start.

## 0.1.46 (2026-12-10)

- Security: the packages reference `Microsoft.Bcl.Cryptography` 10.0.16 directly. `Microsoft.IdentityModel.Tokens` 8.x pulled 10.0.2, which has the advisory GHSA-jhxf-6qff-p2jg; apps that treat warnings as errors (the template does) failed restore with NU1903. Apps can drop their own pin of the package.

## 0.1.45 (2026-12-10)

### Added

- **Web components** (`Coworkee.Widgets`, `Coworkee.Widgets.Server`, `Coworkee.Widgets.Testing`): Blazor components of the app run as custom elements on any site with one script tag (`<script src="…/widgets/cw.js" data-key="pk_…">`). A component derives from `CoworkeeWidget` (`Api`, `Emit`, `On<T>`, `RequireLoginAsync`, `SubscribeAsync`, `CaptchaTokenAsync`, `L`) and is registered in a `WidgetRegistry` (`Add<T>(tag, …)`, `UseJson`); the page talks to it through attributes, DOM events and `cw.on`/`cw.emit`/`cw.login`/`cw.logout`. The components take the app's theme and texts, keep their look against hostile page CSS (`wwwroot/css/widgets.css`, scoped under `.cw-root` at build time, `--cw-primary`, `--cw-radius`, `--cw-font`) and load lazily (a cold load of 2,887 KB brotli; `CoworkeeWidgetsLazySignalR` and `CoworkeeWidgetsTrimContracts`, both on). Library components `cw-data-table`, `cw-record` and `cw-sign-in`; `WidgetTestContext` for bUnit tests. See [Web components](../web/web-components.md).
- Template option `widgets` (`--widgets`, `coworkee add widgets`): the widgets app `MyApp.Widgets`, the app's components `MyApp.Widgets.Components` with the sample `myapp-product`, served by the api under `/widgets`; `app.WithWidgets(api)` in the app host.
- Anonymous web components: `AllowWidgetAnonymous(captcha:)` opens an endpoint to visitors of other sites with the rate limits `widgets` (60/min per IP address) and `widgetsOrigin` (600/min per site, the new partition *Per origin*), the settings *Web component origins*, *Only listed origins* and *Allowed IP ranges* (group *Web components*), and an optional captcha (*Captcha on web components*, `Captcha.Widgets`).
- Sign-in from other sites: a popup signs the visitor in with code and PKCE (public client `widgets`) after his own consent per site; users see and revoke the sites in their profile (*Sites you allowed*).
- **Publishable API keys** (`pk_…`): limited to 1-20 origins and to the app's view permissions (every permission group of the library is denied by default, `Files.Registrations.View` included; an app opts one back in with `Coworkee:ApiKeys:PublishableScopes`), readable for their owner, created with the new permission `ApiKeys.CreatePublishable`. They reach only the app's endpoints, OData, the web component endpoints and `permissions/me` (the library's other endpoints answer 401), send only requests with `[RequiresPermission]`, a resource check or `[NoPermissionRequired]` (others answer 403 `auth.publishable_key`), and follow only `type:`/`entity:` topics on the hub; their connections do not show the owner online. Requests that the key's request sends in turn, and `ISystemDispatcher` work inside it, are not refused. Requests without a matched endpoint (app middleware) treat the key as no sign-in. Every endpoint a key reaches runs as its owner: audit endpoints that do not dispatch, MVC actions and handlers returning results of permission-less inner requests ([What a publishable key reaches](../security/api-keys.md#publishable-keys)). Their sites count for the sign-in popup and CORS only while the owner and the organisation are active. See [Publishable keys](../security/api-keys.md#publishable-keys).
- `[NoPermissionRequired("reason")]` (Coworkee.Application.Authorization) marks a request that checks no permission on purpose; an architecture test reports requests of guarded assemblies with neither. See [Permissions](../security/permissions.md#checking-on-the-server).
- Endpoints `GET /api/v1/widgets` (manifest, the OData sets the caller may read, snippet base), `GET /api/v1/widgets/boot?culture=&theme=` (theme and texts in one anonymous call), `GET /api/v1/widgets/captcha`, `GET /api/v1/widgets/origins/check` and `GET`/`PUT /api/v1/widgets/consents`; a widget parameter of type `Guid` is a plain-text attribute (manifest `format: "guid"`).
- `CustomElementOptions` (Coworkee.Application.Html): the custom elements and attributes the HTML sanitizer keeps; `Coworkee.Widgets.Server` fills it with the registered web components, an app adds its own with `services.Configure<CustomElementOptions>(o => o.Add("my-tag", ["attr"]))`.
- Public `IpRange` (Coworkee.Contracts.Net: `TryParse`, `Parse`, `ParseList`, `Contains`, `AnyContains`) and `RequestOrigin` (Coworkee.AspNetCore.Http: `ClientAddress`, `Host`, `Scheme`, `Port`, `IsRequestOrigin` (with `comparePort` also the port), `HostMatches`) for own IP and host rules behind trusted proxies.
- `CaptchaUse.Widget` (Coworkee.Account): the captcha use of anonymous web components, switched by the global setting `Captcha.Widgets`; apps verify through `AllowWidgetAnonymous(captcha: true)` and rarely name it.
- **Allowed IP ranges** on every API key and on CMS pages, **allowed domains** on CMS pages (404 outside), and the client address behind trusted proxies (`Coworkee:ForwardedHeaders:TrustedProxies`). See [IP and domain restrictions](../security/ip-and-domain-restrictions.md).
- CMS: HTML pages are written in the mail template editor (Visual and Source) and hold the app's web components, rendered as the real components inside the app (`AddCoworkeeCmsWidgets`, *Insert web component*). HTML pages render from their source on every read. See [Web components on pages](../modules/cms.md#web-components-on-pages).
- Developer portal: the pages *Web components* (`/developer/web-components`, list and detail with live preview, hostile CSS switch, snippet, events and CSS hooks). The navigation group API also holds *Webhooks* (formerly under *Administration → System*) and *Reference*, which opens the default reference UI.
- `MailBodyEditor` edits plain HTML with `Placeholders="false"`, `Label` and `InsertHtmlAsync`. `RequireCoworkeeRateLimits(a, b)` puts several rate limit policies on one endpoint. `AddSpaClient(…, publicUrl:)` takes an own public address.

### Changed

- `ApiKeyDto` and `CreateApiKeyRequest` have the new members `Kind`, `Origins`, `AllowedIpRanges` (and `PublishableKey` in the DTO); `GET /api/v1/identity/api-keys/scopes` takes `kind`, `IApiKeysApi.GetScopesAsync(kind, ct)`. `CmsPageDto` and `SaveCmsPageRequest` have `AllowedIpRanges` and `AllowedDomains`. Apps that keep an OpenAPI snapshot or generated clients refresh them.
- `ICurrentUser.IsPublishableKey` is a new default member; own `ICurrentUser` implementations behind publishable keys override it.
- The rate limits (sign-in and API keys included) and every IP rule count the client address behind trusted proxies, no longer the connection's; the backend for frontend appends the address it received the request from to `X-Forwarded-For`. The default trusted proxies are every private network: where clients reach the API from a private address directly (NAT, source-NAT load balancers, Docker Desktop, Kubernetes `externalTrafficPolicy: Cluster`), set `Coworkee:ForwardedHeaders:TrustedProxies` to the exact proxies, or clients choose their own address (see [When the defaults are unsafe](../security/ip-and-domain-restrictions.md#the-client-address-behind-proxies)).
- `CmsAccessService.VisibleAsync(pages, ct)` is now `VisibleAsync<T>(pages, select, ct)`. `CmsRenderer.Render` has a new optional parameter, and `GetApiKeyScopes`, `ApiKeyDto` and `CreateApiKeyRequest` new constructor parameters: code compiled against 0.1.44 is recompiled.
- The realtime hub checks the topics of an API key's connection against the key's scopes on every transport; over long polling it used to check the owner's full permissions.
- `RequestEndpointMetadata` (Coworkee.AspNetCore.Http): endpoints mapped from a request's `[Get]`/`[Post]`/... carry the request type.
- The realtime hub reads the token from the query (`access_token`) on `/hubs/realtime`, as browsers cannot send headers on a WebSocket. Tokens then stand in request URLs: keep `access_token` out of proxy and access logs (redact the query parameter).
- The TypeScript SDK's `CreateApiKeyRequest` requires `kind` (the server still defaults it to `Personal`): TS callers pass `kind: "Personal"`.
- A migration adds the key kind, the readable secret of publishable keys, origins, IP ranges and the CMS page restrictions: `coworkee migrations add WebComponents`.

## 0.1.44 (2026-12-09)

### Changed

- Packages: ASP.NET Core, EF Core and Microsoft.Extensions 10.0.16, Nextended 10.1.75, MudBlazor.Extensions 9.14.1. Apps raise their 10.0.15 references to 10.0.16 (`coworkee update` lists them), otherwise restore fails with NU1605.
- The preview of a document template shows the page without the PDF viewer's thumbnail column.

### Fixed

- `coworkee update`: three manual steps (0.1.39, 0.1.41) searched for a backspace character instead of a word boundary and never matched.

## 0.1.43 (2026-12-09)

### Added

- Document templates translate their texts with `{{ t "Shipper" }}` into the reader's language (the app's translations, HTML-escaped). See [Values and names](../modules/pdf.md#values-and-names).

### Fixed

- Documents and PDF, Word and HTML exports formatted numbers and dates in English (`3/15/2025 12:00 AM UTC`) even in a German app: they follow the language chosen in the app now (`ReadableValues.Culture`, the UI culture of the request). A time of exactly midnight UTC reads as a date (`15.03.2025`).
- The yes/no facet switch (`FacetToggleView`) showed *Yes*/*No* instead of the group's display renderer (`ValueRenderers`), like the other facet views do.
- The tooltip of an icon-only *Download as…* no longer stays over the open menu.

## 0.1.42 (2026-12-09)

### Fixed

- PDF list exports of a few thousand rows failed (*Export failed*): Chromium cannot print one document of that many table rows. Lists longer than `Coworkee:Pdf:ListRowsPerPart` (1,000) render in parts merged into one PDF; the list model's new `part` (`number`, `count`, `first`, `last`, `of`) names the rows of each part, the default list template shows them in its head and footer. Own list templates may show `part` too. See [options](../modules/pdf.md).
- Document extraction with a schema of more than 16 fields failed against Anthropic (*too many parameters with union types*): structured output that the provider refuses because of its schema is asked once more with the schema in the instructions, and the JSON is read from the answer (also from inside a code fence).
- The menu of *Download as…* (`DocumentDownloadButton`, also in table rows) opens to the left below the button, so it is no longer cut off at the right edge of the page.

## 0.1.41 (2026-12-09)

### Added

- Webhooks: users, groups, roles and tenants send events by default (`WebhookOptions.SystemEntities`, `true`): `users.created/updated/deleted`, `groups.*`, `roles.*`, `tenants.*` (to endpoints of the system tenant only), `groups.member_added/member_removed`, `users.role_added/role_removed` and `groups.role_added/role_removed` (data `{"group": …, "user": …}` and so on). The data is read through the library's OData sets as the endpoint's owner, so password hashes, stamps and the other hidden columns never leave and only owners with `Users.View`, `Groups.View` or `Roles.View` (both sets for member and role events) get them; each tenant hears only of its own. The endpoint dialog lists them under *System* with readable names (*User created*, *Member added to group*). Endpoints that want every event (`*`) get them too: switch them off with `SystemEntities = false` (also `Coworkee:Webhooks:SystemEntities`) or leave out one with `Exclude<User>()`. `WebhookEventTypeDto` has a new property `System`; apps that keep an OpenAPI snapshot refresh it. See [System events](../modules/webhooks.md#system-events).
- User import: `Users` is importable (`Identity.Users.Manage`), with *Import* on the users list. A row has e-mail (required), user name (defaults to the e-mail), first and last name, phone, address, active flag, groups (names or paths, several) and roles (names, several). Rows match by e-mail or user name regardless of case; updates never change the e-mail and only add groups and roles. Passwords are not imported: new active users get the invitation mail when a mail server is set up, otherwise the wizard says so. The rules of *New user* apply (no escalation, only groups and roles the importer may hand out, the importer's tenant); undo deletes the created users. See [import and export](../web/import-export.md#users).
- *Import and export* page reworked: an introduction, tiles for every readable set grouped into *System*, the app's navigation groups and *App data*, with search, *Import…*, *Export…* (format, PDF template, columns, file name, *Schedule…* prefilled) and *Open list*. New endpoint `GET /api/v1/data/sets` (`DataTransferSetDto`, `IDataTransferApi.GetSetsAsync`).
- `AddODataImport` takes a `hint` the wizard shows above the file and below the result (`ImportTargetDto.Hint`). Imports whose command has a `[RequiresPermission]` the user lacks are no longer offered.
- `IMailSender.IsConfiguredAsync` says whether mails can go out for the current tenant; `IUserInvitations` (Identity, implemented by Account) sends the invitation mail.
- Imports matching a text key use the entity's `Normalized…` column when it has one, so `Email` and `UserName` match regardless of case.
- Document templates (`Coworkee.Pdf`): templates render PDF, Word (`.docx`, HtmlToOpenXml, MIT) and HTML; Word and HTML need no Gotenberg. A document template can be bound to a data set (`PdfTemplate.EntitySet`, `PdfTemplateDefinition.EntitySet`, `"*"` for every set) and renders one record as the export reads it (set permission, row filters, tenant, hidden and protected fields). The library brings the *Record sheet* `Data.Record` for every set; `PdfTemplateContext.AddRecordTemplate` defines more. `CoworkeeDataTable` offers *Download as…* per row and for the selected rows (a ZIP, or one merged PDF), `DocumentDownloadButton` does the same on detail pages; `Documents="false"` turns it off for a table, `ODataEntityOptions.WithoutDocuments()` for a set. Endpoints `GET /api/v1/documents/{set}`, `GET /api/v1/documents/{set}/{key}?template=&format=`, `POST /api/v1/documents/{set}`; options `Coworkee:Pdf:MaxBulkDocuments` (200) and `DocumentFormats`. The editor binds a document template to a set, offers the set's fields as placeholders and previews a real record. List exports, scheduled exports and the export mail gain `format=docx` and `format=html`. See [Document templates](../modules/pdf.md).

### Changed

- Webhooks: an update that changes only columns the entity set hides or the audit columns (`ModifiedAt`, `ModifiedBy`, `Version`) is no longer sent as `updated`; it showed nothing new.
- Apps that fake `IDataTransferApi` in tests implement `GetSetsAsync`; apps with their own `IMailSender` get `IsConfiguredAsync` as a default method (`true`) and may override it.
- Document templates: the module depends on `CoworkeeODataModule` and the table `cw.PdfTemplates` has the new column `EntitySet`: apps with the module run `coworkee migrations add DocumentTemplates`. `ExportFileFormat` has the new values `Docx` and `Html`; code that switches over it needs branches. `IExportPdfWriter` gains `Supports(format)` and `WriteAsync(table, template, format, ct)` as default methods, `IPdfTemplateService` gains `RenderAsync` and `RenderContentAsync` with a format, `IPdfRenderer` gains `MergeAsync` (default: not supported); own implementations or fakes add them. `IPdfApi.PreviewAsync(template, ct)` became `PreviewAsync(template, recordSet, recordKey, format, ct)`, and `IPdfApi` has the document members; fakes in tests implement them. The admin page and navigation say *Document templates*; routes, page keys and the permission `Pdf.Templates.Manage` stay. Apps that keep an OpenAPI snapshot or generated clients refresh them.
- Document templates and PDF, Word and HTML exports show values for people: numbers without trailing zeros (`89.9000` reads `89.9`; money, `[DataType(DataType.Currency)]` or a column of scale 2, keeps two places), times in UTC with the label `UTC`, *Yes* and *No* instead of `✓` and an empty cell, enum members by their label, all in the request's language (`ReadableValues`). List columns without a title of their own are headed by the field's label (`[Display]`, else the name in words, translated) instead of the property name, and the list is titled by the set instead of the file name (`products`). The record model's `title` is the record's display property (`Name`, `Title`, ...) the user may read, else its key; `set` is the set's title. Models keep the stored values next to the texts: `raw` and `fields[].raw` in the record model, `fields` and `rows[].values` in the list model; `ExportTable` gains `Fields` and `Values`, `DataRecordField` `Label` and `Money`, `DataRecord` `Title`. Templates that compared `record.x` with `✓` or an empty text compare `raw.x` now. See [Values and names](../modules/pdf.md#values-and-names).
- Documents download as `<template name> - <record title>.<format>` (the record sheet and other templates of every set: `<set title> - <record title>`) instead of `Products-<key>.pdf`; a ZIP and a merged PDF are named after the template or set, ZIP entries the same way and never twice (`… (2)`). See [File names](../modules/pdf.md#file-names).
- Sets have a title for people: `ODataEntityOptions.DisplayName("CMS pages")`, else the set's name in words (`ODataEntityRegistration.Title`). The import and export tiles (`DataTransferSetDto.Title`), the webhook event picker and its filters (`WebhookEventTypeDto.SetTitle`), the set selects and the list of the document templates, documents and list exports show it, translated. The library's sets are named *CMS pages*, *API keys*, *AI tool calls*, *Audit log*, *Security log*, *Mail log*, *Sessions*, *Files* and *Folders*; the template's `DocumentTypes` *Document Types*. `GET /api/v1/pdf/sets` returns `DocumentSetDto` (`entitySet`, `title`) instead of names, `IPdfApi.GetDocumentSetsAsync` too; fakes in tests follow.

### Fixed

- New apps failed to restore (NU1605): the template pinned `Nextended.Aspire.Hosting.AspireUI` 10.1.73 while `Coworkee.Aspire` needs 10.1.74, and xunit lower than the library. A test now keeps every package the template shares with the library on the library's version.
- Grid columns showed times in UTC instead of the browser's time zone: imports and exports, webhook deliveries, sessions, users, API keys, backups, mail log, alerts, AI tool calls and CMS pages. `LocalTimes.Local()` converts in a column expression (`Property="j => j.CreatedAt.Local()"`).
- *Import and export*: the introduction names Word and HTML among the export formats.

## 0.1.40 (2026-12-08)

### Fixed

- App bar at the left or right edge: a tooltip opened below its icon, and at the right edge a long one was cut by the window, wrapped narrower, centred again and slid back and forth for several frames (a shaking header). The tooltips of a side bar now open beside the icon, away from the edge (to the left of a bar at the right, to the right of a bar at the left, mirrored right to left); bars at the top and bottom keep them below. `HeaderMenuOrigins` has a new member `Tooltip` (a `Placement`, also a new optional constructor parameter), cascaded to every item like the menu origins; an app's item with a tooltip of its own sets `Placement="@Origins.Tooltip"`.
- Header administration: saving failed in apps without the AI module ("Setting 'Ai.Display' is not defined"); the page shows the assistant display and saves it only where the module is there.

## 0.1.39 (2026-12-08)

### Added

- Uptime Kuma as a tool of the app host (`options.UseUptimeKuma()`, `coworkee add uptimeKuma`, Studio card): uptime monitoring with a public status page, set up on every start without a click: the app's administrator, an HTTP monitor for every service (`/health`) and tool, and the status page `/status/<app>`. Administrators of the system tenant sign in at the auth server through oauth2-proxy (`uptimekuma-signin`, Kuma's own login off behind it); the status page is open. Deployed to Docker Compose (`127.0.0.1:8106`), Kubernetes and Azure (there without a volume: the history starts anew after a restart). Nothing to do in existing apps; see [Uptime Kuma](../hosting/uptime-kuma.md).
- Search engines: next to Elasticsearch, the new packages `Coworkee.Search.OpenSearch` (OpenSearch, the Apache 2.0 fork with the same API) and `Coworkee.Search.Meilisearch` (Meilisearch, one small container) implement `ISearchIndex`; one contract suite runs every member against all three engines. The template option `searchEngine` (`coworkee new --elasticsearch true --search-engine openSearch|meilisearch`, Studio card *Search engine*, inferred from the packages of an existing app) picks the package and module; the app host starts the container of the engine the services reference (`ConfigureOpenSearch`, `ConfigureMeilisearch`, `UseSearch` for each), and `coworkee deploy` takes it along. `UseKibana()` with OpenSearch starts OpenSearch Dashboards behind its own sign-in proxy (`opensearch-dashboards`); Meilisearch's search preview is linked in the dashboard while developing. Meilisearch has no fuzzy filters and runs without a volume on Azure Container Apps. See [Search](../modules/search.md#search-engines-compared).
- PDF templates and PDF exports: the new optional package `Coworkee.Pdf` (`CoworkeePdfModule`, table `cw.PdfTemplates`, permission `Pdf.Templates.Manage`) renders HTML with [Gotenberg](https://gotenberg.dev/) (MIT, self-hosted). `IPdfRenderer` renders any HTML with page size, margins, landscape, header, footer and files; `IPdfTemplateService` renders Scriban templates that apps define in code (`IPdfTemplateContributor`) and administrators change per tenant or add on the page *Administration → Communication → PDF templates*, with a code editor, test data and a live preview. The table export, scheduled exports and the export mail gain the format `pdf` from a list template (`template=` in the query; the library brings `Data.List`); without Gotenberg PDF is not offered. The Aspire app host adds the container `gotenberg` to the services with the module, also with `coworkee deploy azure` (1 CPU, 2 GiB, internal ingress); `options.ConfigureGotenberg(...)`, `options.UseGotenberg(...)`, `options.Without(CoworkeeModules.Pdf)`. Template, CLI and Studio: option `pdf` (off by default, part of *Everything*); in an existing app `coworkee add pdf`. `ExportFileFormat` has the new value `Pdf`; code that switches over it needs a branch. See [PDF templates](../modules/pdf.md).
- Document extraction, a new module `Coworkee.Extraction` (`coworkee add extraction`, needs the AI option): `ExtractionSchema.For<T>()`, `.Of(import)` and `.Auto(hint)` describe what to extract, the app's AI model fills it with structured output and evidence per field (confidence, page, quote), long documents in parts that are merged. `IDocumentExtractionService` extracts now or in the background, stores the result next to the document (table `cw.Extractions`: apps add a migration), takes corrections and extracts again; apps add document kinds with `AddDocumentSource<T>("kind")` (`file` is built in). Permissions `Extraction.View`, `Run` and `Correct`, endpoints under `/api/v1/extractions`, a realtime topic per document, a retention target and the component `ExtractedDataPanel`. `IAiStructuredGenerator` in `Coworkee.Application.Ai` gives other modules JSON answers matching a schema. See [Document extraction](../modules/extraction.md).
- OCR and text extraction: `options.UseTextExtraction("eng+deu")` in the app host (`coworkee add ocr`, Studio option *OCR / text extraction*, part of the *Everything* preset) adds an Apache Tika server with Tesseract OCR, also in Azure deployments (internal app, 1 CPU, 2 GiB), and gives the services `ConnectionStrings:tika`.
- Import wizard: PDFs and pictures are imported through document extraction for users with `Extraction.Run`. `ImportTargetDto` has a new property `DocumentExtensions`; apps that keep an OpenAPI snapshot refresh it.
- User status: a dot on every avatar shows *Online*, *Busy*, *Away* or *Offline* with a tooltip, live per tenant. People choose a status in the user menu with a text and an end, turn away after idle time across their windows (`Coworkee:UserStatus:AwayAfter`, 5 minutes) and may appear offline; offline wins over any chosen status. Apps register own statuses and remove built-in ones (`services.AddCoworkeeUserStatuses(s => s.Add("meeting", "In a meeting", "info", doNotDisturb: true))`). Under a do-not-disturb status calls do not ring (the caller sees *{Name} is busy*) and notifications arrive without snackbar or push. Apps add a migration for `cw.UserStatuses` and the column `cw.ChatCallParticipants.Busy` (`coworkee migrations add UserStatus`); `PresenceDto`, `ChatCallDto` and `ChatCallStatusDto` have new members: regenerate OpenAPI snapshots and SDKs. See [User status](../modules/user-status.md).
- Chat calls: a call nobody answers ends as missed after `Coworkee:Chat:Calls:RingTimeout` (45 seconds) on the server, through a background job under the lock of the chat, also when the caller closed his window and with several API instances. The caller sees *{Name} is not answering* (in a group *Nobody answered*), *{Name} declined* at once, with *Call again*, *Write a message* and an end tone. Before, a group call nobody answered rang until the caller left, and a direct call ended only while the caller's window stayed open. See [chat calls](../modules/chat.md#calls).
- Chat calls on Azure: the LiveKit container instance brings LiveKit's TURN server, on UDP 3478 and over TLS on port 443 (Caddy, now LiveKit's build `livekit/caddyl4` with the layer4 module, serves signalling and TURN on the same port), so calls also work in networks that let nothing out but 443. The next `coworkee deploy azure` updates the instance; the certificate on the Azure Files share stays. See [chat calls](../modules/chat.md#calls).

### Changed

- Studio, page *Architecture*: a filter box narrows the page to the options whose texts contain the input and marks the matches; **Cards** and **List**, on the line of the first group below the AI assistant, switch to a list with one row per option (remembered); the *AI assistant* with its module switch comes first, so only cards follow; options that bring a product show its logo on its brand color (PostgreSQL, SQL Server, SQLite, Redis, Grafana, SigNoz, Keycloak, Elasticsearch, Kibana, RabbitMQ, n8n, LiveKit, Elsa, Azure, Git, GitHub, GitHub Actions, PWA), WebDataStudio, AspireUI, AirWorks and Midway their app icon in color, and the infrastructure cards look like all others. *Git repository* (`--git`) and *GitHub repository* (`--repository`) moved to *Basics*, card *Source control*. See [Coworkee Studio](../getting-started/studio.md#architecture).
- Webhooks: the match mode of the filters is chosen on two cards that say what each sends and what it is for: *Every change of matching rows* (before *Every change whose new state matches*; keeps another system in sync, a row that stops matching is not sent) and *Only when a row starts to match* (a trigger: once per entry into the filter). Same modes and API values (`NewStateMatches`, `StartsToMatch`). Nothing to change in apps.

### Fixed

- Search on Azure Container Apps: the services got Elasticsearch as `http://…:443` while Container Apps serves `https` on that port; the connection string now takes the scheme of the endpoint (also for OpenSearch and Meilisearch). Nothing to change in apps; the next `coworkee deploy azure` fixes it.
- Chat: `@` offers the members of the chat (without the writer) instead of every person of the tenant, so a picked person is one who reads the message and gets the mention notification. `@AI` typed and sent without taking it from the list asks the assistant too (where the writer may use it); before, it stayed text and nothing answered. See [chat](../modules/chat.md#mentions-and-notifications).

## 0.1.38 (2026-12-07)

### Fixed

- CMS: a failed realtime subscription of the pages (navigation, footer, open page) is tried again by the next use also when it failed before the first use had stored it; before, the pages could stop following page and permission changes until the app was loaded anew. Nothing to change in apps.

- Chat calls on Azure: the LiveKit server of the container instance announces the public IP of its DNS name (looked up at every start) instead of the one a STUN server sees, which is the instance's outgoing IP; with it, browsers got a media address the instance does not answer on and calls connected without sound or picture. Redeploy (`coworkee deploy azure`) to take it. Nothing to change in apps.

- CLI: `coworkee migrations add` in a fresh clone or worktree restores the solution first instead of failing with NETSDK1004 (`dotnet ef` reads the project before it builds). Nothing to change in apps.

## 0.1.37 (2026-12-07)

### Added

- Chat: audio and video calls with screen sharing in every chat, on the open-source LiveKit server the app hosts itself. Start, join and leave from the head of the chat (panel, window, pop-out window, installed app; the mini chat shows and joins running calls), a running call marked in the list with *Join*, a ring with *Accept*, *Accept with video* and *Decline* in every tab of the other members (direct and free group chats; chats of groups show the running call only), a call stage with a tile per person, active speaker, microphone, camera, screen, device selection, full screen and minimize. *Call ended (3:05)* and *Missed call* as lines in the chat (not editable), a notification *Missed call from …*. Permission `Chat.Calls` (implies `Chat.Use`), setting `Chat.CallsEnabled`, options `Coworkee:Chat:Calls` (`Url`, `ApiKey`, `ApiSecret`, `TokenLifetime`, `JoinGrace`): the API issues LiveKit access tokens to members only (valid 5 minutes, LiveKit renews them while connected), key and secret stay on the server; who leaves, declines or is removed from the chat or its group is disconnected from the room, and the room closes when the call ends. Call state in `cw.ChatCalls` and `cw.ChatCallParticipants` from the browsers' reports, reconciled every minute with the rooms of LiveKit (job `coworkee-chat-call-sweep`); event `chat.call` (`ChatCallDto`), `ChatConversationDto.Call`/`LastCall`, `ChatMessageDto.Call`; endpoints `GET /api/v1/chat/calls/status`, `POST /api/v1/chat/chats/{id}/call`, `…/call/leave`, `…/call/decline`. Components `ChatCallHost` (in `CoworkeeLayout`; own layouts add it), `ChatCallButton`; service `ChatCalls`. `livekit-client` 2.26 ships with `Coworkee.Client.Blazor` (no CDN). See [Calls](../modules/chat.md#calls).
- Aspire: `CoworkeeAppOptions.UseChatCalls()` hosts the LiveKit server of the app: the container `livekit` locally (`--dev`, media on 7881/tcp and 7882/udp), an Azure Container Instance with public IP, UDP and a Caddy certificate (kept on an Azure Files share) on `coworkee deploy azure` (key and secret generated as parameters `<app>-livekit-key`/`-secret`), the container with its own key on Docker Compose; the parameters `<app>-chat-calls-url`, `-key` and `-secret` point the app at another LiveKit server. The web host's Content-Security-Policy allows the LiveKit address in a deployment. Template option `calls` (on with `chat`), Studio and CLI option `calls`.

### Changed

- Chat: apps with Coworkee.Chat add a migration for calls (`coworkee migrations add ChatCalls`: `cw.ChatCalls`, `cw.ChatCallParticipants`, `cw.ChatMessages.CallId`). `ChatConversationDto` has `Call` and `LastCall`, `ChatMessageDto` has `Call`: regenerate OpenAPI snapshots and SDKs. Give `Chat.Calls` to the roles that call.
- Security headers: a `wss://` source in `Coworkee:Bff:SecurityHeaders:Sources:connect-src` also allows the same host over `https://` (WebSocket servers such as LiveKit are asked over https too). Nothing to change in apps.

## 0.1.36 (2026-12-06)

### Fixed

- Assistant: answers that take longer than 10 seconds (slow or local models) no longer break off. The name check the template put into the service defaults never matched, so the standard resilience handler still ran on the `Coworkee.Ai` client. The AI module now takes its client out of that handler itself. **Apps:** remove the `if (http.Name != "Coworkee.Ai")` block from `ServiceDefaults/Extensions.cs` and call `http.AddStandardResilienceHandler();` for every client again; a `AddHttpClient("Coworkee.Ai").RemoveAllResilienceHandlers()` the app added itself can go too.

## 0.1.34 (2026-12-06)

### Added

- Chat: `@AI` brings the assistant into a chat. The mention list offers it first to users with `Ai.Chat` while the assistant is active; a new message that mentions it gets an answer in the chat from the sender *Assistant* (`ChatAi.UserId`, *AI* chip, own avatar) as a reply to the question, for every member and live. Members see *Thinking…* and the answer as it is written (event `chat.ai`, `ChatAiStateDto`); failures arrive as a message with a warning sign, shown in the reader's language. It reads the last 30 messages and the files of the question and answers **with the rights of the mentioning user**, with read-only tools. An edit that adds `@AI` to an unanswered message asks it too (one answer per message, across API instances under `IDistributedLock`). The one who asked, the admins of a free group chat and the owners of the group of a group's chat delete its answers, live for everyone (`ChatConversationDto.OwnsGroup` for the reader; others get `403` `chat.not_your_answer`). `@AI` counts against the assistant's rate limit policy `ai` (over it: a warning instead of an answer). Answers lost in an API restart (and not written by another instance) become *Answer aborted, please ask again.* at the next start, and open chats load again when their realtime connection is back. Nothing to change in apps with chat and AI. See [The assistant in a chat](../modules/chat.md#the-assistant-in-a-chat).
- Chat page: AI chats. The conversations of the assistant window show in the chat list (marked *AI*, mixed in by date), *New AI chat* opens a draft that the first message creates (nothing is stored before), and they open, rename and delete as panels of the dock (`?ai={id}`) and in a window of their own (`/chat/app?ai={id}&solo=1`, `ChatDock.PopOutAiAsync`), live across tabs. Same `AiChatSession` store as the window. Component `ChatAiPanel`. The floating assistant button is hidden on the chat page (it covered the send button; `Ctrl+I` still opens the window).
- Assistant: files for the model. The assistant window and AI chats attach up to 10 files (10 MB each, 20 MB together): pictures go to every provider, PDFs to Anthropic, OpenAI and Azure OpenAI, text files as text, anything else as a note; the conversation keeps only their names. `AiSendRequest` has the new optional `Files` (`AiFileDto`: name, content type, Base64). A model that does not read pictures gets the turn once more without them, and the answer ends with a note that the picture could not be read (`AiNotes.PicturesUnread`, shown in the reader's language). See [Files for the AI](../modules/ai.md#files-for-the-ai).
- `RateLimitPolicyCounter.AcquireAsync` (`Coworkee.AspNetCore.RateLimiting`): counts work without a request of its own against a rate limit policy, in the same counter as the policy's endpoints. See [Rate limiting](../security/rate-limiting.md#built-in-rules).
- `RealtimeClient.Reconnected`: raised when the hub is back after the connection dropped, topics subscribed again; `ChatThread` loads its messages again then.
- `IAiChatResponder` (`Coworkee.Application.Ai`): asks the assistant from other modules, as the current user with read-only tools, the answer streamed (`AiChatTurn`, `AiChatFile`, `AiChatReply`); `Coworkee.Ai` registers it.

### Changed

- Assistant: `IAssistantApi.SendAsync` has the new parameter `files` (before the cancellation token; own implementations add it, callers that pass the token by position name it, `ct:`). The conversation of the assistant window is the component `AssistantConversation` of its own (used by the window and the AI chats of the chat page). `IAssistantApi.CreateSessionAsync` has the new first parameter `id` (`Guid?`, the id of a draft; `AiSessionRequest.Id`, `CreateAiSession.Id`): callers that pass the token by position name it.
- Assistant: a first message that fails sets the title of its conversation back to *New conversation* (before, it kept the failed question as title).

## 0.1.33 (2026-12-06)

### Changed

- Data tables: the rows never wait for the total. Pages ask without `$count`; a short first page is the total, otherwise one count of its own (`$top=0&$count=true`) runs in the background. Until it arrives the pager shows *1-25 of many* (next page open, last page disabled) and endless scrolling *50+ rows*; cards show and load more without waiting for it; then the total shows without loading the rows again. A newer filter ends an older count, a reload keeps the old total until its count arrives, sorting and paging keep the count of their filter. `TotalCountChanged` fires with real totals only. Local copies of client entities count with the rows as before. The pager of `CoworkeeDataTable` has navigation buttons of its own next to MudBlazor's page size and range (same look). Nothing to change in apps. See [Data tables](../ui/data-table.md#the-total).

### Fixed

- Polish texts: six texts lost their leading *W* (*iidok*, *iięcej*, ...).

## 0.1.32 (2026-12-06)

### Added

- Chat page: on wide screens the list and every open chat are panels of a `MudExDockLayout` (MudBlazor.Extensions): chats open as tabs beside the chat in front, can be dragged side by side, resized and closed. A chat in a tab behind another marks nothing read until it comes to the front and shows its unread count on the tab. Phones keep the list or one chat with a back arrow. See [Chat](../modules/chat.md#panels-windows-and-the-chat-app).
- Chat: *Open in own window* in the head of a chat and of a mini chat moves it into a browser window of its own (`/chat/app?c={id}&solo=1`), *Open the chat in its own window* above the list opens the whole chat there. The windows are pages of their own with their own realtime connection, so they stay live when the page that opened them navigates or closes. `ChatDock.PopOutAsync(conversationId?)` and `ChatDock.CanPopOut` open them from own components.
- Chat app: `/chat/app` (new library page key `chat-app`) is the chat without navigation, filling the window. Its pages link their own web manifest (`/bff/pwa/chat.webmanifest`, icon `/bff/pwa/chat-icon`, name *{App} Chat*, scope `/chat/app`), so Chrome and Edge install the chat as a second app beside the app (*Install the chat as an app* above the list once the browser offers it). Needs the installable app (`CoworkeePwa`); nothing to change in apps that have it.
- Chat page: the arrangement of the panels (open chats, side by side or as tabs, sizes, the tab in front) is kept per user and browser and comes back after a reload; chats the user may no longer see are left out (`ChatPanelLayout`).
- Chat: no second notice: the user's windows in the same browser tell each other which chats they show (`ChatPresence`, a `BroadcastChannel` per user), and a new message shows no snackbar while its chat is on screen in any visible window (panel in front, mini chat, window of its own, chat app).

### Changed

- Chat page: it takes exactly the room below the page header down to the footer (the main content of the library's layout is as high as the window while the chat page shows); before, the panels could leave empty room below or push the page beyond the window. The head of a chat, its actions (members, rename, add people, leave, hide) and search moved from the page into the component `ChatPanel`; `ChatThread` has the new parameter `Visible`.

### Fixed

- `coworkee update` raises the app's own Nextended pins in `Directory.Packages.props` (`Nextended.CodeGen`, `Nextended.Aspire.Hosting.*`, ...) that are older than the Nextended version of the new Coworkee packages (read from the nuspec of `Coworkee.Core`); before, a pin left behind failed the restore with NU1605 (for example `Nextended.Aspire.Hosting.AspireUI` 10.1.73 with Coworkee 0.1.31). Newer pins stay; offline the pins stay unchecked with a note.

## 0.1.31 (2026-12-06)

### Breaking

- Chat: the new column `cw.ChatMembers.HiddenAt` (a chat the member took off his list): apps with chat add a migration (`coworkee migrations add ChatHidden`). `IChatApi` has the new members `FindPeopleAsync` and `HideAsync` (own implementations add them).

### Added

- Chat: *Hide chat* in the menu of a direct chat or the chat of a group takes it off the own list and marks it read (`POST /api/v1/chat/chats/{id}/hide`, `HideChatCommand`). A direct chat comes back with the next message, the chat of a group when someone mentions the user (its other messages count as unread for nobody and reach him neither live nor as a snackbar), both when he opens it again from *Chat with…* or *Chat of a group* or writes in it. A free group chat is left instead (*Leave group*). The user's other tabs follow at once (event `chat.hidden` with `ChatHiddenDto`, mini chats close). See [Chat](../modules/chat.md#hiding-and-leaving-chats).
- Chat: `GET /api/v1/chat/people?search=&take=` (`FindChatPeopleQuery`, default 8, at most 50) finds people to mention among exactly the people *Chat with…* finds: first and last names starting with the first word first, then names containing it, then matches by email only.
- n8n: the api keeps a credential in n8n that matches the AI settings (Anthropic, OpenAI and OpenAI compatible servers, Azure OpenAI, Gemini, Mistral, Groq, DeepSeek, OpenRouter, xAI; fixed ids such as `coworkeeanthro01`), written at its start and after every save of provider, endpoint or key, deleted when the key is cleared; n8n's AI nodes use the app's provider. The app host gives n8n a key of its public API limited to credentials (new parameter `{app}-n8n-public-api-key`, generated by `coworkee deploy` like the other n8n keys) and the api `Coworkee:N8n:Url` and `Coworkee:N8n:ApiKey`. Needs Nextended 10.1.74 (`WithOwnerApiKey`). See [n8n](../hosting/n8n.md#ai-models-in-n8n).

### Fixed

- Chat page: it had a fixed height of 70% of the window and left empty room below; it now fills the window below the page header (at least 420 px). In a narrow list column the buttons next to the search ran out of the panel and were cut off; they move below the search now. The head of an open chat keeps its buttons, the member count (*Show members*) and the menu inside the panel; only the name gives way with an ellipsis.
- Chat mentions: `@` asked the server on every key and showed whichever answer came last, so a slow answer to `@a` could replace the list for `@anna`; a search now waits for a pause of 150 ms and a newer search answers for older ones. The suggestions took the first eight people with a direct chat whose name *or email* contained the term, so a recent chat partner with the term in his email address (for example the company domain) pushed the person named so out of the list; they now come from the people search above, best matches first. With the Quill editor names with umlauts, dots or spaces could not be typed after `@`. A failing search shows no suggestions instead of an error in the editor.
- Chat: the last member leaving a free group chat did not hear of it in his other tabs; they drop the chat now.

## 0.1.30 (2026-12-06)

### Fixed

- Webhooks page: the column *Owner* stood behind the actions (it was added once the page knew the user may see every endpoint); it stands next to the address now. *Redeliver* in the deliveries is an icon button with a tooltip like the endpoint actions, its text no longer runs out of narrow lists.

## 0.1.29 (2026-12-05)

### Breaking

- Webhooks: `Webhooks.Manage` covers only the user's own endpoints (list, deliveries, secret, test, redelivery, change, delete); someone else's is not found. The new `Webhooks.ManageAll` (implies `Webhooks.Manage`) covers every endpoint of the tenant as `Webhooks.Manage` did before; the admin role holds it, other roles that should keep seeing every endpoint get it granted (`coworkee update` points at it). Before, a holder of `Webhooks.Manage` could read the delivery log of every endpoint, and with it rows its owner was allowed to read but he was not; now users who see only their group's rows can be given `Webhooks.Manage` safely.
- Webhooks: the owner of an endpoint is the user who created it, changing it no longer takes it over (before, whoever saved it last became the owner, and an administrator who changed a user's endpoint widened its data to his own permissions). The endpoint of an erased user is still taken over by whoever saves it. `WebhookSubscriptionDto` has `OwnerId` and `Owner`, `WebhookInfoDto` has `AllEndpoints`; the list shows the column *Owner* to holders of `Webhooks.ManageAll`.
- Texts: "Manage webhook endpoints and read their deliveries" -> "Manage own webhook endpoints and read their deliveries", new "Manage every webhook endpoint of the tenant"; "...they receive only what the person who saved them may read." -> "...they receive only what the person who created them may read."

## 0.1.28 (2026-12-05)

### Breaking

- Midway signs in at the auth server itself (OpenID Connect, client `{app}-midway`, administrators of the system tenant only, as Midway's admins) instead of behind oauth2-proxy: the resource `midway-signin` is gone, the dashboard and the *Services* page link `midway`, a deployment publishes Midway itself (on Azure `https://midway.<environment domain>`, with Compose `127.0.0.1:8104`). Apps change the `midway-signin` line of their `LOGIN.md` (`coworkee update` points at it). The image is pinned to `ghcr.io/fgilde/midway:v0.1.5` (`CoworkeeApp.MidwayImageTag`).

### Fixed

- Midway's capture listener could not be reached from outside a deployment: its own port is internal (Azure Container Apps publishes one HTTP port per app), and the sign-in proxy stood in front of everything else. Midway 0.1.5 answers on the UI's port under `/capture/{listener}/...` without sign-in; `Coworkee:Midway:CaptureUrl` is that path (`{Midway}/capture/capture`), so webhooks of other systems and `curl` reach it at Midway's public address and the endpoint dialog's *Send to Midway* goes there too. The webhooks trust exactly that path, not Midway's UI or API beside it.

## 0.1.27 (2026-12-05)

### Fixed

- `coworkee deploy azure` generates the keys of the tools too (`<app>-n8n-encryption-key`, `<app>-n8n-api-key`, `<app>-openwebui-secret-key`): with n8n the deployment failed (`ContainerAppSecretInvalid`: Container Apps refuses an empty secret). `coworkee deploy compose` generates Open WebUI's secret key as well.

## 0.1.26 (2026-12-05)

### Fixed

- Elsa: workflows started no more when the API came up before its database existed (tests that create the database after the host, apps whose API starts before the migrations): Elsa's startup tasks (its migrations, trigger indexing) took the app's database lock (0.1.25), which failed on the missing database, and Elsa never runs them again. The database lock (`IDistributedLock`) now holds nothing until the database exists (SQL Server 4060, Postgres 3D000); EF Core's migrations lock themselves.

## 0.1.25 (2026-12-05)

### Breaking

- Chat: creating a free group chat needs the new permission `Chat.Groups.Create` (*Create group chats*, implies `Chat.Use`); give it to the roles that should keep creating groups (the template's `DemoSeed` gives it with `Chat.Use`). Only admins of a free group chat (the creator first, `ChatMember.IsOwner`) rename it and add people; before, every member did.
- Chat: `GET /api/v1/chat/contacts` returns a page (`search`, `skip`, `take`, default 50, at most 200): people with a direct chat first, then the others by name; before, it returned every active user of the tenant. `IChatApi.GetContactsAsync(search, skip, take, cancellationToken)` replaces `GetContactsAsync(cancellationToken)`; `IChatApi` has the new members `GetChatGroupsAsync`, `OpenGroupChatAsync`, `GetMembersAsync` and `SetOwnerAsync` (own implementations add them).
- Chat: the new column `cw.ChatConversations.GroupId` (with a unique index per tenant): apps with chat add a migration (`coworkee migrations add ChatGroups`).

### Added

- Chats of groups: every group of the user has a chat, created when its first member opens it (*Chat of a group*, `GET /api/v1/chat/groups`, `POST /api/v1/chat/chats/group/{groupId}`). Its members are the group's members, read at every request, so joining or leaving the group (also by import, move or user change) opens or closes the chat at once; with `Groups.MembershipIncludesSubgroups` on, members of a group are in the chats of its sub-groups too. Its name follows the group; the default group has none; `Identity.Groups.ScopeAll` opens no chat. The chat lists and the unread badge reload live when memberships change (`tenant:permissions`). See [Chat](../modules/chat.md#chats-of-groups).
- Free group chats with admins: admins make others admins (`PUT /api/v1/chat/chats/{id}/members/{userId}/owner`, `SetChatOwnerCommand`), one admin always stays, and the longest member takes over when the last admin leaves. The members dialog lists and searches the people of any chat page by page (`GET /api/v1/chat/chats/{id}/members`), with the admin actions in free group chats.
- Setting *Chat only with people of my groups* (`Chat.PeopleOfMyGroupsOnly`, global and per tenant, off by default): people find and add only those who share a group with them (with the groups above and below while memberships include sub-groups); holders of `Identity.Groups.ScopeAll` find everyone.
- `ChatConversationDto.GroupId` and `MemberCount`; `ChatGroupDto`, `SetChatOwnerRequest`.

### Fixed

- Elsa: its locks (migrations, trigger indexing, resuming and dispatching instances) use the app's distributed lock (the database's lock, Redis with `Coworkee:DistributedLock:Provider` = `Redis`) instead of Elsa's file lock in `App_Data/locks` of the working directory. In a container running as non-root (the .NET images run as `app`, `/app` is not writable) Elsa's tenant activation failed with *Access to the path '/app/App_Data' is denied*: no Elsa tables (*Invalid object name 'Elsa.WorkflowDefinitions'*), no C# workflows, an empty page *Automated workflows*. The file lock also held nothing across replicas; now Elsa's migrations run once while further replicas wait. No change in apps. SQL Server application locks with names over 255 characters (Elsa names locks by type names) are shortened with a hash instead of being cut, where two names shared one lock. See [Elsa workflows](../modules/workflows-elsa.md#several-instances).
- Webhooks: the column `cw.WebhookSubscriptions.FilterMode` has the default `NewStateMatches`, so a migration that adds it fills existing rows with it, not `''` (such rows read as `NewStateMatches` anyway). Apps with Coworkee.Webhooks add a migration (`coworkee migrations add WebhookFilterModeDefault`); apps already on 0.1.24 may set `''` rows with `UPDATE cw."WebhookSubscriptions" SET "FilterMode" = 'NewStateMatches' WHERE "FilterMode" = ''` (Postgres; SQL Server without the quotes).
- n8n: the template's sample workflow `coworkee-products.json` strips the quotes small models put around the generated description (as the demo app's flow does). Apps that use it may take the line from the template.
- API: a request an endpoint cannot read (`GET /api/v1/alerts/occurrences?ruleId=abc`, a body that is no JSON) answers `400` problem details with the reason (code `request.invalid`) in every environment; in Development it was a `500`, in Production a `400` without a body. Coworkee sets `RouteHandlerOptions.ThrowOnBadRequest` for that. See [HTTP API](../web/http-api.md).
- CLI: `coworkee add` adds the template's `PackageVersion` to `Directory.Packages.props` for every package a project references that the props do not list (an app with its own props got `<CoworkeePackage Include="Coworkee.Developer" />` without a version and failed to restore with NU1010), and takes the administrator password from `LOGIN.md` when the app set its own in `DemoUsers.cs`, so the password the template generates anew no longer makes `.rej` files of `LOGIN.md` and `DemoUsers.cs`. See [Changing an existing app](../getting-started/cli.md#changing-an-existing-app).
- Chat with thousands of people: *Chat with…* loaded and rendered every user of the tenant at once (each with an avatar, its picture and presence), which froze or crashed the browser. The people picker, `@` mentions and the command palette now search on the server a page at a time (debounced while typing, *Show more*, virtualized lists); the chat list and the members are virtualized too. The chat page and the unread badge count new messages in place instead of reloading every chat (or the unread count) for every message, and chats of groups send read marks only to the reader's own tabs.

## 0.1.24 (2026-12-04)

### Added

- Midway, a debugging proxy like Fiddler, as a tool of the app host: `options.UseMidway()` (template option `midway`, `coworkee new --midway`, `coworkee add midway`, Studio card, `--without midway` for a deployment) runs Midway (Nextended.Aspire.Hosting.Midway) with a decrypting forward proxy and a capture listener, its data (rules, settings, the CA) in a volume of the app, its UI behind oauth2-proxy (`midway-signin`, administrators of the system tenant). The services get its addresses (`Coworkee:Midway`), and with them the global setting *Route outgoing requests through Midway* (`Midway.RouteOutgoingRequests`, off by default, default from `Coworkee:Midway:RouteOutgoingRequests`) sends the outgoing calls of every `IHttpClientFactory` client through it at runtime, without a restart (`MidwayRouting`, Coworkee.Settings); calls inside the system go out directly. HTTPS is accepted only for certificates that chain to the CA downloaded from that Midway, nothing is trusted machine-wide. Webhook deliveries keep their network protection (the destination is checked, the connection goes to exactly Midway's forward proxy), the webhook dialog offers the capture listener (*Send to Midway*, `WebhookInfoDto.MidwayCaptureUrl`), and exactly its address is trusted. Deployed with an auth server only; on Azure the listeners are internal TCP ports of the app, in Compose the sign-in proxy listens on port 8104. See [Midway](../hosting/midway.md).
- n8n as a tool of the app host: `options.UseN8n()` (template option `n8n`, `coworkee new --n8n`, `coworkee add n8n`, Studio card, `--without n8n` for a deployment) runs n8n 3.4.3 with its database on the app's Postgres server (its own Postgres next to SQL Server, SQLite next to SQLite), a data volume and a generated encryption key. Administrators of the system tenant sign in once: oauth2-proxy (`n8n-signin`) at the auth server, then n8n's auto-login hook signs the browser in as n8n's owner (the app's administrator, managed by n8n on every start) with the browser's own session; n8n's sign-out ends the session at the auth server and the proxy; webhooks, forms and the MCP trigger pass without sign-in. n8n knows the system (`$env.APP_API_URL`, `APP_WEB_URL`, `APP_AUTH_URL`, `APP_OLLAMA_URL`, ...) and gets credentials for the app API (the key of the service user `n8n@service.invalid` with the permissions of `options.WithN8nPermissions(...)` only), Ollama and RabbitMQ. Its database is owned by a role of its own on the app's Postgres server (next to SQL Server or SQLite it keeps SQLite in its volume, also on Azure Files); no secret reaches n8n's `$env` (passwords and keys as `*_FILE`). `options.SendWebhooksToN8n(path, events)` sends the app's webhooks to n8n while running; the template's sample workflow describes new products end to end. Services page entry, deployment with public address `<app>-n8n-signin-url` (Compose port 8103). See [n8n](../hosting/n8n.md).
- `Coworkee:ApiKeys:Provisioned:{name}`: keys of a service user of the system organisation with its own permissions, kept by the migrations with a secret of the app host (hash only) and renewed by the running app, see [API keys](../security/api-keys.md#keys-for-the-tools-of-the-system). `Coworkee:Webhooks:Provisioned:{name}`: endpoints the migrations keep in the system organisation (found again when the address's port changes), and `Coworkee:Webhooks:TrustedUrls`: addresses of the system's own tools that skip the https, port and private network rules, see [Webhooks](../modules/webhooks.md#configuration).
- Extended attributes in backend code: `IExtendedAttributes` (scoped) reads and writes single attributes of a registered entity from the app's own code, without user permission checks and inside the unit of work (the pipeline saves; elsewhere `IUnitOfWork.SaveChangesAsync`): `GetAsync<T>`, `SetAsync` (one key, the others stay; `null` removes), `RemoveAsync`, `GetAllAsync` (by key) and `GetManyAsync<T>` (one key of many entities in one query), each with the entity or its type and id; `ExtendedAttributeDto.GetValue<T>()`. Values map onto the existing columns (strings to `Text`, numbers to `Decimal`, dates to `DateTime` in UTC, everything else to `Json`); no migration. `ExtendedAttributeRegistration.ClrType` names the registered class. The module page no longer claims that row filters of the OData set are skipped (they are checked). See [Extended attributes](../modules/extended-attributes.md#in-backend-code).
- Workflows: approvals take deadline, reminder and four eyes per entity (`ApprovalStep.Options(context => ...)` returning `ApprovalOptions`, evaluated when the approval starts and four eyes again at the deadline) and escalation users found from the entity at the deadline (`EscalateToUsersFrom(context => ...)`), e.g. from the app's settings; fixed `DueIn`, `RemindAfter`, `NotByRequester` and `EscalateTo` stay the fallback. See [Workflows and approvals](../modules/workflows.md#approvals).
- Workflows: a new entity takes several transitions in one unit of work: `WorkflowEngine.LoadAsync` finds the workflow row an earlier transition of the same unit of work added (before, the second transition added another row and the save failed on its unique index).
- Database backups work on SQL Server too (Azure SQL included): the tables as rows in a compact binary form, read in one snapshot transaction where the database allows it, restored with `SqlBulkCopy` while the foreign keys are off and checked again before the commit; the manifest records the engine and a restore refuses a backup of the other engine. The template option `backup` and `coworkee add backup` take `--database sqlServer` as well. See [Database backups](../modules/backups.md).
- Rule alerts, review round: a failing rule records why and waits longer (twice its interval, up to a day) while the tenant's other rules go on; each rule runs under a lock of its own (also *Check now*, which answers 409 while the job checks it); the checks write the new table `cw.AlertRuleStates` (with a concurrency token) instead of the rule, so they change no audit stamps and never overwrite a rule saved meanwhile; Changed alerts end by themselves after `ChangedClearAfter` (a day) without a new change; recipients without `Alerts.View` get the rule's link or none instead of the alerts page; viewers see only rules whose set and fields they read, with their own open counts; an alert keeps the set and fields it was raised with (`AlertOccurrence.Fields`, also in `AlertRaised`/`AlertCleared`); changes of the app's rows are checked by the background job `AlertSignalJob`, not in the outbox batch, and `IAlertSignals.ChangedAsync` throws when a rule could not check a change; rules of inactive owners and tenants stop; values are read as their property's type (enums by name); a save never fails for the watched fields; links refuse whitespace and control characters; recipients without row filters cost no query.
- `IEntityRowEvent` (Coworkee.Domain): a domain event about a row that names the fields its data shows; webhooks send it without the values to owners who may not read all of them, and with `WhenRowIsGone` also for deleted rows.
- Rule alerts (new package `Coworkee.Alerts`, template option `alerts`, `coworkee add alerts`): a rule watches an entity set of the app (also of external DbContexts) with the filter of the query builder and a condition: every matching row, *Overdue* (a date older than a period, optionally while another field is empty), *No update* (a date older than a period) or *Changed* (a field moved by more than a period or an amount). The job `coworkee-alerts` checks due rules every minute under the distributed lock, capped per run; Changed rules follow the saves of the app (an outbox signal per watched field) and `IAlertSignals.ChangedAsync` for rows of other systems. One open alert per rule and row (unique index), it ends when the row no longer matches (a Changed alert when acknowledged) and the row may alert again; recipients (users, roles, groups) get the notification type `alert` in the app and by mail as they choose, each only for rows and fields he reads himself; rules are read as their owner. Domain events `AlertRaised`/`AlertCleared` (webhook events `alert.raised`/`alert.cleared`, a signal name for workflows). Page *Monitoring > Alerts* (open alerts with acknowledge, rules, history, live) with a rule editor and a live preview; permissions `Alerts.View` and `Alerts.Manage`; history in the retention target `alert-history`. See [Rule alerts](../modules/alerts.md).
- `EntityQueryRules.UnreadableAsync` (Coworkee.OData): the first field of a list the current user may not read (protected property, related set without permission), shared by webhook filters and alert rules. `WebhookFilterEditor` takes its fields from `LoadFields` when given.
- Webhooks v2: `webhooks.AddAllEntities()` sends events of every entity set of the app's modules (the library's own sets left out) and of every set watched with `AddRealtimeWatch`; `Exclude<T>()` leaves some out. Watched sets become events from what the watch already reads (no second poll): changed rows are `updated`, rows whose created-at date falls in the window `created`; a set an endpoint wants is read while no page follows it, a burst of more than `MaxEvents` rows is sent in chunks (up to 10,000 rows per look, beyond that a warning), and the same change found by several instances is sent once. While an endpoint wants the set, the watch keeps its place in the new table `cw.RealtimeWatchMarks` (forward only) and goes on from it after a restart or deploy, at most `CatchUp` (24 hours) back; an older place starts at the limit with a warning naming the skipped window. `IRealtimeWatchListener` lets other modules hear the changed rows. See [Webhooks](../modules/webhooks.md#all-entities-and-watched-sets).
- Webhook filters: per endpoint and entity set the rules of the data filter editor (same fields, operators, value inputs and row pickers), with the match mode *new state matches* (default) or *starts to match*; a created row is checked in its new state, a deleted row in its last state, relative dates as of the change; *starts to match* takes rules on the row's own properties only. Filters are read as the endpoint's owner: rows he may not read never pass, a rule on a property he may not see is refused, and while his row rules narrow the set a filtered endpoint gets no hard deletes. `WebhookOptions.Filters` (default `true`) and its setting stop adding and changing filters; stored ones keep applying. API `GET /api/v1/webhooks/fields/{set}`, `GET /api/v1/webhooks/info`; `WebhookRequest.Filters` and `FilterMode`. See [Webhooks](../modules/webhooks.md#filters).
- `webhooks.WithAdminUI()`: the tab *Settings* of the webhook page overrides every value of `WebhookOptions` for every instance at once (settings group `Webhooks`, global, audited; the code values are the defaults and *Reset* goes back to them), with a warning while https, private networks or extra ports weaken the network protection. See [Webhooks](../modules/webhooks.md#settings).
- Webhook page: a new create/edit dialog with events grouped by entity (search, all of an entity, created/updated/deleted chips, domain and app events in their own groups), the filters, the secret (show and rotate), a test delivery that shows request and response, and *How to verify* with samples in C#, Node and Python. The endpoint list updates live (`WebhookSubscription` is `[Realtime(Webhooks.Manage)]`).
- `EntityQueryRules` (Coworkee.OData): rules of the query builder on an entity set, parsed and translated like data filters, for other modules' filters. `FilterFields` (Coworkee.Client.Blazor) gives the query builder the fields and row pickers of the data filter editor.
- Elsa timers: *Delay*, *Timer*, *Cron* and *Start at* (Elsa.Scheduling 3.9) run as Hangfire jobs of the app, in its shared job storage: one job per timer whichever API instance schedules it; under the distributed lock a timer whose job waits is left alone and a one-time timer that ran for its time is not scheduled again, so restarts and several replicas do not run a timer twice. Only the job a timer points to runs (a retry after its successor was planned, a requeue and a job of an unscheduled timer do nothing); a trigger's timer starts its workflow only while the version is published, and Elsa's requests reach the job whole. *Cron* is a recurring job, *Timer* plans its next run after each run (after a pause the first due time after now). Elsa's clock is the app's `TimeProvider`. See [Elsa workflows](../modules/workflows-elsa.md#timers).
- Elsa signals: the trigger *Signal received* and `IWorkflowSignals.SendAsync(name, entityType, entityId, payload)` start workflows from the app's own events (in the sender's tenant) and resume the instances of the sender's tenant that wait for a signal, for one entity when *Entity id* is set; the signal goes through the outbox with the save of the unit of work, one message per kind of receiver. See [Elsa workflows](../modules/workflows-elsa.md#signals).
- Switching Elsa workflows on and off: the page *Administration > System > Automated workflows* (`/admin/workflows`, `Workflows.Elsa.Manage`, system tenant only) lists every definition with its origin (C# or designer), versions, running and failed instances, who switched it last, a switch and a link into Elsa Studio; it updates live after every publish and retract. Switching is Elsa's *Publish*/*Retract*, in Studio as on the page; switching on publishes again the version that ran before (not a newer draft). The switch is kept in the new table `cw.WorkflowSwitches` (audited), so a switched-off C# workflow stays off after a restart; without the table the page warns and switching lasts until the next restart. API `GET /api/v1/workflows/elsa/definitions`, `PUT /api/v1/workflows/elsa/definitions/{definitionId}/enabled` (`GetElsaWorkflowsQuery`, `SwitchElsaWorkflowCommand`), client `IElsaWorkflowsApi`, page key `elsa-workflows`. See [Elsa workflows](../modules/workflows-elsa.md#switching-workflows-on-and-off).
- Elsa: `AddCoworkeeElsa(e => e.Watch<T>(...))` takes sets watched with `AddRealtimeWatch<T>` too: their changed rows start *Entity changed* (an `IRealtimeWatchListener`), once however many instances find the change; types of the app's own database keep starting it from their saves only.
- Notifications of workflows: the notification type `workflow` (*Workflow messages and approvals*, `WorkflowNotifications.Type`) is registered, so users choose in-app, mail or off for approvals, reminders and Elsa's *Notify*; *Notify* has the input *Notification type* for a type of the app.

### Changed

- Aspire 17.0.1 (a patch release: dashboard fixes, DCP 0.27.5, no API changes): new apps take the app host SDK, `Aspire.Hosting.Testing` and the Aspire packages at 17.0.1, `coworkee update` (rule 0.1.24) moves existing apps; Nextended's Aspire packages follow with their next release.
- Sign-in proxies of the tools (Kibana, SigNoz, Redis Commander, RedisInsight, Prometheus, n8n) ask for `offline_access` and refresh every five minutes (`OAUTH2_PROXY_COOKIE_REFRESH`), and the auth server re-checks `SystemAdministratorsOnly` on the refresh-token grant: an administrator who loses the role loses the tools within minutes. New apps with AspireUI pin `Nextended.Aspire.Hosting.AspireUI` 10.1.72 like the library (10.1.71 failed restore with NU1605); the 0.1.24 upgrade rule moves existing apps.
- Webhooks: `WebhookOptions.DomainEvents` maps `AlertRaised` and `AlertCleared` to `alert.raised` and `alert.cleared` by default, so the event catalog of every app lists them next to `workflow.transitioned`; only apps with Coworkee.Alerts send them.
- Webhooks: the table `cw.WebhookSubscriptions` has the new columns `Filters` and `FilterMode`: apps with Coworkee.Webhooks add a migration (`coworkee migrations add WebhookFilters`). `CoworkeeWebhooksModule` depends on `CoworkeeODataModule`. `IWebhooksApi.SendTestAsync` returns the id of the test delivery, and `IWebhooksApi` has `GetInfoAsync`, `GetFilterFieldsAsync` and `GetDeliveriesAsync(subscriptionId, take)`: own implementations add them. The outbox message of an entity change carries, only for sets an endpoint of the tenant filters, the values of the properties the filters name before and after the change (`WebhookEntityChanged.Before`/`After`). `WebhookRequest.FilterMode` is nullable and `Filters` null keeps the stored ones; `IWebhooksApi.GetDeliveryAsync` and `GET /api/v1/webhooks/deliveries/{id}` read one delivery. Deliveries use a public and a private HTTP client (`WebhookDeliveryJob.PrivateHttpClientName`) without the client's 100 s timeout. `SettingGroupBuilder.Add(..., check:)` and `SettingDefinition.Check` validate a setting's value on save. Deliveries check the address against the settings that apply then, so a stricter setting applies to saved endpoints too.
- Realtime: `AddRealtimeWatch` adds the table `cw.RealtimeWatchMarks`: apps with a watch add a migration (`coworkee migrations add RealtimeWatchMarks`); without it a restart starts the watch from the newest rows, as before. `RealtimeWatchBuilder.CatchUp` sets how far back a restarted watch goes on.
- Template: with `--webhooks` the app configures `AddCoworkeeWebhooks(webhooks => webhooks.AddAllEntities().WithAdminUI())` in its database module instead of `Entity<Product>()` in the catalog module.
- Navigation: *Administration > Identity* lists *Roles* before *Groups* (Users, Roles, Groups, ...). A navigation arranged on *Administration > Navigation* keeps its own order.
- Workflows: the new table `cw.WorkflowSwitches` (switched-off Elsa workflows): apps with Coworkee.Workflows add a migration (`coworkee migrations add WorkflowSwitches`); without it no workflow can be switched off and all start as published (a warning is logged). The notification type `workflow` is registered: a user who sets it to *off* gets no approval notifications any more, one who ticks mail gets them by mail. `Coworkee.Workflows.Elsa` references `Elsa.Scheduling` 3.9.0.
- Elsa is managed from the system tenant only: its API under `/api/elsa` (Studio, execute), the page *Automated workflows*, the switch API and the link to the designer answer 403 to users of other tenants, also with `Workflows.Elsa.Manage`; the navigation entries are host-only. Definitions and instances are global, so an administrator of one tenant changed and ran what every tenant depends on.

### Fixed

- Extended attributes: saving a date in the attribute editor failed with 500 on Postgres outside UTC: the editor sends the browser's offset, which `timestamptz` refuses. Dates are stored in UTC now.
- Elsa workflows: a wait of *Workflow state reached*, *Entity changed*, *Wait for approval* or *Signal received* went on at once with a transition, change, decision or signal of the last ten minutes that had met no wait (Elsa's bookmark queue kept every such stimulus and resumed waits stored later with it, and its worker checked them all again after every saved bookmark or instance). Such a stimulus now resumes only waits that began before it (one whose run had not stored it yet) and leaves the queue after one minute; a wait goes on only with what happens while it waits.
- Reporting: the report entries of the navigation (`report:id`) that were disposed while they still subscribed to their realtime topics failed with *Collection was modified*, or kept a subscription that was made after the disposal.
- Provisioned API keys (`Coworkee:ApiKeys:Provisioned`, n8n's credential) could do nothing: without `Scopes` the key had none, and a key grants nothing without scopes or while its user lacks `ApiKeys.Create`, so every call of n8n's sample workflow got 403. The service user now also holds `ApiKeys.Create` and the key is narrowed to `Scopes`, else to `Permissions`.
- Data protection in apps with Elsa workflows: Elsa's SAS tokens named the application "Elsa Workflows" in the API, after the infrastructure had named it `Coworkee`. The API then protected under another name than the migrations and the auth server, and neither could read the other's payloads ("The payload was invalid"): deliveries to a webhook endpoint the migrations provision (n8n's sample endpoint) failed, a secret setting saved in the API read as unset in the auth server. Every host now keeps `Coworkee`, set after every other configuration; what the API protected under Elsa's name before still reads.
- Extended attributes: the column `cw.ExtendedAttributes.Decimal` has an explicit precision, `decimal(38,18)` (Postgres `numeric(38,18)`); SQL Server used its default `decimal(18,2)` and rounded every value to two decimal places. Values are returned without trailing zeros. Apps with `Coworkee.ExtendedAttributes` add a migration (`coworkee migrations add ExtendedAttributeDecimals`; `coworkee update` lists it). The CLI refuses an upgrade rule with a key twice instead of keeping the last one; the 0.1.24 rules for rule alerts and `cw.WorkflowSwitches` were merged into one rule that way and are two again.
- Sign-in: the right password of an account that waits for activation (or was deactivated) now says *This account is not active yet or was deactivated.* instead of *Email or password is not correct.*, which made a newly registered user think the password was wrong; a wrong password keeps the usual answer and counts towards the lockout. The security log reason is `Inactive`. Checked on the way: `Account.RegistrationRequiresActivation` holds on every path (wizard with and without email confirmation, external sign-up, password, passkey, external sign-in, refresh token, API key, impersonation), and a changed setting counts for the next registration (within a minute on another instance without Redis).
- Data filter rules (`EntityQueryRules.UnreadableAsync`, webhook filters, alert rules): a field through a collection navigation (`Lines.Product`) needs the permission of the collection's set; it was skipped.
- Backups page: *Upload backup* and *Create backup* stand in one aligned row; the upload button had a drop zone of its own above it. A backup file dropped anywhere on the action row or the list uploads it, a dashed outline and a hint show where to drop. The page streams the file to the API instead of reading it into memory first.
- Local copies: the dialog of a set uses MudBlazor's select for *Local copy* and *Default mode*. MudEx's `MudExSelect` (9.14) validates 30 ms after a selection on the thread pool; where rendering is not single threaded (bUnit, Blazor Server) that raced the form's render, which then failed with a `NullReferenceException` in `EditContext.GetValidationMessages` (a flaky test in CI).
- Virus scan: an app that wires `Coworkee.Storage` itself (the template with Azure Blob storage replaces the storage module) keeps ClamAV. The scanner was part of the storage module and went with it: no container started and the services got no `ConnectionStrings:antivirus`, so uploads went unscanned. It is now wired on its own for every service with Coworkee.Storage.
- Services page: the OpenTelemetry collectors (Grafana's and SigNoz's) no longer read *Unreachable*. The page took their first endpoint, OTLP over gRPC, which answers no plain request; it now takes their OTLP over HTTP endpoint (gRPC endpoints come last).
- Services page: while the tools of the app start, it no longer reports *did not answer, its services are missing* for the app or AspireUI. The probes went through the resilience handlers the service defaults add to every client; failing probes opened the circuit breaker, every later probe threw `BrokenCircuitException` and the whole source counted as unavailable. The probe client now runs without them and shows each service with its own state.
- SigNoz starts locally again (Nextended.Aspire.Hosting.SigNoz 10.1.72): without a data volume it stopped with *unable to open database file*, the image has no folder for its SQLite file.
- RabbitMQ management UI: the sign-in at the auth server no longer ends in *Not authorized* on Azure. RabbitMQ refused the wildcard certificate of the Container Apps environment when it loaded the auth server's keys (`hostname_check_failed`); it now accepts wildcard names (`auth_oauth2.https.hostname_verification = wildcard`). Redeploy to apply.
- Studio: the preset *Everything* turns on every switch of the option catalog, also the ones added after it (SigNoz was off), and every API reference UI (Swagger, Scalar and Redoc; none was chosen). Only *git init* and the teardown workflow stay off.
- Data filter editor: a rule saved through the API on a path through more navigations (`Parent.Widget.Quantity`, `Parent.Brand.Id`) gets the value input of its type (a number, the row picker of a key, ...) instead of a text field, whose string the save refused. `GET /api/v1/data-filters/fields/{set}` takes such paths (`?path=Parent.Brand.Id`) and lists them with their resolved type, reference and protection. `ICoworkeeApi.GetDataFilterFieldsAsync` has the parameter `paths` before the cancellation token: a call that passes a token by position names it (`cancellationToken:`).
- SDK downloads: the README and code samples take a forwarded address only when it is one: `X-Forwarded-Proto` `http` or `https`, `X-Forwarded-Host` a plain host with an optional port, `X-Forwarded-Prefix` a plain path by the rule of the API docs; anything else (`shop.example.com@evil.example`, `//evil.example`) gives way to the request's own value.
- Elsa: activities act only as users the app authenticated. *Run as* of *Notify*, *Run transition* and *Send command* acted as whoever the outbox ran as (the user was set inside an async helper), and an empty *Run as* took user, tenant and impersonator from the workflow input, which Elsa's execute API accepts from the caller. Every start and resume now stamps the instance with the authenticated actor (all three, also after a resume), *Run as* takes only users of the instance's tenant, and a deactivated starter no longer faults *Notify* after a delay (it notifies as the system in the instance's tenant; *Run transition* and *Send command* refuse).
- Elsa: a running instance that waits with *Workflow state reached* or *Entity changed* goes on only for a transition or change of its own tenant; another tenant's resumed it. As triggers both still start on any tenant's, in that tenant. Waits from before are moved to their instance's tenant when the API starts; a wait whose tenant cannot be determined (instances started before this version keep no tenant) stays as it was, goes on as before until it finishes and is logged as a warning.
- Elsa: retracting a C# workflow in Elsa Studio stops it. Elsa built C# workflows as published whatever was stored and indexed their triggers again on retract, so the workflow kept starting.
- Rule alerts: numbers read without the zeros of a column's scale. A change read *Rate changed from 119.0000 to 159* (the old value came from the database with the column's scale, the new one as it was sent) and the rule editor showed *Changes by more than* as 25.0000 (the amount's own column scale). Both values of a change and the amount are written invariant without trailing zeros now (*119*, *12.5*); dates stay as before.
- Rule alerts: saving a rule checks its recipients. A role named differently from every role of the organisation (*Administrator* while the role is *admin*), an unknown or inactive user or an unknown group saved without error and then notified nobody; create and update now answer 400 naming the recipient (*Unknown roles: Administrator.*). Roles are compared as when the rule notifies. The preview does not check recipients.
- Elsa: workflows drawn in Elsa Studio with *Entity changed* on products or brands started nothing in a new app with the samples: the template watched no entity type, and *Entity changed* starts only for types of `AddCoworkeeElsa(e => e.Watch<T>(...))`. The API of a new app with Elsa and the samples watches `Products` and `Brands`; publishing a workflow whose *Entity changed* names a type nobody watches (also a name in other case) logs a warning. Designer workflows themselves were fine: tests now publish Studio-style JSON definitions through Elsa's API and start them with *Entity changed* (created, updated) and *Workflow state reached*; the Elsa page explains the start (*Trigger workflow*, `canStartWorkflow`), the names and the watch.
- Docs and XML docs: the examples no longer use the names of one app built on Coworkee. Sets another system writes are an ERP's stock items (`StockItem`, `ErpPermissions.StockItems.View`, `UpdatedAtUtc`), the external database is `ShippingDbContext`, route aliases map `IAuditable.CreatedAt`; shipments stay as the sample domain. Measurements keep their numbers without the app's name. No behaviour or API changed.

## 0.1.22 (2026-12-03)

### Changed

- CMS pages: an icon from the picker is saved; the column held 200 characters and most Material icons' SVG is longer, so the save answered `400`. `SaveCmsPageRequest.IconLength` is now 4,000: apps with `Coworkee.Cms` add a migration (`coworkee migrations add CmsIconLength`). Icons typed by administrators (navigation, app bar, page icons, `NavIcons.Safe`) draw the name of a Material icon (`HelpOutline`, `Filled.Help`, `Icons.Material.Rounded.Help`) as its SVG instead of a blank; a single word that names no Material icon now gets the fallback icon, font icon classes with a hyphen or a space (`fas fa-home`) stay. Search hits take the same names (`NavIcons.Material`).
- Template: the app's own navigation group *Communication*, which held only *Chat* and repeated name and icon of *Administration > Communication*, is gone; *Chat* is the library's top-level entry with its own icon again. Existing apps may remove `.Place("/chat", Communication)`, `OrderGroup(Communication, …)` and `IconForGroup(Communication, …)` from their `{App}Navigation.cs`.
- Rate limits: before the migration of `cw.RateLimits` every change of a rule answers `409` (`rate_limits.table_missing`) like the list, instead of a 500; the routes, the request log's limits and the preview keep showing the built-in rules, which apply. The first change of a built-in rule is saved by the pipeline like every other (two at the same time still both succeed). An IPv6 caller counts per /64 subnet under a per-IP limit, a mapped IPv4 address as the IPv4 address. The page *Rate limits* notes when the in-memory counters are full (`RateLimitingStatusDto.CountersFull`, `IRateLimitCounters.IsFull`).
- Data protection: two migration runs at the same time create one key of the shared ring, under a database lock (`DataProtectionKeyRing.EnsureCurrentKey` is now `EnsureCurrentKeyAsync`). A secret setting whose key this process does not know is told apart by the key id of the payload, no longer by an English exception message: the error log says whether the key storage has the key (restart the service) or not (the services do not share the key storage).

### Fixed

- Code editor (CMS pages, mail templates, themes and every other `CodeEditor`): the full-screen view opened with the text `_value` instead of the content, and its first edit replaced the content with that text. It edits the content now.
- Redoc: the dark mode toggle loads the page again in the other mode instead of starting a second Redoc over the first, which kept running unseen (Redoc cannot unmount); framed by the developer portal the address follows (`?theme=`). The chevron of *Authorizations* is light in dark mode.
- API docs: behind a web host under a path base (`/app`) Swagger UI's *Try it out* calls `/app/api/...`; the OpenAPI document names the forwarded prefix (`X-Forwarded-Prefix`, a plain path only) as its server instead of the API's path base.
- CMS pages: the role list names a chosen role the administrator cannot read *Unknown role* instead of showing its id; every message of a refused save is a library text in all languages (FluentValidation's own messages named the field in English); two saves of a page in the same instant answer `409` like a stale `ExpectedVersion` instead of `500` (`CmsPage.Version` is a concurrency token, no schema change).
- App bar: the *Sign in* button of signed-out visitors keeps one line on a phone; the app name truncates instead (it shrank to its longest word and wrapped at 390 px).
- SDK downloads: the minute a failed generation is held no longer outlives a stopping app (its timer ends with the app). A generation that ended answers only after its temporary folder is removed (a timed-out one still answers at once).
- Data filter editor: a key field (`BrandId`, `Brand.Id`, the set's key, a linked property) picks rows of the set it points to by their name instead of taking typed Guids as chips, and keys saved earlier read as names; `DataFilterFieldDto.Reference` (`DataFilterReferenceDto`) names that set. Filters may name navigation paths with slashes (`Brand/Name`) and through more navigations, as an OData `$filter` reads them; they are stored with dots in the model's spelling. See [Data filters](../features/data-filters.md#admin-ui).

## 0.1.20 (2026-12-02)

### Added

- Rate limits at runtime: administrators of the system tenant add rules for a route, a policy or all API routes on the new page *Rate limits* (*Administration > System*, page key `rate-limits`, permission `RateLimits.Manage`): limit, window from 1 s to 1 day, fixed or sliding window, per caller or per IP address, more for chosen roles and groups (the most generous rule wins, audience rules only raise a limit for everyone), switch and note. The page lists every route of the API with its effective limits, previews what a user gets and updates live; rules apply on every instance within seconds and share their counters through Redis (per instance without it; while Redis does not answer each instance counts on its own, never a 500). Limited routes send `RateLimit-Policy` and `RateLimit` headers (IETF draft). The request log shows each route's limits (permission `Audit.Requests`, system tenant), highlights `429` rows and offers *Create limit for this route*. API `/api/v1/rate-limits`. See [Rate limiting](../security/rate-limiting.md).
- `CoworkeeDataTable.RowClassFunc`: extra CSS classes per row; the library's class `cw-row-error` tints a row in the error colour. See [Data tables](../ui/data-table.md#row-classes).
- Captcha on the password sign-in and the registration: Google reCAPTCHA v2 and v3, Cloudflare Turnstile, hCaptcha and Friendly Captcha. System administrators add provider configurations with their own keys (the secret key stored encrypted, never returned) on the new tab *Captcha* of *Administration > System > Sign-in* and pick one for the sign-in and one for the registration (settings `Captcha.SignIn`, `Captcha.Registration`, Global and Tenant); *Test* shows the widget from the auth server (`/bff/captcha-test`, `/Account/CaptchaTest`) and the provider's verdict (*Passed*, *Rejected*, *Misconfigured*, *Unavailable*). The auth server verifies the token before the password or the new account (5 s, fail closed unless `Captcha.FailOpen`), logs refusals as `CaptchaFailed` and adds only the active provider's origins to its content security policy; the widget follows the page's language and color mode in all seven layouts, and a form with an unsolved widget is not sent. Passkeys, external sign-ins and external sign-ups skip it. `Coworkee:Captcha:Disabled = true` turns every captcha off when nobody can sign in. API `api/v1/captcha/providers` (system tenant, `Settings.Manage`). Nothing changes until a provider is chosen. See [Captcha](../security/captcha.md).
- API docs: Scalar (`/scalar`) and Redoc (`/redoc`, self-hosted, with a dark theme) next to Swagger UI, as a set with a default: `Coworkee:OpenApi:Uis` (default `swagger`) and `Coworkee:OpenApi:DefaultUi`. `/api-docs` leads to the default one (`?reference` always to the reference, for clients without the portal), each UI lists every API version and offers an API key scheme (`X-Api-Key`) next to the bearer token. Template and CLI options `--api-docs` and `--api-docs-default`, Studio cards, `coworkee add apiDocs scalar`. See [API docs](../web/http-api.md#api-docs).
- Setting `Developer.PortalAccess` (global, *Signed in* or *Public*): public docs (reference UIs, portal, OpenAPI documents, SDKs) for visitors who are not signed in; they try requests out with an API key, never with a session. `SettingGroupBuilder.Add(..., choiceLabels:)` and `SettingDefinitionDto.ChoiceLabels` give choices whose value is no text an English label that is translated like any text.
- Developer portal (`/developer`, `Coworkee:OpenApi:Portal`): base address, authentication, the reference UIs with the default one framed, SDK cards and the OpenAPI documents; errors of the API show with *Try again*. The new optional package `Coworkee.Developer` generates SDKs for TypeScript, C#, Python and Go with Kiota in the process (`GET /api/v1/developer/sdks`, `GET /api/v1/developer/sdks/{language}?version=n`), cached per document hash, language and version, bounded in time and size. Template and CLI option `--developer-portal`, `coworkee add developerPortal`. See [Developer portal](../web/developer-portal.md).
- Redis Commander and RedisInsight next to the Redis container: `options.UseRedisCommander()` and `options.UseRedisInsight()` (Aspire's `WithRedisCommander`/`WithRedisInsight`, images pinned). With an auth server each sits behind oauth2-proxy (`rediscommander-signin`, `redisinsight-signin`) for administrators of the system tenant; without one a deployment leaves them out. Template options `--redis-commander` and `--redis-insight` (off, with `--redis`), Studio cards, `coworkee add redisCommander`. See [Redis Commander and RedisInsight](../hosting/redis.md#redis-commander-and-redisinsight).
- `options.UseRabbitMq()`: the broker of `Coworkee.EventBus.RabbitMq` with its management plugin and a data volume (none on Azure, where Azure Files keeps Erlang from starting: a restart loses the queues), wired to every service with the package. With an auth server the management UI signs in there with RabbitMQ's own OAuth 2.0 (public client `{app}-rabbitmq`, scope `rabbitmq-admin`, audience `rabbitmq`, administrators of the system tenant only) and is deployed like a tool (`coworkee deploy --without rabbitmq` leaves it out, the broker stays). Its OAuth configuration reaches the container as one line and RabbitMQ checks the auth server's certificate against the image's CA bundle. The management UI on Azure Container Apps is verified only after the first real deployment. See [RabbitMQ](../hosting/aspire.md#rabbitmq).
- Prometheus' web interface behind a sign-in proxy (`prometheus-signin`) when the app host has Grafana and an auth server. WebDataStudio opens the Redis container too (connection `REDIS`).
- System status: cards link the tools behind them (`SystemStatusSection.Links`, `StatusLink`; one link a button, several a menu with icon and title), only tools the app has (`CoworkeeServicesOptions.ToolLinks`). The database card links WebDataStudio, the cache card WebDataStudio, Redis Commander and RedisInsight. New cards *Message bus* (RabbitMQ connection, the app's queue, consumers, dead letters, link to the management UI) and *Antivirus* (clamd reachable, ClamAV version, signatures and their date; ClamAV has no web interface, so no link). See [System status](../features/blazor-ui.md#system-status).
- Services page: icons for RabbitMQ, Prometheus, Grafana, WebDataStudio, Redis Commander, RedisInsight, SigNoz and Kibana; the app host passes the tools' names (`Coworkee:Services:{name}:Title`), so the tiles say *Redis Commander* instead of `rediscommander-signin`.
- `coworkee deploy --without` knows `rediscommander`, `redisinsight`, `rabbitmq` and `prometheus`; Docker Compose binds them to `127.0.0.1:8099` to `8102`.

### Changed

- Rate limiting: the policies (`auth`, `ai`, `apiKeys`, `upload`, `tokens`, `global`) are now built-in rules with the same limits on the same endpoints, editable and resettable; `Coworkee:RateLimiting` and `RequireCoworkeeRateLimit(policy)` stay as they are, the `429` problem details too. The new table `cw.RateLimits` (Coworkee.Settings) keeps the administrators' rules: add a migration. Calls with an API key now count per key and calls of a service client per client, no longer against the user or the IP address. `/health`, `/alive` and `/metrics` and the paths below them are never limited, and a configured `Global` no longer counts SignalR hub requests (long polling sends a request per message). Without Redis the in-memory counters hold at most `MaxMemoryCounters` callers (100,000); beyond that new callers pass uncounted. The enums of the rules travel and are audited by name. The rate limiting section of *HTTP APIs* moved to its own page.
- The navigation entry *API* leads to `/api-docs` instead of `/swagger` and shows only while the API lets the visitor read the docs (`GET /api/v1/api-docs`), so a host with the docs off no longer shows a dead link; the AirWorks client asks the same. Saved navigation layouts and `Hide("/swagger")` keep working (`CoworkeeNavItem.FormerHrefs`). The Aspire dashboard links *API docs* (`/api-docs`).
- The OpenAPI document's `servers` name only a path (`/` or the path base), no longer the absolute API URL: generated clients and Postman imports take the base URL from their own configuration, and a snapshot of the document changes once. An own document transformer can set an absolute one again, see [OpenAPI](../web/http-api.md#openapi).
- The web host wants `X-CSRF: 1` on writes with the session through every forwarder of the API, now also `/odata`, `/openapi` and the API docs, not only `/api`; a request with its own API key goes through without the session's token and needs no header. Own clients that write through `/odata` with the session cookie send the header.
- `ICoworkeeApi` has the new members `GetApiDocsAsync`, `GetDeveloperSdksAsync` and `GetSdkAsync`: own implementations add them.
- Apps that add `Coworkee.Developer` suppress two advisories of the Kiota builder in `Directory.Build.props` (`GHSA-rm89-rhwj-9j92`, `GHSA-6gw6-rv2g-25mg`, Java and PHP generators the downloads do not use); `coworkee add developerPortal` writes them.
- Services page: the state chip stands under the tile's title, so long titles wrap instead of running into it. The tool menu of a status card opens towards its own card.
- The template's app host takes the broker from `options.UseRabbitMq()` instead of `builder.AddRabbitMQ("rabbitmq")` and its `app.Modules` entry, and no longer references `Aspire.Hosting.RabbitMQ` (Coworkee.Aspire brings it). Existing app hosts with their own wiring keep working; `coworkee update` points at the lines to replace.
- A tool behind a sign-in proxy is no longer linked around it: the Aspire dashboard's *Manage (Commander)* and *Manage (Insights)* links of the Redis container are removed while a proxy guards the tool.
- Settings are cached one minute per process instead of five: a process that misses the Redis relay (the auth server without Redis) takes a saved setting within a minute.
- The migrations create the first data protection key before the services start: on a new database the API and the auth server no longer make a key each and fail to read each other's secret settings. A key missing from a service's ring is logged as an error that names the cause. See [Deployment](../hosting/deployment.md).
- `SystemStatusSection` has the new last parameter `Links`; code that deconstructs it positionally takes one value more.

## 0.1.19 (2026-12-01)

### Added

- CMS pages: the optional packages `Coworkee.Cms` (server, `CoworkeeCmsModule`) and `Coworkee.Client.Blazor.Cms` (client, `AddCoworkeeCms(baseAddress, configure)`). Administrators with the new permission `Cms.Manage` write pages in Markdown or HTML under *Administration → User interface → Pages*; every save is a version, any version can be previewed and restored (as a new version), and a save over a newer version answers `409 Conflict`. Access is `Anonymous` (also signed out), `SignedIn`, `Roles` or `Groups`; a page opens at `/pages/{slug}` (`CmsOptions.BasePath`), with or without layout, and becomes an entry of navigation and header (kind `page`) and a footer link. The server renders and sanitizes the HTML on save (Markdig, HtmlSanitizer); visitor reads answer `404` for missing and hidden pages alike. New tables `cw.CmsPages` and `cw.CmsPageVersions`: apps that add the module run `coworkee add cms`, which adds the migration `AddCms`. Template option `--cms` (off by default). See [CMS pages](../modules/cms.md).
- Footer of `CoworkeeLayout`: modules contribute links with `IFooterContributor` (`FooterLink`); without links nothing is rendered. See [Client and layout](../ui/client.md#footer).
- `LayoutState` (scoped, `Coworkee.Client.Blazor.Components`): `SetBare(true)` lets a page hide app bar, navigation, footer and assistant like `?embed=1`, until the user goes to another page.
- Library pages (`CoworkeePage`) may end a route with a catch-all parameter (`{*Slug}`); such routes are matched after all others.

### Changed

- The target menu of the header and navigation pages is now *Add entry* (it offers reports, CMS pages and every other `INavigationTargetProvider`) and shows each target's `NavigationTarget.Access` under its title. The text key `Add report` is now `Add entry`; the test ids `header-add-report` and `nav-add-report` are now `header-add-entry` and `nav-add-entry`, and the access text has `{prefix}-pick-{kind}:{id}-access`.
- `CoworkeeLayout` injects `LayoutState` and `CoworkeeAppShell` injects `CoworkeePages`: bUnit tests that render the layout or the shell without `AddCoworkeeClient` register `Services.AddScoped<LayoutState>()` and `Services.AddSingleton<CoworkeePages>()`.
- With `CoworkeeClientOptions.AllowAnonymous = false` the shell lets signed-out visitors open library pages marked `[AllowAnonymous]` (e.g. a CMS page open to everyone) instead of sending them to the sign-in, also when they navigate inside the app; an app's own `[AllowAnonymous]` pages still send to the sign-in. Only `/setup` and its own addresses (`/setup/...`, `/setup?...`) are exempt as the setup; an address that merely starts with `setup` (`/setupguide`) asks for the sign-in like any other.
- The rule for administrator-typed icons (a font icon name or plain SVG shapes) moved to `Coworkee.Contracts.Navigation.IconMarkup.IsPlain`, so the server validates with it; `NavIcons.Safe` uses it unchanged.
- `CoworkeeLayout` keeps the footer at the bottom of the window on short pages (`.cw-main`, `.cw-page`); bare and embedded pages are unchanged.

## 0.1.17 (2026-12-01)

### Added

- Navigation editor under *Administration → User interface → Navigation* (`/admin/navigation`, `Settings.Manage`): links move between and within sections, are renamed, re-iconed, hidden and limited with *Visible for…*; sections can be created, renamed, nested, moved and deleted. Saved as the global setting `Navigation.Items` (`NavigationSettings.Items`, `NavItemSetting`), live for every signed-in user. Code-level `NavigationMenuOptions` stay the defaults; an empty setting is today's navigation. See [Client and layout](../ui/client.md#navigation-editor).
- *Visible for…* takes identity groups (members of the group or of a sub-group) in the header and the navigation. It only narrows. New `VisibleFor` rule, `GroupLineage` (scoped client service, reloads on the identity signals) and the endpoint `GET /api/v1/identity/groups/mine/lineage`.
- Reports and own links as entries of the app bar (*Add report*, *Add link* on the header page) and of the navigation. A report entry shows only to users who can open the report.
- `INavigationTargetProvider` and `NavigationTarget`: a module registers its own kinds of entries (`kind:id`); `Coworkee.Client.Blazor.Reporting` registers `report`.

### Changed

- `HeaderAccessDialog` is replaced by `VisibleForDialog` in `Coworkee.Client.Blazor.Components` (permissions and groups). Only the dialog's test ids changed: `header-access-dialog`, `header-access-apply` and `header-access-cancel` are now `visible-for-dialog`, `visible-for-apply` and `visible-for-cancel`; `header-access`, `header-access-badge` and `header-access-summary` stay.
- `CoworkeeAppBar` and `CoworkeeNavMenu` inject `GroupLineage`: bUnit tests that render them (or a layout with them) without `AddCoworkeeClient` register `GroupLineage` and its dependencies (`ICoworkeeApi`, `RealtimeClient`).
- The navigation's tooltips say *section*: the texts `Expand many groups` and `Expand one group at a time` are now `Expand many sections` and `Expand one section at a time`.
- `HeaderItemSetting` has the new optional parameters `Groups` and `Link` (`HeaderLink`); saved values without them keep working.
- `NavigationEntry.Build(IEnumerable<CoworkeeNavItem>, NavigationMenuOptions, string?)` is removed; `NavigationEntry.Build(IReadOnlyList<NavSection>, IEnumerable<NavEntry>, string?)` builds the arranged navigation (see `NavigationItems`). `NavigationEntry` has `NewTab`.

## 0.1.16 (2026-11-30)

0.1.15 never reached NuGet completely (the push of `Coworkee.Cli` hit the 300 s default timeout three times, 13 packages are missing); 0.1.16 is the same release, published with a 20 minute push timeout. Update to 0.1.16.

### Added

- Setting `Groups.MembershipIncludesSubgroups` (*A membership includes the sub-groups*, scopes `Global` and `Tenant`, account module), default on as before. Off, `IGroupScope.AccessibleAsync` is the user's memberships alone: a member of a parent group P and of its child C works in exactly P and C (picker, *All my groups*, data filters, reports and report sharing, exports, local copies), never in P's other children. Administration is unchanged: group managers and owners still reach P's sub-groups and their members, as do impersonation, event targets `Group(P)` and P's data filters on C. A change reloads every signed-in user's groups, tables, reports and local copies live. An app sets its default with `Coworkee:Settings:Defaults:Groups.MembershipIncludesSubgroups` = `false`; without the account module register an `ISubgroupMembershipSwitch`. See [Identity](../features/identity.md#does-a-membership-reach-the-sub-groups).
- `GroupScopeState` also follows `global:permissions` (`RealtimeTopics.GlobalPermissions`).

### Fixed

- `GroupPickerField` and `UserPickerField` show a group and a person icon instead of the date picker's calendar.

## 0.1.14 (2026-11-30)

### Changed

- *New user* picks groups in the searchable group tree (the tree loads lazily, so an organisation with thousands of groups works) instead of a list of at most 200 preloaded groups. `NewUserMeta.Apply` takes `bool groupPicker` instead of the groups. The report sharing dialog uses the same new `GroupPickerField` component; `GroupTree` has a `NodeToggled` callback (the group a click checked or unchecked).
- The user page's Groups tab shows memberships as chips and picks groups in the shared searchable `GroupTree` (replaces its own list; the Filter field is gone, the tree has its search).
- `PermissionStore.Changed` is raised only when the permission set or `Unavailable` differs (or on `Reset()`), no longer on every `tenant:permissions` signal. A component that reloaded roles or groups on it subscribes `RealtimeTopics.TenantPermissions` itself (`RealtimeSubscription`, debounced).
- *Add member* on a group's Members tab checks several users at once in the user selection (only users who are not members yet) and adds them with one `AddGroupMembersAsync` call, instead of one user per dialog.

### Fixed

- Pages no longer jump back to their first tab when someone changes memberships or roles in the organisation.
- Role and group filters reach signed-in users live: assigning roles, group members, group roles, moving a group and switching the active role also signal `tenant:data-filters`, so open tables, reports and local copies follow without a reload. A local copy dropped for a new partition makes the tables showing it load again (they no longer keep the old copy's rows). Local copies load the manifest once per burst of these signals (e.g. a group import that saves every row), and a later signal no longer drops the copies a table just started for the new partition.
- The app bar's role switch follows roles added or removed live, also when the user's permissions stay the same (e.g. a role that only carries a data filter).
- `PermissionStore`: an HTTP timeout counts as a server that does not answer (last known permissions stay, the load is tried again) instead of failing every permission check until a reload.

### Added

- `IRealtimeTopicMapper.SignalsFor(entity)` (default: none): payload-free signals like `IHasRealtimeSignals` for entities you do not own.
- `CoworkeeUserSelection` options: `AllowAllMatching` (default `true`; `false` hides *Everyone matching the filter*, the value is only the checked users and nothing is counted on the server), `Multiple` (default `true`; `false` keeps one user), `Required` and `Max` (public `Error`/`HasError` for forms), `SelectedIds`/`SelectedIdsChanged`. Existing uses keep their behaviour. New `UserPickerField`: a form field (`Value` or, with `Multiple`, `Values`) that opens the selection in a popup, usable with MudEx `RenderWith`; `Required` and `Max` make a surrounding `MudForm` invalid. `ODataPicker.Filter` narrows the rows a picker offers (the selection's *Add a user* uses it); `GroupPickerField.Max` now also makes a surrounding `MudForm` invalid. See [User selections](../fundamentals/event-targets.md#choosing-users-in-blazor).

## 0.1.13 (2026-11-29)

### Changed

- Group selection is exact: `IGroupScope.ActiveAsync` returns the selected groups only, a parent alone is just that group (nothing selected still means every accessible group; API keys, MCP and jobs ignore the selection). `GroupSelection.Exact` and `ExportSchedule.GroupsExact` are new columns, add a migration (`ExactGroupSelection`); the seed converts stored selections and schedule groups once and adds their sub-groups. Code that relied on `ActiveAsync` including sub-groups needs review. A user who lost access to a stored parent but still reaches one of its children sees that child's subtree afterwards; picking groups again fixes it.
- A new group joins the stored selection of users who hold its parent and all the parent's other children, not users who picked a parent with children alone; a selected group without sub-groups counts as a whole subtree, so its first sub-group joins. Only creating joins, moving a group does not (nor does the group import).
- One-time costs after the update: the conversion seed adds the sub-groups of every stored selection and schedule as rows of their own, and the client entity mirrors (SQLite) of users with a selection re-sync once.
- `GroupScopePicker`: *Select all* without a search sets the empty selection ("All my groups") instead of checking the listed rows, which in the lazy tree were only the roots and opened children; with a search it adds the matches and, with *Include sub-groups* on and fixed nodes, their sub-groups. `GroupTree.Listed()` is replaced by `Matches()` (the search matches, `null` without a search).

### Added

- `GET /api/v1/identity/groups/{id}/subtree` and `ICoworkeeApi.GetGroupSubtreeIdsAsync` (descendant ids within access); `GroupTree.IncludeSubgroups` and the reusable `IncludeSubgroupsSwitch` ("Include sub-groups", default on, remembered per user), shown by the app-bar `GroupScopePicker`.
- Reporting: sharing a report with groups through a group tree picker, which counts the chosen groups against the limit (`SaveReportRequest.MaxGroups`, 100) and disables *Apply* above it; widget fullscreen clears the side bar, closes by Esc, backdrop or button and animates; facets, dashboard and report list reload after a group selection change. See [Identity](../features/identity.md) and [Reporting](../modules/reporting.md).

## 0.1.12 (2026-11-29)

### Changed

- Tenants: `Tenant.AcceptsRegistrations` ("Accepts registrations" on the tenants page) is removed; it was stored but never read. Self registration is the setting `Account.AllowRegistration` ("Allow self registration" under sign-in) and always goes into the system tenant. `TenantRequest` and `CreateTenantRequest` lose their `AcceptsRegistrations` parameter, `TenantRow` its last one: drop the argument from positional calls. The column `cw.Tenants.AcceptsRegistrations` goes, add a migration. See [Identity](../features/identity.md).

## 0.1.11 (2026-11-28)

### Added

- OData: `IODataQueries.GetByKeyAsync<T>(route, set, key, query, ct)` reads a record in process as `GET /{route}/{set}({key})` does: data filters that do not apply to details skip the record, the sets it expands keep their list filters. It returns an `ODataQueryResult<T>` like `QueryAsync` with one row (typed in `Rows`, or `Shaped` with `$select`/`$expand`; no count, no facets), `NotFound` for a missing or hidden row. See [OData](../web/odata.md#queries-in-code).
- Reporting: `NumberFormat.Decimal` ("Two decimals") always shows two decimals; `WidgetOptions.ColumnOrder` orders the value columns (own and joined) of grouped tables, in the table, mails and workbooks, with move up/down in the widget panel. See [Reporting](../modules/reporting.md).
- Setup: one-time seed steps. `ClaimOnceAsync(tenantId, name, ct)` (extension on `CoworkeeDbContext`, `Coworkee.Settings`) is true the first time per tenant (`null`: host) and adds a marker setting the seed's save stores; false when a marker with any value exists or is still unsaved. See [Seed contributors](../fundamentals/persistence.md#seed-contributors).
- Identity: `GET /api/v1/identity/groups/locked` (`GetLockedGroups`, `Identity.Groups.View`; client `ICoworkeeApi.GetLockedGroupIdsAsync`) lists the caller's own top groups under group-scoped administration, empty for tenant-wide callers. Hand-written `ICoworkeeApi` implementations (fakes in tests included) must add the member.

### Changed

- OData: `IODataQueries` has a new member, `GetByKeyAsync<T>`: own implementations of the interface (fakes in tests included) must add it.
- Reporting: widget titles and subtitles with `{currency}` and the units of grouped table values are translated (in widgets and mails): `ReportViews.WithSourceCurrency` and `ReportTableColumns.Format` take an optional `translate` that runs before the currency is filled in. Report pages reload when data filters change (`DataFilterTopics.TenantChanged`, `Changed`).
- Identity: with group-scoped administration a scoped administrator's own top groups (his memberships without another membership above them) cannot be moved, deleted or given other roles, and groups stay below their top group: `403 identity.root_group_locked` (`AdminReach.RootGroupLocked`). Renaming stays allowed; a member of every group is bound too, `ScopeAll` holders and administrators are not. `AdminReach` gets `RootsAsync`, `RootOfAsync`, `ScopedGroupIdsAsync`, `CheckNotRootAsync` and `CheckMoveAsync`; `GroupDto` gets a trailing `Locked` (positional constructor calls keep working). See [Permissions](../security/permissions.md#group-scoped-administration).
- Data filters: with group-scoped administration the Group and Role layers follow the administrator's reach (`IDataFilterReach`, new in `Coworkee.Application.Groups`; tenant-wide by default, the identity module builds it from `AdminReach`). A scoped administrator lists the Group filters of the groups he reaches and saves, previews and deletes only those of the groups below his own top groups (the filters of his top groups are set above him; a member of every group is scoped too); Role filters need the whole tenant. Groups out of reach and unknown keys answer alike, `403 data_filters.forbidden`; deleting a filter of a group out of reach answers `404`. A tenant-wide caller saving or previewing a Group or Role filter whose `LayerKey` names no group or role of the tenant gets `400` (field `layerKey`): apps and tests that saved filters with made-up keys must use existing ones. See [Data filters](../features/data-filters.md#group-scoped-administration).
- Data filters: deleting a group (with the groups below it) or a role deletes its Group or Role filters, and the realtime topic `DataFilterTopics.TenantChanged` fires. A seed contributor (`DataFilterOrphansSeed`, every tenant, every seed run, idempotent) removes the Group and Role filters of groups and roles that no longer exist, left behind by older versions. See [Data filters](../features/data-filters.md#group-and-role-filters).
- Admin UI: a scoped group administrator sees the data filters of his own top groups read-only on the Groups page (as text under "Set by an administrator above you"; `DataFilterList` gets `ReadOnly`, `DataFilterEditor` too) and edits those of the groups below. Move and Delete of his own top groups are disabled with a tooltip on every node, their Roles tab is read-only with the reason, renaming stays (`GroupGeneralTab` and `GroupNodeMenu` get `Locked`). A role page's Data filters tab shows "Only an administrator of the whole tenant manages these filters." when the list is refused (`403`) instead of an error. See [Data filters](../features/data-filters.md#group-scoped-administration).
- Identity: with group-scoped administration a member of every group is no longer tenant-wide for the top level, the default group and roles: creating or importing a top-level group, setting the default group or changing its roles or grants, creating, changing and deleting roles, their grants and deleting custom permissions answer `403 identity.all_groups_required` for him (`AdminReach.CheckAllAsync` now means tenant-wide: the option off, the system, administrators, `Identity.Groups.ScopeAll` holders). Give such users `ScopeAll` where they administer the whole tenant. See [Permissions](../security/permissions.md#group-scoped-administration).

### Fixed

- Reporting: widgets a reader does not get leave no gap on the board (not while designing; the saved layout stays): the other widgets of their row (same `Y` and `H`) share its width, scaled to whole columns, and empty rows close upward (`ReportLayout.ForReader`). A remembered value choice on a grouped table no longer brings back joins on sets the reader may not read (error block before). Apps can drop CSS that stretched such rows. See [Reporting](../modules/reporting.md#switches-for-viewers).

## 0.1.10 (2026-11-28)

### Fixed

- Reporting: grouped tables merge empty and missing texts of the main data set into one row (joined values were counted twice): texts of the main set group as `COALESCE(x, '')` in the database, the row shows a null key whose filter selects both (`(Channel eq null or Channel eq '')`). Main groups that are one key ignoring case (Postgres, SQLite) take a joined value once, the first by exact text. See [Reporting](../modules/reporting.md#grouped-tables).

### Changed

- Reporting: `ReportTables` and `ReportTables.MaxRows` (most groups per source and largest page of a grouped table) are public.

## 0.1.9 (2026-11-27)

### Fixed

- Data tables no longer overwrite a page's own query parameters with a stale address: the table writes its state to the URL only when its own value there differs.

## 0.1.8 (2026-11-27)

### Added

- Reporting: grouped table widget, `WidgetType.GroupedTable` (appended last) with `WidgetQuery.GroupFields`, `WidgetQuery.Joins` (`WidgetJoin`: entity set and values), `WidgetOptions.HiddenColumns` and `WidgetQuery.OrderBy` as a list of column names (`"Total cost desc, Containers desc"`, entries naming no column skipped); `ReportTableColumns` names the columns (unique; an unlabeled join value is named with its set, e.g. `Count (InsightContainers)`; saving refuses duplicates) and builds the request. `ReportAggregate` gets two trailing parameters, `Format` and `Unit` (per value in grouped tables; a currency value uses the currency of its own set; positional constructor calls keep working). The designer edits label, number format and unit of each value; a new label renames the order and hidden entries of the old one. A new sort or filter keeps the rows shown, dimmed, until the new first page arrives. Sorted by a header click and paged by scrolling on the server (pages of 20), numbers right-aligned (counts whole, others in the widget's format), joins on sets the reader may not read left out with their columns (`ReportViews.ForReader`), each join narrowed by the report's filters for its own set. The designer edits group fields, values, hidden columns and the order and shows joins as removable chips; saving checks 1 to 8 group fields, 3 joins and the fields of every source; subscription mails show the first 20 rows. See [Reporting](../modules/reporting.md#grouped-table-widget).
- Reporting: grouped tables, `POST /api/v1/reports/table` (`RunReportTableQuery`, `IReportsApi.TableAsync`, `ReportTableRequest` with `ReportTableJoin` and `ReportTableSort`, `ReportTableResult` with `ReportTableRow`): a data set grouped by 1 to 8 fields with its values, the values of up to 3 other data sets grouped by the same fields next to them (texts match ignoring case, empty equals null; a group missing in a join gets null), sorted by any column with ties broken by every group field (texts ignoring case, nulls first, last by their exact text) and paged; every source aggregates in the database through its row filters and data filters; a joined set needs its read permission and every group field. See [Reporting](../modules/reporting.md#grouped-tables).
- Reporting: `ChartKind.Chips` (appended last) and `WidgetOptions.ValueIcons` (ordered `List<ValueIcon>` of value and MudBlazor icon; a list because stored reports keep its order): the values of the group-by field as chips with their whole-number share; a click toggles the value in a multi-value cross filter that carries the field, and the widget ignores its own filter so the shares stay those of all values; chosen values that leave the data are dropped from the filter. Values without an icon count towards the 100 % but get no chip. The designer offers the chart kind and an editor for the values and icons; subscription mails list the shares. See [Reporting](../modules/reporting.md#chips-chart).
- Reporting: `MetricView.EntitySet` (a value from another data set, e.g. costs next to counts), `BucketView.SplitBy` and `BucketView.NoSplit` (a grouping sets or clears the series split); both get controls in the switch editor of the widget settings ("Data set", "Split into series by"). `ReportViews.ForReader(widget, readable)` gives a reader without the permission of a source the widget's first readable value, or null (left out); the report page, `WidgetViewSwitch` and subscription mails use it, so such readers get neither cost values nor errors (a stored or chosen value replaces the fallback value, it does not stack on it). `ReportPage` reloads on `GroupScopeState.Changed`. `MetricView` and `BucketView` get trailing parameters (positional calls keep working).
- Reporting: `ReportAggregate.EmptyAsZero` (Average only: rows without a value count as 0, `Sum(field ?? 0) / Count(*)`; other functions refuse it; the designer shows "Empty counts as zero" next to the function in the widget settings and the value switches). `AddReportSource<TRow>(name, label, permission, rows, currency)` takes a resolver for the currency of the amounts per user; `ReportSourceDto.Currency` states it, widgets of the source format currency numbers with it and replace `{currency}` in title and subtitle (`ReportViews.WithSourceCurrency`), subscription mails too. `ReportSourceDto` and `ReportAggregate` get a trailing parameter (positional constructor calls keep working).
- Reporting: facets and cross filters apply to every data set with the same field (same path and `ReportFieldKind`). `ReportFilterValue` gets `Field` (stored values without it use `GroupKey`), `CrossFilter` gets `Field`, `SelectedFacet` gets `Field`, `ReportFilters.Applying(values, entitySet, fieldsOf)` and an overload of `ReportFilters.For` with `fieldsOf` are new; subscription mails use them. The filter bar shows a shared facet once.
- Reporting: `ReportDefinition.DateFields` (the viewer chooses the date field of the date range and date grouping; first = default; remembered under `ReportViews.DateKey`; `ReportViews.WithDateField`, `ReportViewChoice.DateField`), `WidgetQuery.RequireDate` (`{DateField} ne null`, `ReportFilters.RequiredDate`) and `ReportDefinition.FacetFields` (the filter bar shows exactly these fields in this order; fields without a facet get their values from a report query, top 1000). Saving a definition with unknown date or facet fields is refused. `ReportFilterBar` takes an optional `ReportId`. The designer gets "Date fields to choose from" and "Filter bar fields" in the report settings and the switch "Only rows with a date" in the widget settings; a filter bar field whose values fail to load shows "Values not available".
- Reporting: facet counts of the filter bar consider the other facets of the set, the shared facets of other sets and the cross filters (`ReportState.ContextFor(entitySet)`), not the group's own choice. A facet group without a field is shared by its group key in the bar too (`ReportState.CanShare` takes a nullable field).
- Data filters: `POST /api/v1/data-filters/preview` counts how many rows a draft filter lets through, within the rows the editor sees (every other data filter that binds them, not the stored version of the edited one; all their groups), so it reveals nothing other layers hide (`PreviewDataFilterRequest`, `DataFilterPreviewDto`, `ICoworkeeApi.PreviewDataFilterAsync`, timeout `CoworkeeODataOptions.DataFilterPreviewTimeout`), `GET /api/v1/data-filters/overview` lists per entity set the filters of the administrator's layer and its links (`DataFilterOverviewDto`, `ICoworkeeApi.GetDataFilterOverviewAsync`), and `DataFilterScope.Off()` switches the data filters off for the current flow.
- Data filters: the filter editor says whom a filter does not bind (holders of "See all rows") and shows a live preview while a filter is edited, "{passing} of {total} rows you can see pass this filter" (loading or reloading a list of filters counts nothing).
- Groups and roles: the group tree and the roles table show a filter icon with the number of filters on every group or role that has data filters, a chip "With data filters only" narrows them to those (groups as a flat list with their path), and `?tab=data-filters` opens the Data filters tab of a group or role.

### Fixed

- The client copy partition of a user with data filters follows `DataFilters.Bypass` and the system tenant flag, so copies start over when a user gains or loses either.
- A data filter link on a property that a derived entity hides with `new` no longer fails with an `AmbiguousMatchException`; the derived property counts.

### Changed

- Reporting: `ReportAggregate`, `MetricView`, `BucketView`, `ReportSourceDto` and `ReportViewChoice` gained trailing positional parameters; source compatible (positional and named calls keep working), but code that deconstructs these records or binaries compiled against the old constructors must recompile.
- Reporting: saving a report refuses more than 8 date fields, 20 filter bar fields and 50 chips per widget (value 200, icon 4,000 characters), value labels over 100 and value units over 16 characters.
- Breaking: notifications check every follower and audience member against the `Followable<TEntity>` registration of the message's entity (`EntityType`/`EntityId`), as that user: an `Audience` no longer replaces the visibility check, so users who lost the row (data filters, groups, permission) no longer get notifications or mails. Users addressed with `Recipients` stay unchecked; apps check their own recipients with the new `NotificationAudience.SeeingAsync`. An audience with an entity type that has no `Followable<TEntity>` registration (only `Followable("Type")`) now reaches nobody; send those messages without `EntityType`/`EntityId` or register the type.
- UI texts say tenant (German Mandant) and group, never organisation; identifiers (`ReportVisibility.Organisation`, `SetOrganisationDashboardReportCommand`, `DashboardReportDto.Organisation`, the route `dashboard/organisation`) stay. Localization keys are the English texts, so an English text that changed is a new key in all 22 language files; apps that override a library text by its English key re-key the override (old -> new):
  - "Accounts of this organisation, their roles and whether they may sign in." -> "Accounts of this tenant, their roles and whether they may sign in."
  - "Direct messages with the people of your organisation." -> "Direct messages with the people of your tenant."
  - "Chat with people of the organisation" -> "Chat with people of the tenant"
  - "Endpoints that get a signed POST when something happens in the organisation; they receive only what the person who saved them may read." -> "Endpoints that get a signed POST when something happens in the tenant; they receive only what the person who saved them may read."
  - "The language the app starts in. An organisation overrides the system, a user overrides both; empty inherits." -> "The language the app starts in. A tenant overrides the system, a user overrides both; empty inherits."
  - "Your picture and name show next to your messages, changes and documents for everyone in the organisation." -> "Your picture and name show next to your messages, changes and documents for everyone in the tenant."
  - "Organisations using this installation: their edition, features and whether they may sign in." -> "Tenants using this installation: their edition, features and whether they may sign in."
  - "The organisation's drive: folders and files with permissions per folder. Double-click a file to preview it, drag files in to upload them." -> "The tenant's drive: folders and files with permissions per folder. Double-click a file to preview it, drag files in to upload them."
  - "These roles, groups and users lose this permission, in every organisation:" -> "These roles, groups and users lose this permission, in every tenant:"
  - "Choose roles of this organisation; system roles cannot be given to clients." -> "Choose roles of this tenant; system roles cannot be given to clients."
  - "Organisation" -> "Tenant"
  - "The app configuration is managed from the system organisation." -> "The app configuration is managed from the system tenant."
  - "The services are shown in the system organisation." -> "The services are shown in the system tenant."
  - "Organisation default" -> "Tenant default"
  - "The personal keys of the organisation's users; revoking one stops its clients at once." -> "The personal keys of the tenant's users; revoking one stops its clients at once."
  - "On: this organisation sends with the settings below. Off: mails go through the system's server." -> "On: this tenant sends with the settings below. Off: mails go through the system's server."
  - "Everybody in the organisation" -> "Everybody in the tenant"
  - "Each recipient gets the mail in their own language: the user's, else the organisation's, else the default." -> "Each recipient gets the mail in their own language: the user's, else the tenant's, else the default."
  - "Send one of your mail templates to many users of this organisation, now or at a chosen time." -> "Send one of your mail templates to many users of this tenant, now or at a chosen time."
  - "The status of the installation is shown in the system organisation." -> "The status of the installation is shown in the system tenant."
  - "Set as organisation dashboard" -> "Set as tenant dashboard"
  - "Remove as organisation dashboard" -> "Remove as tenant dashboard"
  - "How long data is kept. A nightly job deletes what is older, across all organisations. Empty keeps everything." -> "How long data is kept. A nightly job deletes what is older, across all tenants. Empty keeps everything."
  - "Retention is managed from the system organisation." -> "Retention is managed from the system tenant."
  - "Direct and group chats with the people of your organisation." -> "Direct and group chats with the people of your tenant."
  - "Organisation name" -> "Tenant name"
  - "Enter the name of the organisation." -> "Enter the name of the tenant."
  - "Colors, fonts, radius, shadows, density, navigation and logo. Users choose among the themes switched on for them. Changes to a built-in theme apply to this organisation and can be reset." -> "Colors, fonts, radius, shadows, density, navigation and logo. Users choose among the themes switched on for them. Changes to a built-in theme apply to this tenant and can be reset."
  - "Reset {0} to its built-in look? The changes of this organisation are discarded." -> "Reset {0} to its built-in look? The changes of this tenant are discarded."
  - "Empty: the organisation's setting. 0: unlimited." -> "Empty: the tenant's setting. 0: unlimited."
  - "{0} (organisation setting)" -> "{0} (tenant setting)"
  - "Per entity set: which data the browsers keep a copy of and how they keep it in sync, and which rows each organisation and user sees at all (data filters). Changes reach every open client at once, without a deployment." -> "Per entity set: which data the browsers keep a copy of and how they keep it in sync, and which rows each tenant and user sees at all (data filters). Changes reach every open client at once, without a deployment."
  - Also reworded without a translation key: the permission names "Write the data filters of all tenants", "Write the data filters of the tenant", "See all rows: no data filter of the own tenant applies (System filters neither, in the system tenant)", "Chat with people of the tenant", the three report permissions ("... of the tenant"), and the error messages that said "system organisation".
- Removed the texts "Filter for every organisation (system)" and "Filter for this organisation" (no longer used since the Data types page names the layer itself).
- Coworkee Studio and the CLI say tenant too: the option descriptions of `coworkee options` and the Studio (and `spec.schema.json`) and the Studio translations (German, Dutch, French, Italian, Polish, Portuguese, Spanish) are re-keyed by their English text (old -> new):
  - "Folders and files of the organisation with preview, upload and per-folder permissions." -> "Folders and files of the tenant with preview, upload and per-folder permissions."
  - "Kibana sees every organisation's indexed data" -> "Kibana sees every tenant's indexed data"
  - "Postgres unless the organisation runs SQL Server (or Azure SQL); SQLite for demos, prototypes and installs on one machine." -> "Postgres unless your company runs SQL Server (or Azure SQL); SQLite for demos, prototypes and installs on one machine."
  - "Organisations can still choose another" -> "Tenants can still choose another"
  - "... "system organisation" in the option descriptions of Grafana, SigNoz, WebDataStudio, Kibana, Open WebUI and AspireUI" -> "... "system tenant" in the same descriptions"
- The 13 languages whose texts called the tenant an organisation (ar, bg, da, el, es, fr, hr, km, pl, pt, sv, tr, uk) now use their own tenant term: ar المستأجر, bg наемател, da lejer, el ενοικιαστής, es inquilino, fr locataire, hr zakupac, km អ្នកជួល, pl najemca, pt inquilino, sv hyresgäst, tr kiracı, uk орендар. AirWorks and the app template say tenant as well ("Everybody in the tenant", "Tenant").
- Nextended 10.1.71, MudBlazor.Extensions 9.14.0 and MudBlazor 9.14.0.
- The Data types page: a search field and two quick filters ("Local copies only", "With data filters only"), one action pattern per row (pencil, reset, then a filter icon that opens the filters of the row and shows with a badge how many filters and links the set has), and one filter layer per administrator: the system tenant edits the System layer and the links ("Filter for all tenants"), every other tenant its own ("Filter for tenant {name}"). Group filters stay on the group page.
- Dropping a column header on the grouping row of the data table works again with MudBlazor 9.14, which no longer reports drops outside its own columns to the grid; the row listens to the drop container itself.

## 0.1.7 (2026-11-26)

### Changed

- The query model (`QueryGroup`, `QueryRule`, `QueryField`, `QueryOption`, `QueryOperator`, `QueryFieldType`, `QueryLogic`, `QueryJson`, `QueryDescriber`, `QueryDates`, `QueryOperators`) and `ODataQueryTranslator` moved from `Coworkee.Client.Blazor.Components.Query` to `Coworkee.Contracts.Query`, so server code can translate a saved query into a `$filter`. The editors (`QueryBuilder`, `QueryGroupEditor`, ...) and `LinqQueryTranslator` stay in the client namespace; `coworkee update` adds `using Coworkee.Contracts.Query;` next to the old one. New `EdmQueryFields.For(model, entitySet)` (`Coworkee.OData.Query`) lists the query fields of a set from its EDM model.
- **Required before the first start:** the migration for `cw.DataFilters` and `cw.DataFilterLinks`. Every entity-set read queries them on a cold cache, so reads fail until the tables exist. Run `coworkee migrations add AddDataFilters` before starting the upgraded app. Fully qualified references to `Components.Query` in code must move to `Coworkee.Contracts.Query` by hand; `coworkee update` only adds the `using`.

### Added

- **Layered data filters.** Administrators define filters per entity set on four layers (System, Tenant, Group, Role) that users never see; they apply to OData lists and counts, `$expand`, client entities, search, reports and exports. New permissions `DataFilters.ManageSystem`, `ManageTenant`, `ManageGroups`, `ManageRoles` and `DataFilters.Bypass` (skips the Tenant, Group and Role layers; the System layer only in the system organisation, since every organisation's admin holds it), tables `cw.DataFilters` and `cw.DataFilterLinks`, `DataFilterScope.ByKey()`, linked sets, the "Data types" page and a "Data filters" tab on the group and role pages. See [layered data filters](../features/data-filters.md).
- `IGroupRowSource<T>` (`Coworkee.OData.DataFilters`): an app tells which rows of a set come through which group, so a group filter narrows only those rows. Without a source the set uses "any group's filter". The group part negates "reached through a group": with the default EF null semantics a row with a null group link is left to the app's own scope, with `UseRelationalNulls(true)` it is hidden (fail closed).
- `IActiveRoles` (`Coworkee.Identity`) and `IPermissionChecker.GetRoleIdsAsync`: the roles a user acts in, for rules attached to roles. A custom permission checker that does not implement `GetRoleIdsAsync` gets no role filters.
- `IHasRealtimeSignals` and `RealtimeEventTypes.Signal`: payload-free, actor-free realtime signals. "Signal" is a reserved event name.
- `QueryBuilder` moves, regroups and unwraps afterwards: drag and drop plus an actions menu per node (up, down, into a group, out of a group, wrap, unwrap), *Wrap selected* for ticked conditions, all within `MaxDepth`. `QueryMoveButtons` became `QueryNodeMenu`; `QueryTree` holds the edits. No action needed unless you used `QueryMoveButtons` directly.

## 0.1.6 (2026-11-26)

### Changed

- `GroupTree` is a virtualized list of rows instead of a `MudTreeView`: all top groups load at once and only the rows in view render, so thousands scroll without any "load more" step. `GroupTree.PageSize` and `ShowMoreAsync` are gone; new `GroupTree.RowHeight` (36 px) and `Listed()` (the groups the list shows). A click on a row selects it, or checks it in checkbox mode; a deep link scrolls the group into view (`scrollIntoRange` in `coworkee.js`). Tests that clicked `.mud-treeview-item-arrow` click `[data-group-expand]`; the selected row has `aria-selected="true"`.
- `GroupScopePicker` has "Select all" (what the list shows; with a search the matches) and "Deselect all" (back to all my groups) instead of the "All my groups" button (`data-testid` `group-scope-select-all`, `group-scope-deselect-all`). New texts "Select all" and "Deselect all".

### Fixed

- A group selection of thousands of groups (Select all with `ScopeAll`): `IGroupScope.ActiveAsync` compared every group with every selected one; it looks up the ancestor codes now.

## 0.1.5 (2026-11-24)

### Changed

- `GroupScopePicker` has no Apply and Cancel buttons and no captions any more: closing the list (a click outside or on the button) saves the checks once. "All my groups", the search and the saving spinner stay.
- `GroupTree` renders more top groups as the list scrolls to its end (100 at a time, an `IntersectionObserver` through `observeEnd` in `coworkee.js`) instead of a "Show more" button and a hint to search; a search renders its matches the same way. This covers the groups page, the group picker dialog and the scope picker. The texts "{0} of {1} groups shown; search to find the others.", "{0} chosen" and "Applied when the list closes." are gone.

## 0.1.4 (2026-11-24)

### Changed

- `GroupScopePicker` saves the selection once, when its list closes (Apply, a click outside; Cancel drops the draft), instead of at every check: each check reloaded the page's data while the user was still choosing. The search stays in view while the list scrolls; the button shows the save.
- `GroupTree` shows 100 top groups at a time (`GroupTree.PageSize`, "Show more", a hint to search) and a loading bar; new parameter `ListStyle` for a scrolling list below the search. The groups page shows a bar while the chosen group loads. With 3,300 top groups the tree rendered every one and took 11 seconds per click.

## 0.1.3 (2026-11-23)

### Fixed

- The sign-in proxies of SigNoz and Kibana open their tool on Azure Container Apps: they sent the tool their own public host name, and Container Apps, which routes by host, answered with 404 ("This Container App is stopped or does not exist"). They no longer pass the host header (Nextended.Aspire.Hosting.SigNoz 10.1.70).

## 0.1.2 (2026-11-22)

### Fixed

- SigNoz on Azure Container Apps stores telemetry again: ClickHouse gets no volume there. Azure Files over SMB lets it neither set file times nor make hard links, so every insert and the schema migrations failed (`Cannot set modification time`). The telemetry lives in the container and is gone after a restart; the SigNoz volume (users, dashboards, alert rules) stays. Docker Compose keeps the ClickHouse volume. The volume `<app>-signoz-clickhouse-data` of an existing Azure deployment is no longer mounted and can be deleted.

## 0.1.1 (2026-11-22)

### Fixed

- SigNoz deploys to Azure Container Apps: its ClickHouse listens on 29000 in a deployment (Nextended.Aspire.Hosting.SigNoz 10.1.69); Container Apps reserves the 19000 used so far as a target port and refused the revision.

## 0.1.0 (2026-11-22)

### Fixed

- A sign-in that renews an old password hash (older format or fewer iterations, as imported hashes often are) no longer counts as a password change: an asked-for change (`MustChangePassword`), `PasswordChangedAt`, the password history and the security stamp stay, and the security log gets no *password changed*. Before, such a sign-in skipped the forced change and ended the user's other sessions. See [Password rules and lockout](../security/clients.md#password-rules-and-lockout).

## 0.0.1.100 (2026-11-22)

### Fixed

- `coworkee deploy` generates the cookie secrets of the oauth2-proxies (Kibana, SigNoz) with 32 characters; oauth2-proxy refuses the 40 it got so far (16, 24 or 32 bytes). Empty a value already in `.env` (`*_COOKIE_SECRET`) to get a new one.

## 0.0.1.99 (2026-11-22)

### Added

- **SigNoz** as a second observability tool next to Grafana: `options.UseSigNoz()` / `WithoutSigNoz()`, `CoworkeeTools.SigNoz`, `app.SigNoz`. It brings SigNoz, its collector and ClickHouse, dashboards (HTTP services, .NET runtime, database calls, logs and traces) and alert rules provisioned on every start, and sign-in at the auth server through oauth2-proxy (SigNoz's own SSO needs its enterprise license). Grafana stays the default; SigNoz is opt-in and both can run together. It is deployed like Grafana (`--without signoz`). The template option is `signoz` (`coworkee add signoz`), and the Studio has a card for it. See [SigNoz](../hosting/observability.md#signoz).
- The service defaults of the template export to SigNoz when the app host sets `SIGNOZ_OTLP_ENDPOINT`. An existing app adds the exporter next to the Grafana one (`coworkee update` points at it).
- The template's service defaults trace Npgsql (`AddSource(..., "Npgsql")`): a span per database command, which the database dashboards of Grafana and SigNoz show. Optional for existing apps.

## 0.0.1.98 (2026-11-22)

### Added

- `CoworkeeDataTable.PageFacets`: facet groups of the page, shown and chosen with the server's, each option with its own OData filter (for values the server cannot facet, such as a collection); a negative count shows none. See [Facets of the page](../ui/data-table.md#facets-of-the-page).

### Changed

- `CoworkeeUserSelection`: roles and groups are facets next to the others (groups as a tree) instead of two select fields; *Add a user* sits in the table's toolbar.
- The JSON of the mail template send wizard's values is edited in the code editor (Monaco).

## 0.0.1.97 (2026-11-21)

### Breaking changes

- `ICoworkeeApi.PreviewMailTemplateSendAsync` takes the recipient to preview: `(name, request, index = 0, cancellationToken)`; own implementations add the parameter, calls passing a token by position name it (`cancellationToken: ct`).

### Added

- **Sending a mail template for real is a wizard**: recipients, values, preview and send. The values step asks only for what the template's texts of every language read (`MailTemplateDto.SendModel`: the sample model cut down by `MailTemplateUsage`, Scriban paths including the members of loop variables), never for `user` and `unsubscribe_url`, in `MudExStructuredDataEditor` with labels, groups and samples, or as JSON. The preview pages through the recipients (`POST .../send/preview?index=n`, `MailTemplateSendPreviewDto.Recipient`). The send fills `user` for each recipient also when the given model leaves it out. See [Sending a template for real](../modules/mailing.md#sending-a-template-for-real).
- `CoworkeeUserSelection` narrows to **roles** (directly or through a group) and **groups** (with sub-groups); the Users set filters by role: `Roles/any(r: r/RoleId in (...))` (new navigation `User.Roles`, no schema change). The Send notification page has them too.

## 0.0.1.96 (2026-11-20)

### Breaking changes

- **Audit trail reason** needs a migration of the app: the new nullable column `cw.AuditEntries.Reason` (`coworkee migrations add AuditReason`).
- `ICoworkeeApi` gained `CountUserSelectionAsync`, `SendNotificationAsync`, `PreviewMailTemplateSendAsync` and `SendMailTemplateAsync`, `ISocialApi` gained `GetFeaturesAsync`: own implementations add them (substitutes in tests need nothing).
- Decorators of `INotifier` should forward the new `SendAsync` to the notifier they wrap: without it the interface's default passes stored requests to user ids on to `PublishAsync` and refuses toasts and other targets (`NotSupportedException`).

### Added

- **User selections**: `UserSelection(Filter, AllMatching, Included, Excluded)` (Contracts) is a serialisable choice of users (an OData filter of the Users set plus users added, minus users left out) that the server resolves with the caller's rights (`Identity.Users.View`, organisation, row filters, group selection): `EventTarget.Users(selection)`, `IUserSelectionResolver`, `POST /api/v1/identity/users/selection/count` (`UserSelectionCountDto`). Blazor: `CoworkeeUserSelection`, a users table with facets and search, rows to leave out or add, *Add a user*, the server's count live. See [User selections](../fundamentals/event-targets.md#user-selections).
- **Send notification** page (Administration → Communication, page key `send-notification`, new permission `Notifications.Send`, choosing recipients also needs `Identity.Users.View`): title, text, arguments, link, severity, inbox/toast, mail mode and type for a user selection, sent through `INotifier.SendAsync`; `POST /api/v1/notifications/send` (`SendNotificationRequest`, `NotificationMail`). The system admin role has the permission; grant it to other roles that should send.
- **Send a mail template for real**: *Send…* on the template page (`Mail.Templates.Manage` + `Mail.Campaigns.Send` + `Identity.Users.View`): a user selection, the template's values in `MudExStructuredDataEditor` (from the sample, `MailTemplateDto.SampleModel`), a preview of the first recipient's mail, then one mail per recipient (at most 1,000) through the mail log with his `user` fields and opt-out link. `POST /api/v1/mail/templates/{name}/send` and `/send/preview`; campaigns take a selection as recipient source `Selection`.
- **`<CoworkeeSocial EntityType="Products" EntityId="id" />`**: rating, reactions, tags and comments in one component, the blocks the server opted the type into (`GET /api/v1/social/{entityType}`, `SocialFeaturesDto`, `ISocialApi.GetFeaturesAsync`) and the user may see, live on permission changes; `Show*` parameters hide parts, `ReadOnly`, `RatingSize`, `Emojis`, `NewStatus`, `TagsChanged` go to the blocks. The sample app shows it in the product rows when created with `--social`.
- **Typed realtime events**: `[EventName("orders.approved")]` names an event type stably; `RealtimeEvents.PublishAsync(target, new OrderApproved(...))` publishes it, `RealtimeClient.On<OrderApproved>(...)` and `<RealtimeEvent T="OrderApproved" OnEvent="..." />` receive it on every topic a target reaches the user on. `On<EntityChanged<OrderDto>>` follows `type:Order` with `Actor` and `At`, `skipOwn: true` leaves out the user's own changes, `topic:` follows another topic; subscriptions, reconnects and resubscribes as with `SubscribeAsync`. TypeScript: `onEvent`, `targetedTopics`. See [Typed events](../fundamentals/event-targets.md#typed-events).
- **Entity changes**: every save is scanned once into `EntityChange` (type, id, `ChangeAction` Created/Updated/Deleted/Restored, masked `PropertyChange`s, `Actor`, `At`, `Reason`, `CorrelationId`, `TenantId`) for the sinks audit trail, realtime, webhooks and Elsa. `services.AddCoworkeeEvents(e => e.PublishChanges<Order>())` or `[PublishChanges]` writes an outbox row per change of that type for `IEntityChangeHandler<Order>` (after the commit, retried, once per handler, as the saving user); other types cost nothing. `IEntityEvents.Subscribe<EntityChange<Order>>(...)` hears changes in-process after the commit (not durable). `IEntityChangeSink` adds sinks of the app. See [Entity changes](../fundamentals/entity-changes.md).
- `ChangeReason.Begin("...")` and `IHasChangeReason` on requests: the reason lands on every `EntityChange` and audit entry (`AuditEntry.Reason`, `AuditEntryDto.Reason`, `EntityHistoryEntryDto.Reason`), shown in `AuditTimeline` and `CoworkeeEntityHistory`.
- `Coworkee.Testing.Golden.Match(text)`: golden files next to the test (`Golden/{test}.txt`, GUIDs and assembly versions normalized, `COWORKEE_UPDATE_GOLDEN=1` writes them).
- **Event targets**: `EventTarget` names who receives something, the same way for notifications, toasts, mails and realtime events: `All`, `Global`, `Current`, `Users(ids)`, `Permission(name)`, `Role(name)`, `Group(id)` (with sub-groups), `Users(u => ...)` over `EventUser` with the markers `HasPermission`, `IsInRole`, `InGroup`, `IsOnline` (one database query, the rules of `IPermissionChecker`; an untranslatable predicate fails with a clear message), `Custom<TResolver>(args)` with an `IAudienceResolver` of the app, `|` and `Except(...)`. `IEventTargetResolver` (Coworkee.Identity) resolves in the current organisation: realtime and toasts go to `tenant:events` for `All`, to the session for `Current`, otherwise to the `user:{id}` topics of the online users the target names (online users first); stored notifications and mails to active users. A target only narrows: topics keep their subscribe-time authorization, users of other organisations never resolve. See [Events and targets](../fundamentals/event-targets.md).
- `INotifier.SendAsync(NotificationRequest)`: an event target instead of user ids, `Delivery` (`Stored` as before, `Toast`: a snackbar for the online users of the target, no row), `Severity` (`NotificationSeverity`) and `Mail` (`ByPreference` as before, `Never`, `Always`, `WhenOffline` from presence; the delay of the type stays). `INotifier.ToastAsync(target, title, severity)` for a toast alone. A toast of a unit of work leaves after its commit. `NotifyAsync`, `NotifyLocalizedAsync` and `PublishAsync` are unchanged. See [Notifications](../modules/realtime.md#notifications).
- Toasts in Blazor: `CoworkeeAppShell` (and so `CoworkeeLayout`) shows `notification.toast` (`ToastPayload`) as a snackbar, translated, with the link as *Open* action (`ToastNotifier`); `options.ShowToasts = false` turns it off.
- `RealtimeEvents.PublishAsync(target, type, payload)`: realtime events for an event target, after the commit of the pending unit of work. New topics `tenant:events` and `global:events` (`RealtimeTopics.TenantEvents`, `RealtimeTopics.GlobalEvents`), open to every signed-in user of the organisation or of all.
- Every `RealtimeEnvelope` carries `Id`, `At`, `Actor` (`ActorInfo(UserId, Name, ImpersonatorId)`) and `CorrelationId`, filled by the publisher; older clients ignore them, `@coworkee/client` types them (also `Toast`, `realtimeTopics.tenantEvents`/`globalEvents`/`session`). See [Who, when, why](../fundamentals/event-targets.md#who-when-why).
- The Aspire dashboard on the **Services** page: a highlighted card on top with **Open dashboard**, shown while the dashboard answers (the api asks it at most every 30 seconds, 1.5 seconds timeout). A local run passes the dashboard's address with the browser token (`/login?t=…`), a deployment to Azure Container Apps the dashboard component of its environment (`https://aspire-dashboard.ext.<default domain>`), as `Coworkee:Services:dashboard` (`CoworkeeServicesOptions.Dashboard`). Docker Compose and Kubernetes run a dashboard without a public address and show none unless the setting is set. See [The Aspire dashboard on the Services page](../hosting/aspire.md#the-aspire-dashboard-on-the-services-page).
- `coworkee deploy azure --apply` writes the dashboard into the deployment record (`urls["aspire-dashboard"]`); Coworkee Studio lists it first as **Aspire dashboard**.

### Changed

- The four change-tracker interceptors are one collector now: `RealtimeChangeInterceptor`, `WebhookChangeInterceptor`, the Elsa `EntityChangeInterceptor` and `AuditTrailInterceptor` (all internal) became sinks of `EntityChangeCollector`; their output is byte-for-byte the same (golden tests). An `IInterceptor` of the app that added rows after the audit trail ran is unaffected; audit entries are still taken before snapshots and the outbox.

### Fixed

- A stuck mail queued again by `MailOptions.RetryStuckSending` is sent with the mail connection of its own organisation; the sweep runs without one and sent it through the system's connection.
- SQLite copies of client entities: a collection column the server's snapshot leaves `NULL` (a list of the row type outside the copy's `Expand`, e.g. `List<OrderLineDto> Lines`) reads as an empty collection, or `null` where the property is nullable. Before, every query of such a set failed with *The data is NULL at ordinal n* and went to the server while the sync ring showed the copy as current. Apps with a collection-free row type as a workaround can keep it. See [SQLite in the browser](../ui/client-entities.md#how-the-copy-works).
- A client entity set whose local copy cannot answer a query logs a warning the first time (with the reason; later ones at debug level) instead of going to the server silently.
- **Realtime stopped after the token lifetime.** The hub closed a connection whose access token expired with `Abort()`, which tells SignalR clients not to reconnect (`allowReconnect: false`): live updates went quiet after 15 minutes (the default token lifetime) until the page was reloaded, in every deployment and locally. The hub now closes it like a server shutdown does, the clients (Blazor, `@coworkee/client`, own SignalR clients with automatic reconnect) connect again at once with a fresh token and subscribe their topics again. No action needed. See [Topics](../modules/realtime.md#topics).
- **A Redis that answers after the service starts.** Container Apps and Kubernetes start Redis and the services side by side; the shared Redis connection threw when Redis did not answer yet, and presence, session changes, permission rechecks and cache invalidation stayed per instance until the service restarted. The connection now keeps trying and makes its subscriptions once Redis answers. See [Scaling out with Redis](../hosting/redis.md#how-it-works).
- **Azure Container Apps without Redis** (`options.WithoutRedis()`): the services ran with Container Apps' default scale rule (up to 10 replicas); an event reached the clients of its own replica only, a sign-in cookie its own replica only. Without Redis every service now runs as one replica; with Redis (the default) they scale out as before, now with the ingress' sticky sessions: a SignalR client that negotiates (`@coworkee/client`, a frontend of the app's own) got a 404 when its connection reached another replica than its negotiate request. See [Scaling out with Redis](../hosting/redis.md#deployments).

## 0.0.1.95 (2026-11-19)

### Breaking changes

- **Nextended 10.1.66**: its Aspire packages use Aspire 17.0.0 and target net10.0 only; apps that pin Nextended packages move up (`coworkee update` does it).
- **Client values** need a migration of the app: the new table `cw.ClientValues` (`coworkee migrations add AddClientValues`).
- **Aspire 17.0.0** (from 13.6.5): `Coworkee.Aspire` and the template use Aspire 17.0.0, `Aspire.Hosting.Kubernetes` 17.0.0 (now stable) and `Aspire.Hosting.Keycloak` 17.0.0-preview.1.26567.5. The Aspire 17 packages target `net10.0` only. `CommunityToolkit.Aspire.Hosting.MailPit` and `.Ollama` stay on 13.6.1 (their 17 builds are betas so far). `coworkee update` moves `Aspire.AppHost.Sdk`, `Aspire.Hosting.Testing` and the other Aspire packages of the app to 17.0.0.
- `Aspire.AppHost.Sdk` is obsolete in Aspire 17 (`ASPIRE012`, an error under `TreatWarningsAsErrors`). The app host keeps it with `<SuppressAspireAppHostSdkObsoleteWarning>true</SuppressAspireAppHostSdkObsoleteWarning>`; `coworkee update` adds the property. `Coworkee.Aspire` still adds the services as `ProjectResource` from the `Projects.*` types, so `AddMigrations`, `AddApi`, `AddWeb` and the other `CoworkeeApp` methods are unchanged.
- The build of an Aspire 17 app host needs the Aspire CLI bundle (dashboard and orchestrator, no longer NuGet packages): an installed [Aspire CLI](https://get.aspire.dev) 17, or the build fetches it once through `dotnet dnx aspire.cli` into `~/.aspire`. `AspireUseCliBundle=false` is an error now (`ASPIRE013`); the template's `NoWarn` for `ASPIRE010` is gone.
- Aspire 17 marks `AddProject` obsolete (`CS0618`) in favour of `AddDotnetProject` (package `Aspire.Hosting.Dotnet`, returns a `DotnetProjectResource`). App hosts that call `builder.AddProject<...>` themselves suppress `CS0618` there or move the call; `coworkee update` lists the places.
- Since Aspire 17 `dotnet run` of an app host hands over to `aspire run` (the Aspire CLI), which refuses the publish operation (*use aspire publish instead*) and shows its own screen instead of the app host's log. `coworkee run`, `coworkee deploy` and the Studio set `ASPIRE_SUPPRESS_CLI_RUN_HOOK=1` and run the app host themselves as before; a plain `dotnet run` or F5 goes through the Aspire CLI and writes an `aspire.config.json` next to the app host.


### Added

- `CoworkeeAppShell`: Coworkee's startup and providers without the admin chrome (setup check, sign-in redirect, preferences, theme, language, head script, MudBlazor providers, session guard, live settings, end of the loading screen) around a layout of the app's own; `Theme` fixes a `MudTheme` instead of the organisation's theme, `DarkMode` fixes the colour mode. `CoworkeeLayout` now renders inside it, no action needed. See [A layout of your own](../ui/customizing.md#a-layout-of-your-own).
- `options.Pages.Only(params string[] keys)`: keeps only the listed library pages and turns off all others (`Only()` keeps none), for a client that must not reach the administration. An unknown key stops the app at start. See [Pages of the library](../ui/customizing.md#pages-of-the-library).
- App host: `app.AddBffClient<T>(suffix, displayName, allowImpersonation, forwardedPrefixes)` adds another Blazor client with its own host: the next OIDC client of the auth server, its own session cookie `{name}-{suffix}`, `/hubs` forwarded by default, impersonated sessions with `allowImpersonation: true`; its own container in a deployment. See [Another Blazor client](../hosting/aspire.md#another-blazor-client).
- `CoworkeeDataTable` for a list look of the page's own (all optional, without them nothing changes; see [a list look of your own](../ui/data-table.md#a-list-look-of-your-own)):
    - `ColumnChooserContent` and `ViewMenuContent` (`RenderFragment<CoworkeeDataTable<T>>`) replace the column menu and the views menu; `LayoutColumns` (`DataTableColumn`: `Key`, `Title`, `Visible`) and `SetColumnsAsync(keys)` read and set the columns, `ApplyStateAsync(DataTableState)` is public and works before the first render.
    - `Toolbar="false"` hides the tool bar and the filter chips; `@bind-SearchText`, `@bind-Sort` (`IReadOnlyList<DataTableSort>`), `FacetGroups` (with `Selection`), `FacetsLoaded`, `TotalCount` and `TotalCountChanged` feed a filter bar of the page.
    - `ColumnFilterSort="true"`: *Sort* entries (ascending, descending) on top of every column filter, beside the facet values with their counts (server or local copy).
    - `RowActions="false"` drops the action column; rows still open by a click.
    - `ItemTemplate` and `View` (`DataTableView.Table`, `Cards`): the rows as cards with the table's query, the next page when the end of the cards scrolls into view; switching from endless scrolling to cards loads the first page at once.
- `ClientEntitySwitch` outside a table: `EntitySet` names the set, `Table` is optional now. See [the switch in the table](../ui/client-entities.md#the-switch-in-the-table).
- Global search pages and totals: `GET /api/v1/search` and `/stream` take `skip` (leave out a provider's first hits, at most `Coworkee:GlobalSearch:MaxSkip`, default 1000) and `totals=true` (`GlobalSearchProviderStatus.Total`, `GlobalSearchEvent.Total`); `IGlobalSearchApi.SearchAsync(text, types, limit, skip, totals)`, `GlobalSearcher.SearchAsync`/`StreamAsync` overloads with `skip` and `totals`. `IGlobalSearchProvider.CountAsync` (default null) counts the matches; sets of `AddGlobalSearch` count. Own `IGlobalSearchApi` fakes keep compiling (default member). See [Pages and totals](../web/global-search.md#pages-and-totals).
- Global search of an OData set: `LeadFields(when, fields)` searches fields an index answers (a number column) alone first whenever `when` says so (e.g. a user who sees millions of rows) and streams their hits before the other fields are read. See [lead fields](../web/global-search.md#lead-fields-for-large-sets).
- Reports hosted in another app: `ReportingOptions.BasePath` (default `reports`) moves the report pages, their links and the navigation entry; `Dashboards`, `Subscriptions` and `DataPages` (all default `true`) turn off *Set as my dashboard*, *Subscribe by mail* and drill-down to the generic data page; `ReportPage.AllowEdit` (default `true`) shows a report read-only also to its owner. See [Reports in another app](../modules/reporting.md#reports-in-another-app).
- Chart look of the reports: `ReportingOptions.Colors` replaces the theme's series colours, `ReportingOptions.ConfigureChart` changes every chart's ApexCharts options after the module built them (square bars, solid grid lines). See [Reports in another app](../modules/reporting.md#reports-in-another-app).
- Notifications: `category` takes several categories separated by commas, `oldestFirst=true` turns the order (`NotificationFilter.OldestFirst`, `GetNotifications.OldestFirst`). See [Notifications](../modules/realtime.md#notifications).
- `CoworkeeLocalizer.CustomizeCulture` adjusts the culture the client formats with after every language switch (a user's date pattern, a 24-hour clock); `ApplyCulture()` applies it again and re-renders. See [Formats of your own](../modules/localization.md#formats-of-your-own).
- Client values: free values of a client under a key (list layouts, templates, presets), the user's own or the organisation's global one for every user, merged on read (`isUserValue`). `/api/v1/client-values` (list, keys, `value?key=`, `PUT`, `DELETE`), permission `Settings.ClientValues.ManageGlobal` for global values, limits `Coworkee:ClientValues` (`MaxValueBytes` 65536, `MaxKeysPerUser` 1000), live over the user's topic and `tenant:client-values`; `IClientValues` in the Blazor client (`GetAllAsync`, `FindAsync`, `GetAsync<T>`, `SetAsync`, `DeleteAsync`, `Changed`). New table `cw.ClientValues`: **add a migration** (`coworkee migrations add ClientValues`). See [Client values](../modules/settings.md#client-values).

### Changed

- Pages opened with `?embed=1` (windows of AirWorks) now follow setting changes live like the full app (`SettingsLiveUpdates` moved from the chrome into the shell).

### Fixed

- `coworkee deploy azure` (and every publish to Azure Container Apps or Kubernetes) no longer hangs on Aspire 17: deploy parameters without a value (public addresses, administrator, mail server) are optional now, because Aspire 17 prompts for an empty required parameter and nobody answers without the Aspire CLI. They still start empty, as before.

## 0.0.1.94 (2026-11-16)

### Added

- Page **Local copies** (`/admin/local-copies`, page key `local-copies`, `Settings.Manage`, system organisation only, comes with `AddCoworkeeClientEntities`): every entity set that could be mirrored (OData sets with a `Guid` `Id`), marked in code or not, with copy (server only, memory, SQLite or automatic), row limit, batch, parallel pages, refresh interval and default mode, each with the source that decided it (default, attribute, code, service, override); edit per set in a sheet, reset to the code. Changes apply live: the API reads the overrides with `IOptionsMonitor`, open clients are told (`global:client-entities`), load the manifest again and restart only the copies whose settings changed. See [Change it at runtime](../ui/client-entities.md#change-it-at-runtime-the-page-local-copies).
- Configuration `Coworkee:ClientEntities:Sets:{EntitySet}` with `Copy` (`Off`, `Memory`, `Sqlite`), `MaxRows`, `BatchSize`, `ParallelPages`, `RefreshInterval` and `DefaultMode` (`Client`, `Server`), applied after attribute, options and service: `Off` keeps a marked set on the server, `Memory`/`Sqlite` also mirrors an unmarked one. The page saves it as app configuration (section registered by the Settings module).
- `ClientEntitySettings.Copy` and `ClientEntitySettings.DefaultMode`; the manifest carries both (`ClientEntitySetInfo.Copy`, `.DefaultMode`). The client keeps a set in the engine the server names; `Sqlite` without the SQLite package or native SQLite stays in memory and logs a warning. Without a value the client app decides as before.
- `IClientEntityEngine.OpenRequested<T>(key)` (a store whatever the engine's own row type choice) and `IClientEntityEngine.IsAvailable`; both have defaults, own engines need no change. `ClientEntities.Reconfigured` tells tables that a set's settings changed.
- `GET /api/v1/client-entities/admin` (`GetClientEntityAdmin`, `Settings.Manage`).
- Virus scan of uploads (`Coworkee.Storage`): `IVirusScanner` with `ScanAsync(content, fileName)` and `VirusScanResult` (`Clean`, `NotScanned`, `Infected` with the finding, `Failed`; `RefusalFor(fileName)`). The default `ClamAvVirusScanner` asks clamd (`INSTREAM`) at `ConnectionStrings:antivirus`; without that connection string every file passes (logged once at Information), with it a finding refuses the file with its name and a clamd that gives no verdict refuses it as not checked. The files, record attachments, chat files and registration documents call it before they store a file; an own `IVirusScanner` replaces the default. No action needed: without `ConnectionStrings:antivirus` nothing changes. See [Virus scan](../modules/storage.md#virus-scan).
- App host: `options.UseAntivirus()` adds a ClamAV container `clamav` (`clamav/clamav:1.4`, streams up to 2 GB, locally with the signatures of the image) that goes along into deployments (1.5 CPU, 3 GiB and TCP ingress inside the environment on Container Apps) and gives every service with `Coworkee.Storage` but the migrations `ConnectionStrings:antivirus`; `options.UseAntivirus(clamd)` takes a clamd of your own, `builder.AddClamAv()` the container without `AddCoworkeeApp`.
- CLI, template and Studio: the option `antivirus` (`coworkee new --antivirus`, `coworkee add antivirus`, `coworkee remove antivirus`, the card *Virus scan* among the infrastructure of the Studio; the preset *SaaS platform* has it on).
- Services page: health checks tagged `CoworkeeServicesOptions.HealthCheckTag` are tiles with their state and description (ClamAV as `antivirus`: *Healthy* with version and signature date, *Degraded* while it loads its signatures). `ServiceHealth.Degraded` and `ServiceDto.Description` are new; code that switches over `ServiceHealth` handles `Degraded`.

### Fixed

- `ApiException.Message` is the readable reason: the validation messages, else the problem's title, else its code, else the status. Components that show only the message named the code before: a refused upload on the page **Files** read *ApiException: validation*, now *ApiException: Could not complete the security scan on the uploaded file.* (or the size or type rule). `SnackbarApiExtensions.Describe` returns the same message. Code that compared `exception.Message` with a code compares `exception.Code` instead. See [Calling your API](../ui/client.md#calling-your-api).
- The page **Files** is live: uploads, new folders, renames, moves and deletions of other sessions (`type:StoredFile`, `type:FileFolder`) reload the drive once per burst, and the folder the user is in stays open. See [Files](../features/files.md#the-files-page).
- A burst of realtime changes (one event per changed row, e.g. a sync job updating 40 shipments) no longer renders an open `CoworkeeDataTable` twice per event: the events only start the settle delay and the table renders once after its one reload. In an app with 23,000 shipments that took 1.5 to 3.4 seconds of a blocked browser every minute on the shipments page; requests and clicks during it waited.

## 0.0.1.91 (2026-11-15)

### Added

- The admin user page takes tabs from modules and apps: `services.AddUserDetailTab<TComponent>(title, permission, icon, order)`; the component gets `[Parameter] Guid UserId`, the tab shows only with its permission.
- The admin user page has the tab **Files** (`Files.View`): the user's registration documents and their other uploads apart, with preview and download, live.
- The documents step of the registration shows each document as a drop zone with its rule in words (*Images, PDF · up to 10 MB*), the chosen file with name, size, type icon and a remove button, checks type (wildcards included) and size in the browser before the submit and lists the required documents still missing above the submit button. Server checks are unchanged; without script the native file fields work as before. See [Registration](../security/registration.md).
- Coworkee Studio, step *Sign-in*: the seven layouts `Card`, `Split`, `Slide`, `Spotlight`, `Poster`, `Stack` and `Minimal`, each with an animated sketch of its own, and only the options the layout offers. Each background (page, form side, media side, panel, poster, cards behind) is the theme's, an image or video, a color or a gradient; the new gradient control has a preview bar with draggable stops (a click adds one in the color there), a color picker, the position and delete per stop, the kind (linear, radial, conic), the angle and *Animated*. The card *Look* holds side, surface `Solid`/`Glass`, *Aurora*, darkening, tilt and logo size where the layout has them. See [Coworkee Studio](../getting-started/studio.md#sign-in).
- CLI and app spec: `signInLayout` takes the new layouts; new options (and `branding` keys) `signInBackground`, `signInPageFill`, `signInPanelFill`, `signInBackgroundDim`, `signInSurface`, `signInAnimation`, `signInTilt` and `signInLogoSize`, checked like the sign-in pages check them (colors, two to eight stops, ranges) and left out with a warning where the layout does not offer them. The background file goes into the app host (`options.SignIn.BackgroundUrl`, a local file into `wwwroot/media`); fills and looks into `Coworkee:Auth:Design` of the `appsettings.json` of the auth server and the api; `coworkee add` carries them too. Specs with the old layouts `Glass` or `Aurora` become `Card` with `signInSurface Glass` or `signInAnimation Aurora`. `signInMediaSide` now depends on the layout (`Split`, `Slide`, `Spotlight`, `Poster`) instead of the media. See [Sign-in fills](../getting-started/cli.md#sign-in-fills).
- Sign-in styles **Spotlight** (the background fills the screen, the form floats in a full-height panel at one edge, a bottom sheet on phones), **Poster** (two columns without a card: the app name in huge letters with the sign-in title as claim, a calm form side with line inputs), **Stack** (the form card in front of two tilted cards that flip between sign-in and registration, option `Tilt`) and **Minimal** (no card, a large logo with `LogoSize`, the form right on the background). All work in light and dark mode, on phones and without motion for those who ask. See [Sign-in pages](../security/sign-in-pages.md#layouts).
- Both backgrounds of a sign-in design can be a color or a gradient besides an image or video: `PageFill` and `PanelFill` (`SignInFill` with `Color` or `Gradient`: linear, radial or conic, angle, up to 8 stops, optionally animated; colors as hex, `rgb()`/`hsl()` or a theme color like `primary`). The auth server, the preview and the Keycloak theme rebuild them from checked parts only, and text on a fill turns light or dark with its brightness. See [Backgrounds](../security/sign-in-pages.md#backgrounds-files-colors-and-gradients).
- `SignInLayoutOptions.For(layout)` says which options a layout shows (labels of its two backgrounds and of its side, surface, animation, darken, tilt, logo size); the admin card, the docs and the Studio use it.
- The admin card of a sign-in design shows only the options of the chosen layout, with a fill editor per background (*Theme default*, *Image or video*, *Color*, *Gradient*) and a multi-stop gradient control: live preview, click on the track to add a stop with the color at that point, drag or arrow keys to move it, per stop color, theme color and position, kind, angle, animation and presets. Both are library components (`FillEditor`, `GradientEditor` in `Coworkee.Client.Blazor.Components.Editors`). The layout thumbnails show the design's fills.
- The Aspire app host passes `options.SignIn` `Surface`, `Animation`, `Tilt`, `LogoSize`, `PageFill` and `PanelFill` to the auth server and the API.

### Changed

- **Glass** and **Aurora** are no longer layouts but options of **Card**: `Surface = Glass` and `Animation = Aurora` (Spotlight and the other layouts offer them where they fit). Stored designs keep working: `Layout` `Glass` reads as Card with the glass surface (its media becomes the page background when it has none), `Aurora` as Card with the aurora; the next save on the page **Sign-in** stores the new form. `SignInLayouts.Glass` and `SignInLayouts.Aurora` remain but are obsolete, `SignInLayouts.All` lists the seven layouts. An auth host's own `Pages/_DesignGlass.cshtml` or `_DesignAurora.cshtml` still wins. Own CSS for `body.layout-glass` or `body.layout-aurora` targets `body.layout-card.surface-glass` and `body.layout-card.with-aurora` now; the frosted panel is `.panel.glass`.
- The aurora drifts in the colors of the page fill when there is one, above the page background.

## 0.0.1.90 (2026-11-15)

### Fixed

- The documents on the admin page **Sign-in** show their whole rule (*Passport · Required · PDF document · up to 10 MB*) in apps with localization; they showed only the name, because the list translated the document's name instead of its rule text.

## 0.0.1.89 (2026-11-15)

### Breaking changes

- Documents at registration need a store in the auth host. Apps with `Coworkee.Files` add `typeof(Coworkee.Files.CoworkeeFileRegistrationDocumentsModule)` to the `DependsOn` of their auth module (`coworkee update` points to it); without a store the registration skips the documents.

### Fixed

- Documents at registration work in apps whose auth host loads no `Coworkee.Files`: turning them on in the admin stopped the auth server for good (an options validation failed at every start, so nobody could sign in). The new `CoworkeeFileRegistrationDocumentsModule` (`Coworkee.Files`) brings the store and the file tables to an auth host, without the file api; the template's auth host depends on it. Apps add `typeof(Coworkee.Files.CoworkeeFileRegistrationDocumentsModule)` to the `DependsOn` of their auth module; `coworkee update` points to it. See [Registration](../security/registration.md#where-documents-go).
- Documents asked for without a store no longer stop the auth server: the registration skips the documents step and logs an error naming the missing store.
- The documents on the admin page **Sign-in** are a list of rules, one line each (*Passport · Required · PDF document · up to 10 MB*), added and edited in a dialog. The accepted file types read as one field holding a list of chips, and the largest file lines up with its unit (KB, MB, GB), both in the variant of the form around them. List items edited in a dialog of a settings form are labelled with their `[Display(Name)]` (*Accepted file types*) instead of the property name (*ContentTypes*), and the optional translations come last.

## 0.0.1.88 (2026-11-15)

### Added

- Sign-in designs per theme: besides the default design, `Coworkee:Auth:Design:Designs` holds named designs (`Key`, `Name`, layout, media and its side, page background and darkening), and a theme names one with the new `CoworkeeTheme.SignInDesign` (theme option `SignInDesign`, a select in the theme editor; `AppTheme.Options` sets it for an app's themes). The sign-in pages show the design of the theme the browser used last (the BFF names it in the authorization request as `coworkee_theme`, the auth server keeps it in its cookie `coworkee-theme`; only built-in or published themes of the system organisation count, with their colors and logo), else the one of the default theme, else the default design, also for a design that is gone. Keycloak's page shows the default theme's design. Texts, app name and loading screen stay those of the default design. Existing configurations look as before; nothing to do. See [Designs per theme](../security/sign-in-pages.md#designs-per-theme).
- Two new sign-in layouts, on the auth server and in the Keycloak login theme: `Glass`, a frosted-glass card over the page background, the media or a gradient of the theme colors, and `Aurora`, a card over slowly drifting fields of the theme's primary, secondary and tertiary color (still with reduced motion). The style sheet has the new variable `--tertiary` (palette `Tertiary`), the Keycloak theme `--cw-secondary` and `--cw-tertiary`. An app that ships its own layout named `Glass` or `Aurora` keeps it (its view wins); one that added that name to `SignInLayouts` sees the tile twice and removes its entry.
- Admin page *Sign-in*, tab *Appearance*: the card *Sign-in designs* lists the default and the named designs as tiles with the themes that show each, adds, duplicates, renames and deletes them (deleting names the themes that fall back to the default design); the card below edits and previews the selected one. New components `SignInDesignList`, `SignInLayoutThumb` and `SignInDesignSelect`; `SignInDesignCard.Value` is now a `SignInLook` (the base of `SignInDesign` and `NamedSignInDesign`) with `Defaults`, `Title` and `Description`.

### Fixed

- Admin page *Sign-in*, tab *Registration*: the documents card says what it is for. *Documents at registration* with a short explanation, the switch *Ask new users for documents* shows the requested documents (each a card with its name or *Document 1* and *Required*/*Optional*), the button reads *Request a document*, and an empty list says that the registration skips the step.
- Admin page *Sign-in*: the tab *Appearance* has the card *Keycloak sign-in page* with the button *Apply to Keycloak* again (it stayed on the page Themes only when the design moved there). It shows wherever the API keeps a Keycloak login theme, i.e. in local runs.
- Sign-in through Keycloak on Azure Container Apps: the auth server asked for the realm at `http://keycloak:8080`, which Container Apps does not resolve (an app name answers on port 80 only), and answered 500 after the timeout. It now takes Keycloak's endpoint as each target resolves it, like the migrations: `http://keycloak:8080` in Docker Compose and Kubernetes, the public address on Container Apps. Redeploy to take it over.

## 0.0.1.87 (2026-11-14)

### Changed

- Admin page *Sign-in*: its own interface instead of the generic forms. Tabs *Methods*, *Security*, *Registration*, *Appearance* and *Texts* with a card per topic: a segmented choice for the sign-in methods, switches, numbers with units, allowed emails as chips, the registration documents as a list, the texts per language with a language switch, and one save bar with unsaved state and *Discard* in the sticky tab bar. Storage stays as it was (settings, the part `Registration` of the app settings, the section `Coworkee:Auth:Design`), so *Settings* shows and edits the same values; a fixed `ModeOverride`, locked or hidden configuration values and missing settings or a missing document store are respected. `SignInDesignCard` now edits a `Value` the page hands it and has no save button of its own. New component `SettingField` (one setting as a control of its type) and `SettingsModel.Definition`, `Get`, `Set`, `Editable` and `Select`. See [Sign-in pages](../security/sign-in-pages.md#on-the-page-sign-in).

### Fixed

- The sign-in page preview dialog starts hidden with MudEx's initial dialog class (`MudExCss.Classes.Dialog.Initial`) like every other dialog, so it no longer flashes in place before its open animation. A test now fails for any `<MudDialog>` in the library without the class.
- Sticky bars follow the layout: the tab bar of `StickyMergeTabs`, the sticky toolbar of the settings forms and the facets of a table stick at the new CSS variable `--cw-sticky-top`, below the top app bar or at the very top when the header sits left, right or at the bottom (plus the notch of a phone), instead of always below a top bar. The stuck tab bar has the surface as background and a shadow, merges with the toolbar of the open panel at its height without covering its buttons, and on phones leaves the sticking to that toolbar.

### Changed

- Nextended 10.1.65 and MudBlazor.Extensions 9.13.0: xlsx, csv and pptx files open in MudEx's spreadsheet and slide editors (read-only in file previews), its dialogs open with the MudEx animation. Apps that pin these packages move them up (`coworkee update` does it); MudExFileDisplayExcel, MudExFileDisplayExcelUniver, MudExFileDisplayPresentation and `IMudExFileService.ReadExcelFile` are gone.

## 0.0.1.86 (2026-11-14)

### Added

- Sign-in page: an optional page background (`Coworkee:Auth:Design:BackgroundUrl`, image or video, with `BackgroundDim` to darken it) behind the whole page in every layout, independent of the panel's media, also in the Keycloak login theme and in the Aspire app host's `options.SignIn`. The card on the Themes page edits it (with the file picker) and gets a *Preview* button that shows the real sign-in page with the unsaved design in a frame. The web app's content security policy allows the auth server's origin in `frame-src` for it; apps with their own `ContentSecurityPolicy` add it themselves for the preview. Videos on the account pages stand still when the system asks for reduced motion. Stored designs without the new values look as before; apps change nothing. See [Sign-in pages](../security/sign-in-pages.md).
- Admin page *Sign-in* (`/cw/admin/sign-in`, page key `sign-in`, `Settings.Manage`, system organisation in the menu): all sign-in and registration configuration in one place, through the forms of the settings page. The setting groups *Sign-in security* and *Accounts*, the `Registration` part of the app settings, the card *Sign-in page* (moved from the Themes page, which now links there) and the texts of the sign-in page. Nothing is stored differently; the Settings page shows everything as before. See [Sign-in pages](../security/sign-in-pages.md#on-the-page-sign-in).
- Sign-in page texts: `Coworkee:Auth:Design:Texts` (`Title`, `Subtitle`, `Notice`, each with a per language dictionary `Titles`, `Subtitles`, `Notices`) and `ShowAppName` (default `true`), rendered encoded on the sign-in page and passed to the Keycloak login theme. Unset, the page stays exactly as it was; apps change nothing.
- Settings: a definition can carry a `fixedValue` (`Add(..., fixedValue: ...)`, `SettingDefinitionDto.FixedValue`), shown read-only with a hint. `Auth.LoginMode` uses it for `Coworkee:Auth:External:ModeOverride`, so set the override for the API too.
- `SettingsForm` takes `Groups` (only these setting groups) and `AppConfigurationEditor` takes `Only` (only these property paths, the rest saved unchanged). Both reload when someone saves: a `SettingsForm` on its scope's settings topic unless it holds unsaved changes, an `AppConfigurationEditor` on the new topic `type:ConfigurationEntry` (`ConfigurationEntry` is `[Realtime(Settings.Manage)]`, the key as id, never the value).

### Changed

- The template's `.gitignore` ignores `.data/`, where the app host keeps the local blob storage and SQLite files (`Coworkee.Aspire` `BlobRoot`); `coworkee update` adds the line to existing apps.

### Fixed

- Saving the app settings (section `Coworkee`) no longer deletes the values of a section registered inside it, such as the sign-in design `Coworkee:Auth:Design`, and no longer lists them as changed.

## 0.0.1.85 (2026-11-13)

### Changed

- Nextended 10.1.64: generated types carry `[GeneratedCode("Nextended.CodeGen", null)]`; the first build after the update adds that line to every generated file once (commit it), `Defaults(d => d.GeneratedCodeAttribute(false))` keeps the files as they were. The fluent configuration takes types and attributes typed: `Attribute<T>(args)` (typed calls add up), `BaseType<T>()`, `Interface<T>()`, and TypeScript `IncludeTypesWithAttribute<T>()`. `BaseType(null)` needs a cast now: `BaseType((string?)null)`. Apps that pin Nextended packages move them up to 10.1.64 (`coworkee update` does it). See [Configuring in code](../fundamentals/dtos.md#configuring-in-code-fluent).

## 0.0.1.84 (2026-11-13)

### Fixed

- Testing: `DatabaseFixture.ResetAsync()` on SQL Server no longer fails a test when background work of the app (outbox, jobs, a request of the test before) deadlocks with it. The reset runs with `DEADLOCK_PRIORITY LOW`, so SQL Server rolls back the reset rather than the app's work, and it runs again (error 1205, up to 20 times), as Postgres already retries a lock it cannot get. Apps change nothing. See [Testing](../testing.md).

### Changed

- Nextended 10.1.63: the members of a generated DTO (and its TypeScript type) whose entity is a `partial` class spread over several files come in a fixed order, by file path and then position, instead of the order the compiler received the files (Visual Studio, CLI and incremental builds differed, e.g. a property of a second partial file jumped between first and last). Types from one file generate as before. Apps that pin Nextended packages move them up to 10.1.63 (`coworkee update` does it); regenerate once and commit the reordered files.

## 0.0.1.83 (2026-11-12)

### Added

- `FacetBehaviorAttribute.Display`: the display of a facet's values (`[FacetDisplay]`, `[CountryCode]`) set in code, for entities that cannot carry the attribute: `services.ConfigureFacet<Shipment>(x => x.LoadingPort, f => f.Display = "port")`. Set, it wins over the property's attribute; unset, the attribute applies as before. Apps change nothing. See [Facets without attributes](../web/odata.md#facets-without-attributes).

## 0.0.1.82 (2026-11-12)

### Added

- AI assistant: reads of data sets the browser holds as [client entities](../ui/client-entities.md) are answered from the local copy, in milliseconds instead of a database query. A `query_data` on a set the window names in `AiUiContext.LocalSets` streams a `client_query` event; the window answers it from the copy and posts the rows (the server tool's shape) to `POST /api/v1/ai/sessions/{id}/client-results`. The server runs the read itself when the copy cannot answer it or no answer comes within `Ai.LocalQueryTimeout` seconds (4 by default); `Ai.LocalQueries` = `false` switches it off. The audit marks these calls with the channel `chat-local`. Only the user of the running turn can answer, and only `query_data` goes to the browser; `global_search`, writes and MCP stay on the server. Apps change nothing. With several API instances route a user's requests to the same instance (sticky sessions), else the server answers after the timeout. See [Answers from the browser's local data](../modules/ai.md#answers-from-the-browsers-local-data).
- `IClientDataCache.LocalSets` and `QueryLocallyAsync(entitySet, query)`: the sets that answer locally right now and a query answered from the local copy as `LocalRows` (rows by field name and the total), or `null` when only the server can, also when it would hold fewer fields than the server's answer. `ClientEntitySetInfo.Fields` (manifest of `GET /api/v1/client-entities`) names the fields `query_data` returns of the set for the user. `IAssistantApi` has `SendClientResultAsync`; an own implementation of `IAssistantApi` adds it.
- AI assistant: `list_data_sets` names the `indexed` fields of each set (`DataSetInfo.Indexed`): the first property of every key and unfiltered index of the set's EF model, and those the set declares with the new `ODataEntityOptions<T>.IndexedFields(...)` (`AddODataEntity<T>(set, permission, o => o.IndexedFields(s => s.HouseBill))`, for a table of a foreign database whose EF mapping leaves out indexes). The descriptions of `list_data_sets` and `query_data` tell the model to filter on them. Apps change nothing. See [the tools of the assistant](../modules/ai.md#tools).

### Changed

- AI assistant: `query_data` reads the keys of the matching rows once and takes the total and the page from them instead of a count and a page query, so a filter no index serves reads the table once instead of twice (6.9 million rows: 1.4 million pages read became 0.7 million). Up to `Coworkee:OData:KeyedRowLimit` keys (default 50,000; `0` turns it off); with more matching rows it counts as before. Rows, order, total and fields stay the same; a call without `orderBy` returns its rows in the order the database reads the keys, which was never defined. Apps change nothing. See [the tools of the assistant](../modules/ai.md#tools).

## 0.0.1.81 (2026-11-12)

### Added

- Facets without attributes: OData facets, their counts and report labels read facets through Nextended's `FacetRegistry`, so facets configured in code (fluent `Facets<T>(...)` in a `CodeGenConfig` class, or `FacetRegistry.Register`) count like `[ProvideFacet]`. Entities with attributes only work as before. See [Facets without attributes](../web/odata.md#facets-without-attributes) and [Configuring in code](../fundamentals/dtos.md#configuring-in-code-fluent).
- Gravatar for user avatars: `UserAvatar` (and with it `UserCard`, the account menu, chat, comments, workflows, logs, profile and person pages) shows a user's Gravatar while they have no uploaded picture, and the initials when gravatar.com has none (`d=404`). An uploaded picture never asks gravatar.com. `UserCardDto` has the new optional `GravatarHash` (SHA-256 of the trimmed, lower-case email address; null with a picture). New setting `Theme.Gravatar` (*Gravatar pictures*, system, organisation or user, default `true`): `false` shows the initials only and no browser contacts gravatar.com. Privacy: with the setting on, gravatar.com receives the email hash and the viewer's IP address; apps that must not do that set `Theme.Gravatar` to `false` (for example `seed.Settings["Theme.Gravatar"] = "false"`). See [People](../ui/client.md#people).

### Changed

- Nextended 10.1.61 (`Coworkee.CodeGen` brings Nextended.CodeGen 10.1.61: fluent facets, `ViewDefaults`, `OrderLast`, `DeleteStaleFiles`). Apps that pin `Nextended.Core` below 10.1.61 fail the restore with NU1605: `coworkee update` raises the pinned Nextended packages.

### Fixed

- App bar at the left or right edge: the bar scrolled sideways. `overflow-y: auto` alone turns `overflow-x` to `auto`, and the account button kept its `ml-2` (an `!important` spacing class the side bar's `margin: 0` lost to), so it stood 8 px past the 64 px bar; a window too short for the bar added its vertical scrollbar to that. The side bar now hides horizontal overflow, uses a thin scrollbar, drops the margins of its buttons and leaves the name and the impersonation chip room for the scrollbar; the account button's drop-down arrow is hidden there as intended (the selector named a class MudBlazor does not use). Bars at the top and the bottom are unchanged.

## 0.0.1.80 (2026-11-12)

### Changed

- Nextended 10.1.59 (`Coworkee.CodeGen` brings Nextended.CodeGen 10.1.59): the generator keeps no state between compilations, so modules with a `codegen.json` built in parallel by one compiler server (Visual Studio, `dotnet build` of the solution) no longer write DTOs into each other's folders. `Coworkee.CodeGen` no longer sets `UseSharedCompilation` to `false`; those projects compile in the shared compiler server again. `coworkee update` moves the pinned Nextended packages (`Nextended.Core`, `Nextended.Web`, `Nextended.CodeGen`, `Nextended.Aspire.Hosting.*`). Nextended changes are additive: an app may pin any newer Nextended version, but none older than the one Coworkee references (NU1605).

## 0.0.1.79 (2026-11-11)

### Fixed

- Command palette: its backdrop lay over the palette, so results could not be clicked. The app bar is a stacking context (fixed with a z-index) and held the palette, whose dialog had no z-index of its own below the backdrop's 1450. The palette now sits beside the app bar (the bar shows only the search button, `CommandPaletteButton`) and its dialog lies above its backdrop, in every header position, in the second bar, in the overflow menu and hidden. Apps that place `<CoworkeeCommandPalette />` in a bar of their own should place it outside that bar with `ShowButton="false"` and open it from `<CommandPaletteButton OnClick="..." />`.

## 0.0.1.78 (2026-11-11)

### Fixed

- `CoworkeeDataTable`: a `PropertyColumn` through two or more navigations (`o => o.Supplier.Organization.Name`) threw a `NullReferenceException` in every row where a navigation before the last was null, also with a `CellTemplate` or `Editable="false"` (MudBlazor 9.12 guards only the last step of the cell expression and the grid reads the value for editing in any case). Every dotted `PropertyColumn` gets a null safe cell, sort and group function at any depth, also in the rows of open groups; the OData paths stay the same. See [Data tables](../ui/data-table.md#columns-grouping-and-views).

### Changed

- Security updates: ASP.NET Core, EF Core and Microsoft.Extensions packages 10.0.15 (`Microsoft.AspNetCore.SignalR.StackExchangeRedis` 10.0.14 has the high-severity advisory GHSA-wr8v-9x5q-ggcm), Aspire 13.6.5 (app host SDK, `Aspire.Hosting.*`, `Aspire.Hosting.Testing`, `Aspire.StackExchange.Redis`; 13.6.4 has GHSA-f7vh-h5g3-7jrh; `Coworkee.Aspire` references `Aspire.Hosting.AppHost` 13.6.5 itself, as the Nextended Aspire packages bring 13.6.4). New apps get them; `coworkee update` moves the pinned Aspire packages and the app host SDK. Apps: raise their 10.0.14 references to 10.0.15 too, otherwise the restore fails with NU1605.
- Nextended 10.1.55 (`Coworkee.CodeGen` brings Nextended.CodeGen 10.1.55): a second `[AutoGenerateDto]` on an entity generates one more DTO, a view; an entity with one attribute generates the same as before. See [DTOs and mapping](../fundamentals/dtos.md#mark-the-entities).

## 0.0.1.77 (2026-11-11)

### Fixed

- Enums over the wire: OData and the API send enum names, but `IODataClient`, `ApiClientBase` (and so the application service proxies), client entities and `Coworkee.Client` read with web defaults only, so a DTO with an enum failed on `"Status":"Shipped"`. They all use `CoworkeeJson.Web` (`Coworkee.Contracts`) now: names and numbers read, `[Flags]` round-trip as `"A, B"`, request bodies carry names (the API's minimal APIs accept names and numbers; an own MVC controller needs a `JsonStringEnumConverter` in its `JsonOptions`). `Coworkee.Client` references `Coworkee.Contracts`. See [OData from the Blazor client](../web/odata.md#from-the-blazor-client).
- `CoworkeeDataTable`: a `PropertyColumn` through a navigation (`o => o.OrderStatus.Code`) threw a `NullReferenceException` where the navigation was null when the grid grouped the loaded page (data source, client without `GroupAsync`) or sorted its items, and a value type behind it showed `0`. Such columns get null safe sort and group functions (unless the page sets `SortBy`/`GroupBy`), the cell stays empty, the OData paths stay the same. `None` stand-in objects in DTOs can go. See [Data tables](../ui/data-table.md#columns-grouping-and-views).

## 0.0.1.76 (2026-11-10)

### Changed

- User administration: the *Roles* tab is one filterable checklist of all roles, the user's roles ticked on top, with a count (*3 of 12 assigned*); the *Groups* tab shows *Member of* on top and the other groups below as a virtualized checklist (lazy tree without filter text, server search matches by path with it). *Add role*, *Add group* and their pickers are gone, and the dialogs of the users list (*Roles of Bob* …) are usable at once. A clicked row keeps its place until the filter changes, the tab opens again or a realtime reload comes after three seconds without a click. All three tabs say *Read only* to who may not change them. E2E tests that clicked `user-roles-add`/`user-roles-picker` tick the role in `user-roles-list` instead; the rows carry `data-role`/`data-group` with the id. See [User administration](../features/identity.md#user-administration).

### Fixed

- Azure Container Apps: SQL Server ran with the default 0.5 CPU and 1 GiB, ran out of memory under load ("insufficient system memory in resource pool 'internal'"), refused connections in the pre-login handshake, and every sign-in and page load failed. The SQL Server container gets 1 CPU and 2 GiB now; deploy again.
- Permissions in the browser: a server that did not answer (5xx, no connection) counted as "no permissions": the navigation emptied and pages said *You lack the permission for this page* although the user was signed in. Only a refusal (401, 403) means no permissions now; otherwise the last known permissions stay, `PermissionStore.Unavailable` is set, the page shows *The server does not answer right now. Trying again…* and the store asks again after a few seconds.
- Realtime: behind several instances (Container Apps scales out) the negotiate request and the WebSocket after it landed on different instances; the second answered 404 and the connection stood only after a few attempts. The client opens the WebSocket directly (no negotiate) and falls back to the negotiated connection where WebSockets do not get through.

## 0.0.1.75 (2026-11-10)

### Added

- CLI: `--codegen` for `coworkee module add`, `coworkee entity add` and `coworkee entity import` (MCP tools `add_module`, `add_entity`, `import_entities`: `codegen`). Instead of writing `<Entity>Dto` and its mapping once, the CLI marks the entity with `[AutoGenerateDto]`, references `Coworkee.CodeGen` (and `Riok.Mapperly`) in the module, creates a `codegen.json` next to it when there is none and builds the module once, so DTO and mapping are generated on every build and the next build compiles. Mapperly is the default mapping, `--mapping Manual` takes the generated extension methods. References must point to generated entities of the same module; inverse collections stay out of the DTO. See [DTOs and mapping](../fundamentals/dtos.md#with-the-cli) and [CLI](../getting-started/cli.md#generated-dtos).

### Fixed

- `Coworkee.CodeGen`: projects with a `codegen.json` compile in a compiler process of their own (`UseSharedCompilation` `false`). Nextended.CodeGen shares its generator between the compilations of one compiler server, so two modules with generated DTOs built in parallel wrote DTOs into each other's folders and broke the contracts build. Apps that worked around it can drop their own setting.

## 0.0.1.74 (2026-11-10)

### Added

- User page (*Administration › Users › a user*): tabs *General*, *Roles*, *Groups*, *Permissions* and *Sessions*. Roles and groups are filterable, virtualized tables; *Add role* opens a filterable list, *Add group* the lazy group tree with its search (no more list of the first 200 groups, so organisations with thousands of groups work). Every tick and every remove saves on its own at once: the change shows before the server answers, saves run one after another in the background without locking the page, and a failed one takes back only its item and says why in a snackbar. The tabs reload when another administrator changes roles, groups or grants (`RealtimeTopics.TenantPermissions`). *Permissions* lists what the user holds with its source (role, role through a group, group, granted directly, computed) and grants permissions to him directly (`Identity.Permissions.Manage`). The tabs are components of their own (`UserRolesTab`, `UserGroupsTab`, `UserPermissionsTab` in `Coworkee.Client.Blazor.Components.Users`, parameter `UserId`) ([user administration](../features/identity.md#user-administration)).
- Users list: an action menu per row with *Roles…*, *Groups…*, *Permissions…* and *Sessions…* (the same components in a side sheet), *Send password reset*, *Sign out everywhere*, *Lock*/*Unlock*, *Log in as* and *Delete user*, each with its permission. `UserRow` has the new optional member `LockoutEnd`.
- Single changes instead of whole sets, so two administrators editing the same user do not undo each other: `POST`/`DELETE /api/v1/identity/users/{id}/roles/{roleId}` (`AddUserRole`, `RemoveUserRole`, `Identity.Users.Manage`), `POST`/`DELETE /api/v1/identity/permissions/grants/{providerType}/{providerKey}/{name}` (`AddGrant`, `RemoveGrant`, `Identity.Permissions.Manage`); memberships use the existing `groups/{id}/members/add` and `remove`. `GET /api/v1/identity/users/{id}/permissions/sources` (`GetUserPermissions`, `Identity.Users.View`) returns `UserPermissionsDto`. `ICoworkeeApi` has the new members `AddUserRoleAsync`, `RemoveUserRoleAsync`, `AddGrantAsync`, `RemoveGrantAsync` and `GetUserPermissionsAsync`: hand-written implementations and test fakes add them.
- Coworkee Studio, deploy wizard: the subscriptions of every account the Azure CLI keeps signed in (`az account list --all`), grouped by account and tenant; the account follows the picked subscription. *Sign in with another account* runs `az login`, with an optional tenant (`--tenant`, for guest access), and keeps the other accounts signed in. An update preselects the subscription of its record; when no signed-in account sees it, the wizard says so and prefills the record's tenant for the sign-in. See [Studio](../getting-started/studio.md#deploy).
- Own Azure sign-in per app (off by default): the Studio switch *Own Azure sign-in for this app* and `coworkee deploy azure --apply --own-azure-sign-in` give the app its own Azure CLI folder (`AZURE_CONFIG_DIR` = `~/.coworkee/azure/<app>-<hash>`, never in the repository) for every `az` call, the deploy and the app host; the global sign-in stays untouched. The record keeps `ownAzureSignIn`, so updates use the same sign-in; `--own-azure-sign-in false` turns it off. See [Deployment](../hosting/deployment.md#deploying-from-your-machine).
- Theming: `ShowAppNameInAppBar` and `ShowAppNameInNav` decide whether the app's name shows next to the logo in the app bar and at the head of the navigation (both on by default, as before).
- One declaration of a set's search fields: `AddODataEntity<T>(set, permission, o => o.SearchFields(p => p.Name, p => p.Brand!.Name))` serves `$search`, the search box of every `CoworkeeDataTable` of the set without own `SearchFields` (the table asks `GET /api/v1/search/fields` once per session) and `AddGlobalSearch<T>`, which no longer needs `Fields` when the set declares them. `Searchable="false"` hides the box ([search fields](../ui/data-table.md#search-fields)).
- Command palette: records of a [client entity](../ui/client-entities.md) whose copy is in the browser show at once from the copy, before the server answers; the server's hits of the same records join without doubles. `GET /api/v1/search/providers` tells the client how (`GlobalSearchProviderDto.Local`); `IGlobalSearchProvider.Local` and `IGlobalSearchApi.GetSearchFieldsAsync` are new members with defaults ([local copies first](../web/global-search.md#local-copies-first)).
- Command palette: **Ctrl+Enter** (**Cmd+Enter**) opens all results (`/search?q=`); the footer shows it ([command palette](../ui/command-palette.md)).

### Changed

- Users list: the roles column only shows the roles; they change through *Roles…* of the row's menu, one role at a time. The inline effective-permissions panel and the icons of the row are gone (*Permissions…* and the menu replace them). `GroupTree` takes `NodeChecked` to report one checkbox click at a time.
- Command palette: **Enter** right after typing opens the chosen entry only when its title is exactly what was typed (a full number, a command's name); otherwise, also while the search runs or without hits, it opens all results. After choosing with the arrows or the mouse it opens the entry as before.
- Data tables over a local copy wait 90 ms after the last key before searching instead of 300 ms (the server keeps 300 ms).

### Fixed

- Azure deployment with several signed-in accounts: Aspire's Azure CLI credential asked `az` for a token of the tenant only and got the account of the CLI's default subscription, which may not see the target subscription. With `Azure:CredentialSource=AzureCli` and `Azure:SubscriptionId` (as `coworkee deploy azure --apply` sets them), `AddCoworkeeApp` asks for the token of the subscription. Update the Coworkee packages of the app host.
- Group picker: an administrator adding or removing a membership (or moving or deleting a group) reached the member only after a reload; the picker kept the lost group and the browser copies (client entities) kept its rows. `GroupScopeState` now follows `RealtimeTopics.TenantPermissions`, reloads the user's groups once per burst and, when they or the selection changed, drops the copies of the old scope and raises `Changed`, so tables reload at once.
- Azure Container Apps: the *Services* page of a deployment listed nothing. The tools' public addresses were left out of `Coworkee:Services` on Azure; they are written again. Deploy again.
- Layout: with the app bar at the left or right edge alone and the navigation unpinned (overlay), the navigation could not be opened any more: its only menu button sat in the hidden navigation. The side bar shows a menu button then.
- Theming: the theme's logo was squeezed to the width of its place; it keeps its proportions now.
- Client entities in SQLite: every search of a data table went to the server. The filter's `tolower` became `ToLowerInvariant`, which EF Core does not translate; it is SQL's `lower()` now. Filters on nested objects (JSON columns) or computed properties, and orders by them, run on the copy's rows in memory instead of the server.

## 0.0.1.73 (2026-11-10)

### Fixed

- Sessions page (*Administration › Monitoring › Sessions*): the list of active sessions never loaded, the bar kept running, and after *Show ended* and back the rows of the ended mode stayed. `UserSession.EndedAt` and `EndReason` had no public setter, so the OData model left them out and the server refused the page's filter `EndedAt eq null` (400); the ended list showed no end and no reason. Both are in the model now.
- Mail log (*Administration › Communication › Mail log*): the search, the campaign filter and sorting by date were refused (400) and the rows came without recipient, subject, template and date: `OutgoingMail.To`, `Subject`, `TemplateName`, `CampaignId` and `QueuedAt` had no public setter and were missing from the OData set `Mails`. They are in it now.
- Data tables: a query the server refuses shows *The data could not be loaded.* and an empty table instead of a running bar over the rows of the last load.

## 0.0.1.72 (2026-11-10)

### Changed

- Coworkee Studio: the language code in the title bar opens a menu with the language of the system and the eight languages, the current one checked, instead of switching to the next language on every click.

### Fixed

- Azure Container Apps: the Grafana dashboards of a deployment stayed empty because the services could not resolve the collector (`Name or service not known (otel-collector:4318)`): Container Apps gives an app named `otel-collector` no name inside the environment. The collector is named `telemetry` in an Azure deployment; deploy again, then delete the old `otel-collector` container app.
- Coworkee Studio: the logo of the title bar stays hidden while the mark of the splash flies onto it, so only one logo is seen; it appears when the mark lands, also when the animation is skipped.
- Sessions page (*Administration › Monitoring › Sessions*): it loaded again and again. Its filter of active sessions carried the current time, so every render was a new filter and the table reloaded, with the user names and counts, as long as a load took more than a second. The filter is now set when the mode changes. *Show ended* loads once with the filter of the new mode (it also loaded with the filter of the mode just left, and the two loads raced: rows of both modes, columns of one). The page marks the caller's own session (*This session*) and a session that ran out without an end (*Expired*, no actions), so two rows of one user read as two sessions.
- Client entities: the sync ring of the table toolbar showed nothing while a copy in SQLite loaded. SQLite takes the whole copy as one snapshot file, so no rows arrived one by one and the ring by rows stayed at zero. A download with no row in yet shows a running ring, at no cost to the sync; downloads page by page keep their ring by rows.
- Advanced filter and enums: in a SQLite copy, `has` (the rules of a `[Flags]` enum) matched nothing, because the copy keeps enums by name and the bits read 0 from the text; it now compares the names of every value with the flag. The query builder of a server table takes a `[Flags]` enum of the client as a plain enum when the server's facet of the property says so: its rules compare with `eq` instead of `has`, which a server with a plain enum (stored as text) could not answer, and the zero member is a choice again.

## 0.0.1.71 (2026-11-10)

### Fixed

- Coworkee Studio: the tiles of the start page grow with their text instead of cutting it off (*Run, deploy or extend an app you made.*); the deploy card of the create page puts its buttons under the status text, which they squeezed to a few letters per line.

## 0.0.1.70 (2026-11-09)

### Added

- Coworkee Studio speaks French, Spanish, Italian, Dutch, Polish and Portuguese besides English and German: the language box in the settings lists them all, the language code in the title bar switches to the next one, `--lang` takes their codes ([Language and updates](../getting-started/studio.md#language-and-updates)).

### Fixed

- `coworkee deploy azure --apply` hung in the publish step when a parameter had an empty value (SMTP host, port, user and sender without a mail server): Aspire counts an empty value as missing and waits for one silently. The CLI keeps empty values out of Aspire's deployment state and removes those a former deployment left there; the app host starts a parameter with an empty configured value empty too.

## 0.0.1.69 (2026-11-09)

### Added

- `coworkee deploy azure --resource-group <name> --location <region> --apply` deploys to Azure Container Apps into that one resource group (made when missing; deployments scoped to it, nothing at the subscription): it checks the Azure CLI sign-in with a real token, keeps the generated parameters per deployment in `.coworkee/deployments/<name>.secrets.json` (git ignored), lets Aspire build, push and deploy, runs the migrations job and writes `.coworkee/deployments/<name>.json` with the addresses ([Deployment](../hosting/deployment.md)).
- Azure Container Apps, found in the first real deployment and fixed in the library: public, tool and single-page-app addresses come from the apps themselves (no address parameters); parameters without value no longer make the publish wait silently; managed storages get unique names; the services' files volume is one share; secret names lose their dots; containers with state run as one replica; Azure Files mounts skip byte-range locks (SQLite of Grafana and WebDataStudio); Grafana keeps its data under `/var/lib/grafana-data` so its baked dashboards stay visible; the auth server retries seeding its clients until the schema exists.
- Coworkee Studio: an existing app (*Open existing app*, *Recent*, *My apps*) opens its overview instead of the wizard: run status with **Start**/**Stop** and links, its deployments from `.coworkee/deployments` with their addresses, folder, solution and VS Code; **Edit in the wizard** leads to the changes ([Open existing app](../getting-started/studio.md#open-existing-app)). **Deploy…** is a wizard for Azure: Azure CLI installed and signed in (with the fix for the Windows broker problem), subscription, resource group and region, a summary, then `coworkee deploy azure --apply` with its output live; **Update** deploys a recorded deployment again ([Deploy](../getting-started/studio.md#deploy)).
- `coworkee deploy azure --apply`: the deployment record keeps the tool switches (`tools`), so an update deploys the same tools.
- GitHub deploy workflow: `coworkee deploy azure --github` writes `.github/workflows/deploy-azure.yml`, which deploys every push to the listed branches to Azure Container Apps, one GitHub environment and one resource group (`<prefix>-<branch>`) per branch, signed in with OIDC; the generated parameters of an environment stay in its secret `COWORKEE_DEPLOY_SECRETS`, a deleted branch can take its resource group along. The options `deployWorkflow`, `deployResourceGroupPrefix`, `deployLocation`, `deployBranches` and `deployTeardown` write it from `coworkee new`, a spec or `coworkee add`; Coworkee Studio edits the settings in the deploy card (*GitHub deploy workflow…*). A workflow changed by hand is overwritten only when asked to ([Deployment](../hosting/deployment.md#deploying-every-branch-with-github-actions)). The one-time setup in Azure and GitHub is yours.
- Seed contributors: `ISeedContributor` (`Coworkee.Application.Setup`) for data every database needs, in a module or the migrations project with `[RegisterAs(typeof(ISeedContributor))]`. The migrations run them on every run after the identity seed and the development users, by `Order`, for every tenant or once (`Target`), in development runs and/or deployments (`Environments`), each call in its own scope and transaction as the system with every permission; a failing one stops the run with exit code 1 unless it is not `Required`. A tenant set up in the browser or created later gets the per-tenant contributors of the modules from the api right away, after the commit. `RunSeedContributorAsync<T>` runs one in tests ([seed contributors](../fundamentals/persistence.md#seed-contributors)).
- `CoworkeeMigrationsOptions.SyncRolesInDeployments`: the roles of `DeploymentSeed` and their grants reach deployed databases on every run (added, never removed; users untouched). Off by default.
- CLI: `coworkee seed add <Name> [--module <Module>] [--host] [--development | --deployment]` and the MCP tool `add_seed` write a seed contributor ([CLI](../getting-started/cli.md#seed-contributors)).
- Security log: sign-ins (succeeded or failed with the reason), sign-outs, lockouts, changes of passwords, e-mail addresses, two-step verification and passkeys, *Log in as*, API keys (created, revoked, first use of a day) and roles and own permissions of a user, with organisation, user, actor, impersonator, client, IP address, browser, trace id and details. Always on, written by every host with the app database (table `cw.SecurityEvents`); credential and access changes are taken from the saves, so every code path counts. `ISecurityLog.WriteAsync(new SecurityLogEntry(...))` writes entries of your own (`SecurityActions.SessionEnded`, ...). Page *Administration > Monitoring > Security log* (`Audit.SecurityLog`), OData set `SecurityEvents`, a link on the user page ([security log](../modules/auditing.md#security-log)).
- Request log: every API request with user, impersonator, client or API key, method, path, route, dispatched request, status, duration, IP address, browser, trace id, exception, headers and JSON/form bodies (redacted: `Authorization`, cookies, API keys and every name with password, secret, token, apikey or credential, also in query strings and nested bodies; cut at `RequestLog.MaxBodyKb`, 32 KB). Captured without buffering, saved in batches by a background service from a bounded queue that drops (metric `coworkee.request_log.dropped`, meter `Coworkee.Auditing`) instead of slowing requests; about 0.1 ms per request in the tests. The setting `RequestLog.Requests` (Reading, Writing, both by default; nothing chosen turns it off) applies at once on every instance. Page *Administration > Monitoring > Request log* (`Audit.Requests`; bodies need `Audit.Requests.Bodies`), OData set `RequestLog` (without headers and bodies), `GET /api/v1/audit/requests/{id}`, *Open trace* into Grafana or the Aspire dashboard (`GET /api/v1/audit/trace-viewer`), `.SkipRequestLog()` for endpoints ([request log](../modules/auditing.md#request-log)).
- Retention targets `security-events` (365 days) and `request-log` (30 days); personal data sections `securityLog` and `requests`, erasing keeps the entries without the user.
- Settings: the type `MultiChoice` (several of the `choices`, stored comma separated, an empty value means none) in the Blazor settings and the AirWorks settings app.
- Active sessions: every sign-in at the auth server is a session with device, browser, IP address, app and last activity. **Administration › Monitoring › Sessions** lists them live with the number per user and ends one or all of a user, the user page shows the user's, and users end their other sessions on the account page (*Security › Sessions*). Ending one revokes exactly its tokens, refuses its sign-in and signs that browser out at once (`SessionRevoked` with `EndedSessionId`); permissions `Identity.Sessions.View` and `Identity.Sessions.Manage`, requests and endpoints under `/api/v1/identity/sessions` and `/users/{id}/sessions`, the OData set `UserSessions`, `ISessionsApi` in Blazor, page key `sessions`. Each end writes `UserSessionEnded` to the outbox for a security log ([sessions](../security/clients.md#sessions)).
- Session limit: the settings `Account.Sessions.MaxPerUser` (default 0, unlimited) and `Account.Sessions.LimitMode` (`EndOldest`, the default, or `Refuse`) and a limit per user (`User.MaxSessions`, `PUT /api/v1/identity/users/{id}/session-limit`). A sign-in beyond it ends the oldest sessions or is refused ([session limit](../security/clients.md#session-limit)).
- Security log and sessions: every ended session is a `SessionEnded` entry of the security log (the end reason, who ended it, the session id), and a sign-in the session limit refuses is a failed sign-in with the reason `SessionLimit` ([security log](../modules/auditing.md#security-log)).
- Roles page: the pencil of a row and of the role's page renames a role and changes its description; the API could, the page offered no way. *Move or copy users…* gives the users of a role (all, or the chosen ones) other roles and keeps or takes the role (`POST /api/v1/identity/roles/{id}/users/transfer`, `Identity.Users.Manage`, `ICoworkeeApi.TransferRoleUsersAsync`), with the account, grant and last-administrator rules of single changes; `GET /api/v1/identity/users?roleId=` lists the users of a role ([renaming roles and moving their users](../security/permissions.md#renaming-roles-and-moving-their-users)).
- `Coworkee:Identity:FixedRoleNames` (role name: what relies on it): roles code looks up by name are neither renamed nor deleted (`409 identity.role_name_fixed`, the message names the code). Files adds *Registration documents*, Coworkee.Workflows the roles its workflows name. Add the role names your code or data use; check seeds, Elsa *Notify* activities and stored names before renaming or deleting a role.
- Coworkee Studio: a splash right at start (the window shows in about a second instead of 2.5): the animated Coworkee mark, the version and what is loading; once the Studio is built behind it, the mark flies into the title bar. A click or `Esc` skips it, **Reduce motion** in the settings fades instead ([Install and start](../getting-started/studio.md#install-and-start)).

### Changed

- The migrations run drops the cached permissions, settings and features of running services at its end (with Redis on every instance).
- Template: the sample catalog (`DemoData`) is a seed contributor for local runs into a new database; deployments with deploy parameters no longer get sample data. Existing apps keep their `ISetupStep` registration and behave as before. `AfterSeed` stays; its documentation points to seed contributors.
- `CoworkeeAuditingModule` depends on `CoworkeeSettingsModule`. The template adds the meter `Coworkee.Auditing` to OpenTelemetry. Apps need a migration for the tables `cw.SecurityEvents` and `cw.RequestLog`.
- Identity: sessions are tracked in the new table `cw.UserSessions`, and `cw.Users` gets the column `MaxSessions`; apps need a migration. `RealtimeConnections.EndAsync` and `SessionRevokedPayload` take an ended session id (`EndedSessionId`), `IUserSessionListener` gets `SessionEndedAsync` (implemented by default). The auth server names every authorization it creates after its session (`coworkee_sid`), also outside "Log in as".
- `PUT /api/v1/identity/roles/{id}` answers `409 identity.role_system` for a system role instead of 404.
- The users list, the user page and the roles tab of a group show renamed and new roles at once.
- Client: a failed API call shows the message of the problem (`ApiException.Title`) in snackbars and edit dialogs instead of its code, translated like the app's texts (English without a translation). `Error.Conflict(code, template, arguments)` sends a message with variable parts translatable (`template`, `arguments` in the problem) ([server messages](../modules/localization.md#in-the-client)); the role messages ship in all languages.
- Client entities (SQLite): more than 500 changed rows at once (more than ten chunks of 50) come as one snapshot of the set instead of chunks by id, each of which cost the server a read of the visible keys; the table keeps searching the old copy until the file replaces it ([how the copy works](../ui/client-entities.md#how-the-copy-works)). The copies in memory are unchanged.
- Client entities: a refresh keeps the copy again (IndexedDB) and reloads its tables and facet counts only when a row was added, removed or a value changed. Rows the change feed reports again unchanged (within its `Overlap`) no longer write the whole SQLite file or rebuild the copy in memory; real changes appear as fast as before. A custom `IClientEntityStore<T>` returns from `ApplyAsync` whether it changed a row (`Task<bool>`).

### Fixed

- Client entities (SQLite): an update of rows the copy already had, or a delete the change feed reported again (its overlap), no longer reads every visible id on the server and in the browser; the copy compares ids only when its row count after the changes differs from the server's.
- Client entities: realtime nudges that arrived while a sync ran each waited for a sync of their own, so a copy whose sync took longer than the changes came synced back to back; they now bring at most one more sync.
- Client entities: after another group selection the switch of a table kept showing the disposed set as local, and a copy in SQLite kept its database connection open; a disposed set now reports that it searches on the server (the switch follows the set of the new selection) and closes its store.
- Client entities: the menu of the table's switch checked *Search in the browser* whenever the browser was chosen, also while the queries still went to the server (the first download, a restored copy before its first update, a set too large, a failed download, a paused sync); the check now sits where the queries go, and a copy on its way reads *Search in the browser (loading…)* ([the switch](../ui/client-entities.md#the-switch-in-the-table)).

## 0.0.1.68 (2026-11-08)

### Added

- App specs: an entity takes a `workflow` (states, transitions with their permission, approvals with deadline and reminder, notifications, time stamps, a mirrored state). The CLI writes the declaration for Coworkee.Workflows, registers it and adds the state column to the list, in new apps and with `coworkee add --spec` or `coworkee entity add` ([workflows in a spec](../getting-started/cli.md#workflows)); Coworkee Studio edits it on the *Entities* page.
- Starter specs: ERP (order to cash, purchase to pay, invoices), HR self-service (leave and expenses), repair shop and recruiting. The six others got their processes: deals with a discount approval, tickets with escalation, orders through shipping with a refund approval, events on sale and reservations with waitlist and check-in, a rights check for assets, requests with a reminder ([starter specs](../getting-started/gallery.md)).
- Coworkee Studio: *Recent* on the start page lists apps next to specs; an app opens in the wizard to extend it, and *My apps* has **Edit in the Studio**.

### Changed

- App specs: entity names that are namespaces of the app (`Application`, `Contracts`, `Infrastructure`, `Domain`, `Features`, `Persistence`, `Permissions`, `Endpoints`) are refused; the namespace hid the type and the app did not build.

### Fixed

- Template: a new app referenced the Microsoft packages in 10.0.13, which has a known vulnerability (NU1903) and is older than the Coworkee packages need (NU1605), so its restore failed; they are 10.0.14 now.

## 0.0.1.67 (2026-11-07)

### Changed

- Client entities: `AddCoworkeeClientEntitiesSqlite()` keeps only the row types in SQLite that the in-memory copy keeps as JSON (a list among their properties); row types of simple properties stay columns in memory, whose facets answer about ten times faster. `AddCoworkeeClientEntitiesSqlite(o => o.AllRowTypes = true)` puts every copy into SQLite ([which copies](../ui/client-entities.md#which-copies)).

### Fixed

- Client entities (SQLite): range facets over many distinct values brought every value into the browser (100,000 order dates: 1.3 s); they count in one statement now (about 60 ms). The values of a filter are parameters, so another search text or choice no longer compiles every statement again: a filtered count and page took 38 and 36 ms, now 7 and 5 ms.

## 0.0.1.65 (2026-11-07)

### Added

- Client entities: `Coworkee.Client.Blazor.ClientEntities.Sqlite` keeps the local copies in SQLite inside the browser (`AddCoworkeeClientEntitiesSqlite()`, EF Core; the package turns on `WasmBuildNative`, building the client needs the `wasm-tools` workload). The server sends the first copy as one SQLite file (`POST /api/v1/client-entities/{set}/snapshot`, through the same OData read as the pages), a reload opens the stored file instead of parsing rows, queries and facets are SQL. 23,177 shipments of an external database with tags: first copy 12-16 s instead of 59-80 s, reload about 1 s instead of 20-29 s with the page blocked, filtered pages 6-40 ms. A client built without native SQLite keeps its copies in memory ([SQLite in the browser](../ui/client-entities.md#sqlite-in-the-browser-optional)).
- OData: a list reads the keys of its visible rows first (`Coworkee:OData:KeyedRowLimit`, default 50,000; one read of the keys, the count of the visible rows remembered for two minutes per user and group selection), then its page, `$count`, groups, facets and the pages of a local copy among them with every filter still on. A costly row filter runs once, for the keys, and a condition no index serves no longer scans the whole table: 282 of 19,007 shipments filtered by their pickup date took 117 s for a page with its count, now about 2.5 s; a page of 1,000 rows for a local copy took 36 to 46 s, now about 2 s (19,000 shipments in about a minute instead of more than ten).
- Header: spacers (*Add spacer* on the header page, ids `spacer`, `spacer-2`, ... in `Header.Items`) push the items after them to the other end of their bar; without one a bar keeps its items where they were. Menus of the app bars open away from the bar's edge and from the end of the bar the item sits at (`HeaderMenuOrigins`, cascaded to every item; the library's menus and the group picker read it).
- Themes: saving a built-in theme changes it for the organisation in place instead of creating a copy; it keeps its name and id, the tile shows *changed* and offers *Reset to the built-in look* (`POST /api/v1/themes/{id}/reset`).
- Themes: every tile has the switch *Users can choose it*, built-in themes too (`PUT /api/v1/themes/{id}/published`).
- Themes: `NavMiniMode` (every link, or the first level with a group's links in a menu on click or hover), `NavMiniDividers` (lines between the groups of the narrow navigation) and `NavBesideAppBar` (the navigation the full height beside the app bar, its head with the app's name and menu button).
- Header: the app bar at the top, right, bottom or left (`Header.Position`) and an optional second app bar at another edge (`Header.SecondPosition`), each with its own overflow menu; the header page shows the layout as a small picture and gives every item one menu instead of five buttons.
- App themes (`ThemingOptions.Themes`) bring `Options`, `Layout`, `Typography` and `CustomCss` over those of their base theme.

### Changed

- Client entities: a copy asks the server for the facets of all its rows (a read of the whole set) at most every 10 minutes instead of after every change; the counts stay the local rows'. A set the server changes every minute (the shipments of an external database) no longer has its whole set read every minute.
- Client entities: the server's facets are kept with the copy; after a reload they count on the restored rows at once and are asked for again in the background.

### Fixed

- Client entities: a filter on a `TimeOnly` property with a time literal (`Start lt 12:00:00`) failed in the local copy and went to the server; it runs locally now.
- OData: the facets' read of the members by key dropped every query filter, also those of the navigations it read through (a label through a soft deleted or other target); it keeps them now.
- OData: facets of a bounded set read the keys of the matching rows first and their members by key. Read at once under a costly row filter (an organisation scope with an `EXISTS` over millions of rows), SQL Server tested the filter row by row: the facets of 11,772 shipments took more than five minutes and never reached the table or the local copy; now about 3 s (keys 0.7 s, members 2.7 s).
- Header: the floating assistant and the chat dock lay under a bar at the right or the bottom edge; they keep clear of side and bottom bars now, the full-size assistant fits between the bars. Side bars and the room the page leaves them mirror in a right-to-left layout.
- Client entities: rows with a collection among their properties (e.g. `Tags`) downloaded whole server rows; they select their own members now (a third of the data for the shipments of an external database), the collection still comes through `$expand`.
- Client entities: a facet load that finished at once kept the copy from ever asking for the facets again.
- Themes: a changed theme or default reached only the open pages of theme managers; every page of the organisation applies it at once now.
- Themes: a theme the user chose kept its old look after someone edited it (the logo in the navigation, colours) and stayed after it was deleted, also for the one who edited it; it changes at once now, a deleted one gives way to the organisation's theme. The theme menu, the theme cards of the user settings, the command palette and the assistant drop deleted themes and show new ones at once (`ThemeService.ThemesAsync`).
- Localization: edited translations, a new default language and a language the user saved elsewhere reached open apps only after a reload; they show live now, also when the language menu is hidden. Only a language picked on the device is kept in the browser (`coworkee.culture.chosen`); the switched-off note names the language instead of its code.

## 0.0.1.64 (2026-11-05)

### Changed

- MudExRichTextEditor 9.5.7 (built on MudBlazor.Extensions 9.12.2).

### Fixed

- Theme editor: the options of `CoworkeeTheme` and of the app's theme class sat in the panel of the palette without grid items, so their first row was cut off at the top. They are a group of their own (*Appearance*), three to a row; logo and custom CSS keep the whole width.

## 0.0.1.63 (2026-11-05)

### Added

- Own theme class per app: `AddCoworkeeTheme<TTheme, TEditMeta>()` in the client makes every theme a `TTheme : CoworkeeTheme`; its properties are fields of the theme editor and are saved and loaded with the theme. `CoworkeeThemeEditMeta<TTheme>` is the base of the app's editor configuration (override `ConfigureAsync`, call the base). New apps get an empty `MyAppTheme` in `Theming/` and `MyAppThemeEditMeta` in the new `ObjectEdit/` folder of the client, registered in `Program.cs`. Existing apps: see *Upgrading older apps* on the [Theming](../modules/theming.md) page.
- The published chip of an own theme on the Themes page publishes or unpublishes it at once.
- Dialog options in one place: `DialogOptionsContributor` gives every dialog of the library its `DialogOptionsEx` per `DialogPart` (side sheet, right sheet, small, full screen, progress, list item); an app overrides parts with `AddSingleton<DialogOptionsContributor, MyAppDialogOptions>()`, the defaults stay as they were. With `AdminEditable` administrators edit each part under *Administration > User interface > Dialog options* (setting `Dialogs.Options`, live). See [Dialogs](../ui/client.md#dialogs).

### Changed

- MudBlazor 9.12.0, MudBlazor.Extensions 9.12.2 and Nextended 10.1.51; `coworkee update` moves the pinned packages.

### Fixed

- `CoworkeeDataTable` with pages: when the grid's first load was cancelled by a newer one (restoring the layout or the URL), the pager went on counting but no page loaded any more; MudDataGrid finishes setting itself up only after its first load returns. A cancelled load now returns the rows shown and the newer one brings its rows, also in the pages of a group.
- "The app could not start" after an update: the browser kept resources of the older build (cache storage, service worker) that fail their integrity check, so reloading failed again while a private window worked. A failed start now drops them and reloads once per session, and the reload button does the same.
- Live updates after a start without the realtime hub: when the hub did not answer while the app started, components that subscribe once (the layout's settings, so the app bar, theme and table mode) never followed a change until the page was reloaded. The client now retries the start in the background and then subscribes every followed topic; `RealtimeClient.SubscribeAsync` always keeps the handler.

## 0.0.1.62 (2026-11-04)

### Added

- Live watches can be switched off and on at runtime: `GET /api/v1/realtime/watches`, `PUT /api/v1/realtime/watches/{entityType}` (permission `Realtime.Watches.Manage`) and the component `RealtimeWatchSwitch EntityType="…"` for a page above a watched list.
- Client entities: the sync can be paused and resumed from the table's status menu (`ClientEntitySet.PauseSync`/`ResumeSync`); a paused download goes on where it stopped.
- Facet cap per set: `AddODataEntity<T>(…, o => o.MaxFacetRows(20_000))`. Above it the facets are counted on the first rows by key instead of left out, marked `FacetGroupDto.SampleRows`/`TotalRows`, and the table says so. A local copy asks for the facets of all its rows (`X-Coworkee-Facets-All-Rows`, honoured within `FacetRowLimit`). The global `Coworkee:OData:MaxFacetRows` keeps leaving them out.
- The mail template editor opens every template visually: Scriban statements, styled buttons, tables and other markup the editor would rewrite become protected chips that are saved byte for byte, so the text around them stays editable. Only a whole document such as the layout still opens in Source.
- Managed header: administrators order every app bar item (library and apps), put each in the bar or the overflow menu, or hide it, under *Administration > User interface > Header* (setting `Header.Items`, live). `AppBarItem` gets `Id` and `Title`.
- Assistant display (`Ai.Display`): floating button bottom right or left, app bar button, navigation entry or off; `Ctrl+I` works in every mode, `Ai.Enabled` still switches the assistant on. The navigation entry opens the window over the current page.
- New navigation group *Administration > User interface* with Themes and Header.
- The assistant knows the UI: the window sends the pages the user can see (with the new `CoworkeeNavItem.Description`), the current page, themes, color mode, languages and right-to-left with every message, so "how do I…" gets real click paths.
- Client actions: the assistant opens pages and switches theme, color mode, right-to-left and language in the browser (`client_action` stream event); apps add their own with `IAssistantClientAction`.
- Country flags ship with the client (flag-icons, MIT, no CDN): `<CountryFlag Code="DE" />`, `<LanguageFlag Culture="de-AT" />`, `CountryCodes.Resolve`, `LanguageFlags.Region` and `CoworkeeClientOptions.LanguageRegions`.
- `[CountryCode]` and `[FacetDisplay("…")]` mark how a property's values show. Facets carry it as `display`, and facet options, chosen-facet chips and table cells render through `CoworkeeClientOptions.ValueRenderers`. "country" (flag and text) is built in; apps add their own, e.g. "port".
- The language menu shows flags with native and English names; the Languages page and the mail template language chips show flags. The theme menu shows color swatches and a light/system/dark switch; theme cards preview the app bar, surface and text of each theme.
- The header page arranges the app bar by drag and drop, within and between the areas bar, overflow menu and hidden; the buttons remain for the keyboard.
- Header items can be limited to users with any or all of a set of permissions (`Header.Items`: `permissions`, `match`), chosen in a sheet from the right; the app bar follows permission changes at once. The account menu stays visible to everyone.
- The switch of the active role is the header item `role` instead of a part of the account menu: administrators move it, put it in the overflow menu (`ActiveRoleMenu Nested`), hide it or limit it to permissions.
- New `PermissionPicker` component: grouped, searchable selection of permissions with removable chips and an optional any/all choice; `PermissionStore.HasAsync(permissions, match)` checks such a selection.
- Custom permissions: administrators of the system organisation create permissions of their own (`Custom.*`, display name, description, group) on *Administration > Identity > Custom permissions*, grant them through roles, groups or users like any other, and delete them after a preview of the roles, groups and users that lose them; deleting removes every grant. Endpoints under `/api/v1/identity/permissions/custom`, new `ICoworkeeApi` members, `IStoredPermissionDefinitions` for definitions added at runtime.
- Apps need a migration: new table `cw.CustomPermissions`. Without it the code permissions keep working and a warning is logged.

### Changed

- Tables query the rows before the facets: a local copy that answers at once no longer keeps the last page on the screen while it counts.
- `CoworkeeDataTable`: with pages and grouped, the rows scroll inside the table (`FillHeight`, default on, at most `Height`, default `EndlessHeight`): column headers and the group zone stay on top, the horizontal scrollbar and the pager or total stay in view, another page starts at its first row; below 960 px the page scrolls as before.
- `CoworkeeDataTable` renders its rows less often: facets arriving after the rows, switching a facet's view and the total of a new endless query no longer render the rows again.
- `IAssistantApi.SendAsync`/`ConfirmAsync` take an `AiUiContext? ui` parameter: apps that implement the interface themselves add it.
- ASP.NET Core, EF Core and Microsoft.Extensions packages 10.0.14 (security fix of `Microsoft.AspNetCore.Components.WebAssembly.Server` 10.0.13). Apps: raise their 10.0.13 references too.

### Fixed

- A group opened again after the filter changed showed rows of the filter before.
- `CoworkeeDataTable`: the pager of an opened group sits left; the table's own pager stays right.
- Choosing a theme no longer shows the organisation's theme for a moment: `ThemeService.LoadAsync` reads the current theme and the user's choice first and applies once.

## 0.0.1.61 (2026-11-03)

### Added

- `AddRealtimeWatch<T>(permission, watch => watch.CreatedAt(…).ChangedAt(…))` sends changes of rows another system writes (an external database) like changes made in the app: while someone follows `type:X` or `entity:X:{id}`, the set is read by its dates every interval (30 s) and every newer row goes out as `EntityChanged`. Tables, detail pages and client entity copies follow it; following needs the given permission. See [Realtime](../modules/realtime.md#entity-changes).
- Cached queries: `ICachedQuery.CacheRefreshAfter` answers an older entry at once and loads it again in the background (stale while revalidate), `CacheByGroups` keeps an entry per selection of active groups. The new settings group *Cache* (`CacheSettings`) holds the defaults of queries without own times: duration, refresh after and a switch for background refreshing (`ICacheDefaults`).

## 0.0.1.60 (2026-11-03)

### Added

- Saved settings reach every open page at once: a `SettingValue` change is sent on `SettingTopics.Global` (`global:settings`), `SettingTopics.Tenant` (`tenant:settings`) or the user's topic, and `CoworkeeLayout` (`SettingsLiveUpdates`) reloads the client settings; `ThemeService.Changed` follows. The assistant button and the palette's *Ask the assistant* appear and go as an administrator switches the assistant on or off, or `Ai.Chat` is granted or taken, without a reload.
- Grouped data tables: a group shows *loading* until its first rows arrive; its rows stay kept when it closes, and opened again (or after a reload of the table) it shows them at once and loads them again in the background.

### Fixed

- The assistant failed with *The AI provider could not answer* when a request had a property named like a JSON schema keyword (`Properties`, `Items`): its input schema got `"type": {}`, which Anthropic refuses (*input_schema: JSON schema is invalid*). Only subschemas are opened now.

## 0.0.1.59 (2026-11-03)

### Added

- `IODataClient.GroupAsync<T>(entitySet, filter, by)`: the groups of a filtered set with their counts (`$apply=groupby` on the server, counted in the browser for client entities). The default implementation throws `NotSupportedException`.
- `LocalQueryNotSupportedException`: a client entity copy cannot answer a query; `ClientEntitySet<T>.MeasureAsync` throws it for the browser side.

### Breaking changes

- Grouped data tables list every group of the whole result with its count, closed, and load a group's rows when it opens (pager per group, or scrolling inside it in endless mode), instead of grouping the loaded page. Own decorators of `IODataClient` forward `GroupAsync` to the client they wrap, otherwise their tables group the loaded page as before. See [groups of the whole result](../ui/data-table.md#columns-grouping-and-views).
- `DataTablePages<T>.GetAsync` takes the load with a cancellation token and a token of its own: a chunk goes on loading when its caller stops waiting, and only a new query ends it.

### Fixed

- Endless tables requested the same chunk again and again while scrolling (each scroll step cancelled the chunk before and nothing was kept): over 1,000 requests for a few seconds of scrolling, and rows flickering *Loading*. A chunk now loads once.
- An endless table restored grouped (saved view, link) started scrolling, loaded rows and never switched to the grouped layout.
- *Compare and choose the faster* of a client entity failed with *Comparing failed: … has no property …* for a query the copy cannot answer; it now says so and searches on the server.
- Apps referencing Coworkee as projects (`CoworkeeReferenceMode=Project`) import the build targets of the packages (`Coworkee.Client.Blazor`: all ICU data, without which the Blazor client stopped at start in a non-English browser; `Coworkee.CodeGen`). Template: `Directory.Build.targets`; existing apps add the two `Import` lines.

## 0.0.1.58 (2026-11-02)

### Added

- Nextended's `[RegisterAs]` registers services without `services.Add...`: `AddCoworkeeModules` (and `AddCoworkee`) registers the marked classes of every module assembly after `ConfigureServices`; `services.AddRegisterAsServices(assemblies)` for other assemblies. Registrations that are there already are not added twice. `Coworkee.Core` references `Nextended.Core` now. See [registering with an attribute](../fundamentals/modules.md#registering-with-an-attribute).
- `[Get]`, `[Post]`, `[Put]`, `[Patch]`, `[Delete]` and `[Endpoint]` (`Coworkee.Application.Messaging`) on a request map it as an endpoint that dispatches it; `UseCoworkee` maps the requests of all module assemblies (`MapCoworkeeRequests`). See [routes on the request](../web/http-api.md#routes-on-the-request).
- MVC controllers of module assemblies are found and mapped: `AddCoworkee` adds the controllers with the module assemblies as application parts, `UseCoworkee` maps them.

## 0.0.1.57 (2026-11-01)

### Added

- `Coworkee:Bff:Pwa:Icons` (`BffPwaOptions.Icons`): several icons of the web manifest with sizes, type and purpose (e.g. 192 and 512 pixel PNGs), listed instead of the single `Icon` while the theme has no logo. See [phones and PWA](../ui/phones-and-pwa.md).
- `IClientEntityChangeLog.Touch<T>(ids)` (L86): reports rows to the client entity copies when no `ChangedAt`/`ModifiedAt` column moved (a tag put on through a link table); stored in the new table `cw.ClientEntityTouches` with the command and read by the changes feed for the rows the reader sees. The library's tags, ratings, comments and reactions report entities registered typed (`Tags<T>(...)`) themselves. A copy last refreshed more than `Coworkee:ClientEntities:ChangeLogLifetime` (30 days) ago downloads again. Add a migration. See [changes no date sees](../ui/client-entities.md#changes-no-date-sees).

### Breaking changes

- Apps need a migration: new table `cw.ClientEntityTouches`, new column `cw.OutgoingMails.SendingSince` (nullable) with an index on `Status`.
- Registered `IAttachmentScanner`s also check uploads to the files (`EntityType` `StoredFile`); a scanner that reads `EntityType` as a record type handles it.
- A client entity copy last refreshed more than `Coworkee:ClientEntities:ChangeLogLifetime` (30 days) ago downloads again.

### Fixed

- MudBlazor tab badges cut off counts longer than one digit. `CoworkeeLayout` now places them inline after the tab text in every app; apps with an own rule for it (`.mud-tab .mud-tab-badge`) may drop it.
- Template: the permissions `Catalog.Brands.Export`, `Catalog.Products.Export` and `Documents.Export` were defined but checked nowhere (exports need the set's view permission); they are gone from new apps and from the roles a spec may name. Existing apps may delete them. The home page and `AppDescription` read *Modular business app for Blazor, built on Coworkee.*
- Texts: `Reports.Share` reads *Share reports with roles, groups or the organisation*, the social permission group *Comments, tags, ratings and reactions*; the settings *Daily e-mail with unread notifications*, the head script fields and the group *Accounts* are translated in every shipped language.
- Blazor exports of `CoworkeeDataTable` sent neither the column titles nor `ExportFileName` to the server, and `ExportQueries.Of` joined the columns without escaping. The export now asks with the titles as headers and `fileName=`; `ExportQueries.Of(format, query, columns, fileName)` takes `(Field, Header)` pairs and escapes them with `ExportColumns.Format`.
- The settings form showed settings with their own permission (the head script) to everyone with `Settings.Manage`; saving them answered 403. The definitions leave such a setting out for whoever lacks its permission.
- A mail stayed in `Sending` forever when the sender stopped between the provider and saving the result. The recurring job `coworkee-mail-stuck-sending` now fails such mails after `Coworkee:Mail:SendingTimeout` (30 minutes) with *Delivery unknown*, never sending them twice; `Coworkee:Mail:RetryStuckSending` queues them again instead (a mail may then arrive twice). New column `cw.OutgoingMails.SendingSince` and an index on `Status`: add a migration. See [Delivery and the mail log](../modules/mailing.md#delivery-and-the-mail-log).
- Uploads to the files (Files page, `POST /api/v1/files`) were never virus-scanned. The registered `IAttachmentScanner`s check them now before they are stored (`FileUploads.EntityType`, the folder as `EntityId`); a refused file answers 400. An app whose scanner reads `EntityType` or `Slot` as a record type handles `FileUploads.EntityType`.
- A `CacheScope.Global` entry was tagged with the organisation of the caller who loaded it: a command in another organisation never invalidated it. Global entries carry a global tag now, which every `IInvalidatesCache` command clears; entries of the other scopes stay per organisation.

## 0.0.1.56 (2026-10-31)

### Security

- Erasing a user (`DELETE /api/v1/identity/users/{id}`, *delete my account*) left personal data behind, and the personal data export missed tables. Now every module contributes, and the library ends each erase with `PersonalDataReferences`; see [the rules of an erase](../security/privacy.md#the-rules-of-an-erase):
    - His id leaves `CreatedBy`, `ModifiedBy` and `DeletedBy` of every table (the app's too), the audit trail (`ActorId`, `ImpersonatorId`, his id and address inside recorded values), the snapshots and the outbox; `PersonalDataSubject.ErasedUserId` (the empty GUID) takes its place. The values recorded for the records erased with him (his user, rows keyed by his id, records he created that no longer exist, e.g. deleted comments) become `***`; the trail itself stays.
    - Reporting: favourites, subscriptions (the subscription job kept mailing an erased user), dashboard choices and private reports are exported and erased; shared reports stay, owned by the placeholder.
    - Import and export: jobs (with their files) and scheduled exports are exported and erased, a running export whose job is gone stops, his address leaves the recipients of the other schedules of his organisation.
    - Webhook endpoints he owned are switched off (deliveries ran as him). Workflow decisions and history keep the placeholder without his comments; pending approvals waiting only for him are overdue at once (timeout state or escalation), already escalated ones are cancelled.
    - His access tokens (file and download links) are deleted and his cached session stamp is dropped on every instance (his tokens worked up to a minute longer). Keys of others he revoked and clean-ups he started keep the placeholder, group chats he created stay with the placeholder as creator, his registration documents are deleted with their content.
    - Notifications, follows and preferences of his id are erased in every organisation, mails only in his organisation (another user of another organisation with the same address lost his mail log).
    - The export adds `profile.claims`, `permissionGrants`, `resourcePermissions` and `selectedGroups`, the chat's `memberships`, `reactions` and `attachments`, `activity` entries made while signed in as someone else, and the sections `reports`, `dataTransfers`, `webhooks` and `workflows`.

### Added

- `PersonalDataSubject.ErasedUserId`: the placeholder own contributors write where an erased user's id stood. `tests/Coworkee.ArchitectureTests/PersonalDataCoverageTests` fails for a column of the library that names a user without a contributor.

### Breaking changes

- The `chat` section of the personal data export is an object (`messages`, `memberships`, `reactions`, `attachments`) instead of the list of messages.
- An erase writes `PersonalDataSubject.ErasedUserId` into `CreatedBy`, `ModifiedBy` and `DeletedBy` of the app's tables too; code that looks the creator up finds no user for it.

### Fixed

- The file system blob storage failed to delete a key whose directory did not exist, the S3 storage one whose bucket did not exist yet; both ignore it now like any other missing blob (erasing a user whose chat file was already gone answered 500).

## 0.0.1.55 (2026-10-31)

### Added

- Group-scoped administration: with `Coworkee:Identity:GroupScopedAdministration` (off by default) administrators without `Identity.Groups.ScopeAll` who are no administrators of the organisation reach only their groups, the sub-groups and their members. Everything else answers 404 and is absent from lists, counts, lookups, the OData sets `Users`, `Groups`, `ApiKeys`, exports, search and AI tools; users who also belong to a group outside the reach are changed only by someone reaching all their groups (`403 identity.user_other_groups`), members added must belong to no group outside the reach, and top-level groups, the default group and roles need the whole organisation (`403 identity.all_groups_required`). The default group counts for nobody. `AdminReach` (`Coworkee.Identity.Users`) applies the rules in own requests; `AccountGuard.CheckUserAsync` includes them. See [group-scoped administration](../security/permissions.md#group-scoped-administration).
- `CreateUserRequest.GroupIds`: the groups a new user joins (needs `Identity.Groups.ManageMembers`); the *New user* dialog offers them to who manages members. A group-scoped administrator names at least one of his groups.

### Breaking changes

- `CreateUserRequest` has a new last parameter `GroupIds`: source that calls the constructor compiles unchanged, assemblies compiled against the old one are rebuilt.

## 0.0.1.54 (2026-10-31)

### Security

- User managers could take over stronger accounts: setting the password, the e-mail address (also as confirmed), resetting two-step verification or passkeys, removing external logins, changing the avatar or groups of another user checked only the organisation. Now every request that changes or controls another user's account (also update, unlock, roles, own grants, language, invitation and password reset mails, revoking his API keys, group memberships) is refused while the user holds a permission the caller lacks (`403 identity.user_more_permissions`), and only administrators act on administrators (`403 identity.admin_role_restricted`). See [other accounts](../security/permissions.md#other-accounts-and-handing-out-permissions).
- Permissions could be handed out further than the caller held them: grants to roles, users and groups, user and group roles, new users with roles, group memberships, deleting roles and groups and resource grants now need every permission involved (`403 identity.grant_restricted`); the administrator role needs an administrator. Default roles and the default group stay assignable.
- Service clients: changing, rotating the secret of or deleting a client now needs every permission it has (`403 auth.client_rights_restricted`), so a client manager cannot take over a stronger client.
- Extended attributes now check that the caller sees the row through the entity's OData set (its permission and row filters): `GET`/`PUT /api/v1/attributes/{type}/{id}` on a hidden row answers 404.
- Erasing a user removes his notification preferences, followed records and pending notification mails; the personal data export lists them and the digest state.

### Added

- Client entities: `ClientEntitySettings.Expand` and `[ClientEntity(Expand = "...")]` name the navigation properties a copy carries, whatever query reaches the set first; `ClientEntitySettings.ParallelPages` (default 1) sets how many download pages load side by side. Name the expand of a set whose list uses `$expand` while other pages (a dashboard, a map) query it too; without it the first query of a visit decided, and the copy was downloaded again whenever another page came first.
- `IClientEntityStorage.DeleteAsync(prefix)` (default: removes nothing) and `IClientDataCache.ScopeChangedAsync()` (default: `ClearAsync()`). An own `IClientEntityStorage` should implement `DeleteAsync`, so the pages of finished downloads and the copies of old group selections leave the browser storage.
- The change feed of client entities takes a `skip` and then answers many changed ids in pages (`more`); its answers carry the caller's partition, the manifest an `owner` (user, tenant, client).

### Breaking changes

- Client entities download by the last id (`$filter=Id gt …&$orderby=Id&$top=…`) one page after the other instead of two pages at a time with a growing `$skip`, which made the database read all earlier rows again for every page (minutes per page on large tables with a row filter), so downloads timed out and started over. They keep their state between visits: every round of the download is kept in IndexedDB, so a reload or a failed request goes on where it stopped; a complete copy only takes changes afterwards, also after more than `BatchSize × 10` changes, which no longer start the download from zero. A restored copy answers once its first update arrived (rows deleted or no longer visible meanwhile are gone by then); the table asks the server until then.
- A new group selection keeps the copies of the last three selections in the browser storage instead of dropping every copy; switching back takes only the changes. A copy of another user or tenant leaves the device before anything is read, also without a sign-out; a copy the server answers for another partition (selection changed in another tab) is dropped at once. After the update, the stored copies of older versions are downloaded once more.
- Queries with `$select` or `$search` start no copy of a client entity set.

### Changed

- Signing out or locking an administrator as a non-administrator answers `identity.admin_role_restricted` instead of `identity.admin_session_restricted`.
- `ExtendedAttributeRegistration` built by `AddExtendedAttributes<T>` checks visibility through `ODataEntityAccess.VisibleIdsAsync<T>`; the package references `Coworkee.OData`. Setting extended attributes leaves the save to the pipeline.

### Fixed

- A copy saved while its columns were still being indexed could be written inconsistently and failed to restore, so the next visit downloaded it again. No action needed.

## 0.0.1.53 (2026-10-31)

### Added

- The head script: `AddCoworkeeHeadScript(perOrganisation)` turns on the settings `HeadScript.Enabled` and `HeadScript.Value` (HTML with script tags, e.g. a tag manager), the permission `Settings.HeadScript`, the anonymous `GET /api/v1/settings/head-script` and `PUT /api/v1/settings/head-script`; the Blazor layout adds the script to the page. Off unless the app calls it. See [Settings](../modules/settings.md#head-script).
- `SettingDefinition.Permission` (`Add(..., permission: ...)`): a setting changes only with that permission on top of the scope's own rule, also through `PUT /api/v1/settings/{scope}`.

### Fixed

- Two modules adding permissions to the same group listed that group twice in the permission tree. No action needed.

## 0.0.1.52 (2026-10-31)

### Added

- `ODataEntityOptions<T>.MaxNodeCount(int)`: a node limit of one set instead of `Coworkee:OData:MaxNodeCount` (`AddODataEntity<T>(set, permission, o => o.MaxNodeCount(1000))`), for clients that send long filters to that set only. It applies to the set's routes, `IODataQueries`, exports, facet filters, row filters of code and `query_data`; `ODataLimits.Settings(services, entityType)` reads it. No action needed. See [OData](../web/odata.md).

### Fixed

- A mailed export (`POST /api/v1/data/{set}/export/mail`, `DataExports.MailAsync`) and a streamed export whose client left wrote the file but never sent the mail: the export job did not save the mail the mailing module queued. No action needed.

## 0.0.1.50 (2026-10-31)

### Added

- `IODataQueries.QueryAsync<T>(route, entitySet, query, facets, facetContext, ct)` takes a table's facet choice (`FacetContextDto`), so an endpoint that answers a `CoworkeeDataTable` through a `DataSource` counts each facet group without its own choice, as the OData route does. The overload without it stays. See [OData](../web/odata.md).
- Column headers in exports: `columns=Field:Header` heads a CSV or Excel column (`columns=Number:Shipment no.,Total`); a backslash escapes a comma or colon in a header, and `ExportColumns.Format`/`Parse` (`Coworkee.Contracts.Data`) write and read the value. `columns=Field` works as before, JSON keys stay the field names, and mailed and scheduled exports keep the headers with their query. See [import and export](../web/import-export.md#export).
- `route=<prefix>` in an export query (`GET .../export`, the stream, `MailExportRequest.Query`, `SaveExportScheduleRequest.Query`) reads `$filter`, `$orderby` and `columns` in the names of that OData route (`AddCoworkeeODataRoute`), e.g. `route=rt/odata&$filter=creationTime gt 2026-01-01T00:00:00Z`; without it the names of `/odata`. The set's permission, hidden and protected properties, row filters and groups apply as on the route; an unknown route answers `400`.
- `fileName=<name>` in an export query names the file of the export and of the stream (job, ready line, download), as `MailExportRequest.FileName` does for mailed exports; the extension of the format is added.

### Changed

- A streamed export with more rows than `BackgroundExportRows` no longer ends with `queued`: the stream follows its export job with `reading` and `writing` lines (the job saves its progress every second) and ends with `ready` and the one-time link, or with `failed` or `cancelled`. When the client leaves meanwhile, the file is mailed to the export's owner once it is written. **Action:** a migration for the new column `cw.DataTransferJobs.MailOwner` (`coworkee migrations add <Name>`). A client that took `queued` as the last line reads on to `ready`.

## 0.0.1.49 (2026-10-30)

### Added

- Reports can be shared with groups (`ReportVisibility.Groups`, `SaveReportRequest.GroupIds`, `ReportDto.GroupIds`): the members of those groups and of the groups above them see the report, through the user's active groups, so a group selection narrows the report list. The owner shares only with own groups and those below them (`GET /api/v1/reports/groups`, `Reports.Share`); the report settings offer the groups. **Action:** a migration for the new column `cw.Reports.GroupIds` (`coworkee migrations add <Name>`). A client that saves a report it read passes `GroupIds` along, or a report shared with groups is refused (no groups chosen). See [reporting](../modules/reporting.md#sharing-and-permissions).
- `ReportWidget.AppData`: JSON an app or a second client keeps with a widget; reports neither read nor change it (at most 20,000 characters per widget).

## 0.0.1.48 (2026-10-30)

### Changed

- A facet request counts the filtered set once before its facets (with `FacetRowLimit` or `MaxFacetRows` on), and the in-memory read has no `TOP` any more: a `TOP` of more rows than match let SQL Server plan for rows found early and scan the whole table (28 s instead of 4 s for 12,000 of 1.2 million rows). `MaxFacetRows` checks with that count. No action needed.

## 0.0.1.47 (2026-10-30)

### Added

- `Coworkee:OData:MaxFacetRows` (`CoworkeeODataOptions.MaxFacetRows`, default 0 = off; below 0 stops the start): a filtered set of more rows than this gets no facets, checked with one count that stops after that many rows. For lists that may reach the whole database, where every facet group would read all of it. See [OData](../web/odata.md#how-facets-are-counted).

## 0.0.1.46 (2026-10-30)

### Added

- `Coworkee:OData:FacetRowLimit` (`CoworkeeODataOptions.FacetRowLimit`, default 50,000; 0 turns it off, below 0 stops the start): facets of a filtered set of at most that many rows come from one read of the members they need and are counted in memory (list groups of the row's own properties, ranges, computed options) instead of one query per group. Groups through a navigation, `Guid`, date and decimal list values, `double`/`float` ranges, chosen groups and larger sets stay database queries, all list groups in one. See [OData](../web/odata.md#how-facets-are-counted).

### Changed

- `CoworkeeDataTable` loads its facets in a request of their own (`$top=0`, no `$count`, no `$expand`): the rows no longer wait for them, and another page or sort no longer recomputes them; a filter, search, facet or group change and `ReloadAsync()` ask again. Its row requests carry no `Facets` and no facet context any more: an `IODataClient` or `ITableDataSource` that answered facets with the rows gets them in the separate `Top = 0` query. See [data tables](../ui/data-table.md#facets).
- The server no longer counts Nextended's date presets (`FacetRangeDefinition.Presets`), which never reached the response, and counts no facet group the user does not get (denied or refused).

### Fixed

- A date range facet on a `DateTime` property (`FacetType.DateRange`) failed every facet request of its set with `500`.

## 0.0.1.45 (2026-10-30)

### Added

- `Coworkee:OData:MaxNodeCount`, `MaxAnyAllExpressionDepth`, `MaxExpansionDepth` and `MaxOrderByNodeCount` (`CoworkeeODataOptions`, defaults OData's 100, 1, 2 and 5): OData's query limits on the entity sets of every route, in `IODataQueries`, exports, `query_data`, facet filters, row filters of code (`ODataEntityAccess.FilteredAsync`) and reports (computed sources included; `ODataLimits.Check(options, services)` for own code), e.g. for a search that ORs `contains` over many fields; a value below 1 (below 0 for `MaxExpansionDepth`) stops the start. See [OData](../web/odata.md).
- `HybridCache.GetOrCreateInScopeAsync(services, actor, key, (services, ct) => ...)` (`SharedCacheLoad`): a cache load that reads scoped services, in a service scope of its own as `actor`; `CurrentUserScope.Capture(user)` keeps a user beyond his request. See [messaging](../fundamentals/messaging.md#caching).

### Changed

- The handler of an `ICachedQuery` runs in a service scope of its own, as the calling user, with the cache's cancellation token (canceled only when every waiting request is): scoped state the request set before the query is not visible to it. Inside an open transaction of the app's DbContext (`IUnitOfWork.InTransaction`, new, default `false`) cached queries and the shared loads of permissions, settings, features and texts skip the cache: they read through the caller's context and transaction, so a grant written earlier in the transaction counts, and nothing of it is cached. See [messaging](../fundamentals/messaging.md#caching).
- Cached queries keep an entry per culture (`CurrentCulture` and `CurrentUICulture`), so the first caller's language no longer answers everyone, and with `CacheScope.Tenant` signed-in users without a tenant no longer share the entries of anonymous callers. Invalidation by tag reaches both as before. See [messaging](../fundamentals/messaging.md#caching).

### Fixed

- Requests waiting on the same cold cache load (a user's or a client's permissions, settings, features, texts, the auth server's branding and clients, cached queries) failed with `500` ("Connection is not open", a disposed context, a canceled task) when the request that started the load ended first, e.g. a browser aborting it on navigation. Every shared load runs in a scope of its own now.
- A failed cached query reached the other requests waiting on it as a success with an empty value; they get the failure now.
- `SelectGroups` (`PUT /api/v1/identity/groups/mine/selection`) twice at once for one user: the same selection failed with `500` on the primary key, different ones could be stored mixed or fail with `500`. They run one after the other now: both succeed, the later one stays.
- A cached query whose load outlived the request that started it computed with the user's full rights instead of the API key's scopes, and `CacheScope.User` entries were shared by a user's session, his API keys and a "Log in as" session. `HttpCurrentUser` takes the key and its scopes from the captured caller once the request is gone (a key's limits are never dropped), a user's entry is kept per key or session and per impersonator, and the group selection applies to a captured session (`ICurrentUser.IsInteractive`, new, default `false`).

## 0.0.1.44 (2026-10-29)

### Added

- Session revocation passes `IRealtimePublisher`: every instance publishes `SessionRevoked` on `user:{id}` with the `SessionRevokedPayload` (reason, `KeptSessionId`) once per session change, so a decorator can end the connections of an app's own hub. `RealtimePublisher` sends that type to no group; `RealtimeHub` clients get exactly what they got before. Decorators that forward every message see the new type. See [clients](../security/clients.md#signing-out-everywhere-and-locking).
- `CoworkeeApp.SpaClientUrl(resource)`: the public address of a single-page app added with `AddSpaClient` (its endpoint while running, the parameter `{name}-{resource}-url` in a deployment), e.g. for the app's own `APP_URL`; a resource without `AddSpaClient` throws. See [Aspire](../hosting/aspire.md#single-page-apps).

### Changed

- OData: the service document (`/odata`) and `$metadata` need a sign-in on every route (`/odata` and every `AddCoworkeeODataRoute`), anonymous requests get `401`; they listed every set and property name of the model to anyone. Both are served on every host now (before only where MVC's part discovery found OData's assembly). `Coworkee:OData:AnonymousMetadata` (`CoworkeeODataOptions.AnonymousMetadata`, default `false`) opens them again. Clients that read `$metadata` anonymously send a token or set the option. See [OData](../web/odata.md).
- The log and trace redaction of `AddCoworkee` and `AddCoworkeeBff` (`SecretPaths`) masks secrets in query strings too: `access_token` (SignalR WebSockets), `id_token`, `id_token_hint`, `refresh_token`, `token`, `code`, `code_verifier`, `client_secret`, `client_assertion` and `password` show `***` in the request lines of `Microsoft.AspNetCore.Hosting.Diagnostics`, HttpClient and YARP logs and the url tags of activities. See [files](../modules/files.md#temporary-links).
- Machine translation of missing texts starts from a key's English text when the key is none (imported texts keyed `{Resource}::{key}` with an `en` resource), not from the key itself. See [localization](../modules/localization.md).

## 0.0.1.43 (2026-10-29)

### Added

- OData routes with other names: `services.AddCoworkeeODataRoute("rt/odata", route => route.CamelCase().Alias<IAuditable>(e => e.CreatedAt, "creationTime"))` maps a second route over the same sets with its own model (lower camel case names, aliases per type, base class or interface; `FacetsOnWildcardPrefer(false)` builds facets for `"cn.facets"` only). Every check of `/odata` runs on it the same way: set permissions, row filters, `Hide`/`HideUnless`, computed properties, the navigation scope, the query checks, `$search` and facets, whose fields, value paths and option filters come in the route's names. `ODataRoutes` lists the routes; `ODataRouteProfile.AliasOf(type, property)` gives the alias for own JSON. See [OData](../web/odata.md#routes-with-other-names).
- `IODataQueries.QueryAsync<T>(route, entitySet, query, facets)` runs an OData list query of a route in process for the current user, through the steps of the HTTP route: typed rows (members the route would not write at their default) or shaped rows by the route's names, the count and the facets; refusals come back as `Forbidden`, `Validation` or `Unauthorized` errors. See [OData](../web/odata.md#queries-in-code).
- `Coworkee:OData:ModelFromEntityFramework` (`CoworkeeODataOptions.ModelFromEntityFramework`, default `false`): keys and properties of the OData model come from the EF model of each set's DbContext, external ones included. Types the sets reach are keyed by their EF primary key (a `{Type}Id` property next to an inherited `Id` no longer turns the type into a complex type), and properties EF maps without a public setter are in the model of registered sets, each logged at startup. See [OData](../web/odata.md#the-model-from-ef).
- Single-page apps in the app host: `app.AddSpaClient(clientId, resource, endpointName, scopes, apiScopeAliases, allowImpersonation, redirectPath)` registers a public client with PKCE at the resource's address (a parameter `{name}-{resource}-url` in a deployment), API scope aliases with the api's audience and the resource's origin in the CORS policy. See [Aspire](../hosting/aspire.md#single-page-apps).
- CORS: `UseCoworkee` applies a policy of the exact origins in `Coworkee:Cors:Origins` (`CoworkeeCorsOptions`) on the auth server and the APIs, without credentials; endpoints opt into credentials with `.RequireCors(CoworkeeCors.WithCredentials)`, the realtime hub does. Without origins nothing cross-origin is allowed, as before; `*` stops the start. See [clients](../security/clients.md#cross-origin-calls-cors).
- `PUT /api/v1/identity/me/password` (`ChangeMyPassword`, `ChangePasswordRequest`): the own new password with the current one, password rules and history, refused while impersonating and with API keys, rate limited like the sign-in; the other sessions end, the calling one keeps its tokens. See [clients](../security/clients.md#changing-the-own-password).
- The auth server announces the end of an impersonation (stop, expiry, revocation, sign-out) through the outbox (`ImpersonationEnded`); the api sends `RealtimeEventTypes.ImpersonationEnded` (`ImpersonationEndedPayload`) on the impersonating sign-in's topic `session:{sid}` (`RealtimeTopics.Session`), which only connections with that `sid` in their token may follow; `SessionGuard` signs the impersonated Blazor session in again. The ID token carries `sid` now, `BffUserDto.SessionId` passes it to the client. See [identity](../features/identity.md#log-in-as-another-user).
- `IPermissionChecker.UsersGrantedAsync` and `GET /api/v1/identity/users/granted` (`GetUsersGrantedQuery`, `Identity.Users.View` and `Identity.Roles.View`): users of the organisation holding a permission through roles, own and group grants, optionally within a group subtree, paged. See [permissions](../security/permissions.md#who-holds-a-permission).
- `Coworkee.Testing`: the test authentication takes further claims after the third part of its header (`Test {user};{tenant};;sid=abc`).

### Changed

- OData `$search` on a set with a global search (`AddGlobalSearch<T>(s => s.Fields(...))`) looks in those fields only, not in every string property; an `ISearchable` entity keeps its own fields. List a field there when the table's search box should find it. See [global search](../web/global-search.md).
- The AI tool catalog takes requests with several `[RequiresPermission]` attributes (the tool needs all of them); before, such a request broke the assistant and MCP with an `AmbiguousMatchException`.
- `SessionRevokedPayload` has `KeptSessionId`: after a password change it names the session that goes on, `SessionGuard` of that session ignores the message; single-page apps ignore a `SessionRevoked` carrying the `sid` of their own token.
- The BFF removes `Access-Control-*` headers from its answers, so CORS headers the API sets for single-page apps never apply to the cookie session forwarded through the web host.
- PKCE takes only `S256` challenges: the auth server accepted `plain` (and a challenge without method) before; clients that send `plain` get `invalid_request`.
- A wrong current password of `POST /api/v1/identity/me/email` counts towards the lockout again (the failed attempt was not saved).
- `IPermissionChecker` has the new member `UsersGrantedAsync` with a default (an empty page). New endpoints: regenerate OpenAPI snapshots and SDKs.

## 0.0.1.42 (2026-10-28)

- Notifications: a type can name a mail template (`mailTemplate`, `NotificationType.MailTemplate`) that renders the new `NotificationMessage.MailModel` next to `user` and `notification`; the model is stored as JSON with the waiting mail, so delayed and debounced mails render the latest one. `resolveEmailDelay` (`NotificationType.ResolveEmailDelay`) takes the mail delay from the sender's tenant (a feature, a setting) when a notification is published; `emailDelay` stays the default. `NotificationMailModel.Sample(model)` is the sample for the preview and test mail of such a template. Mail models may be dictionaries or JSON objects. A model with a reserved top-level name (`user`, `notification`, layout variables, Scriban builtins) or larger than 32 KB is refused with an `ArgumentException`; a template that fails to render falls back to the generic mail, and a failing delay resolver to `emailDelay`, without failing the command. Types without a template, and mails without a model, mail as before. Apps need a migration. See [realtime](../modules/realtime.md#mail-templates-per-type-and-delay-per-tenant).
### Added

- Data tables export through the progress stream: the export menu of `CoworkeeDataTable` opens a dialog with the phase, rows and percent and *Cancel*, saves the file through the one-time link, hands a queued export to the background notice and shows `429`, invalid queries, timeouts and lost connections as errors. `ExportProgressDialog.ShowAsync` for own buttons, `FileDownloader.DownloadUrlAsync`. Every line of the export stream carries the `jobId` (the first one at once), reading and writing lines `rows` and `total` (`DataExportProgress.Rows`, `Total`). `POST /api/v1/data/jobs/{id}/cancel` (`IDataTransferApi.CancelJobAsync`) cancels a running or queued export of the user: status `Cancelled` (new member of `DataTransferStatus`), no file, no mail, its slot is free at once, also when another instance runs it (it reads the job row every two seconds); the stream ends with `cancelled`. The dialog's *Cancel* uses it. See [import and export](../web/import-export.md#progress-stream-and-one-time-download).
- `IPreparingInterceptor` (Coworkee.Infrastructure.Persistence): an interceptor that runs before every other one, so rows it adds while saving are audited and published; see [persistence](../fundamentals/persistence.md#audit-trail).
- Group owners, a default group and default roles: owners on the Members tab and `PUT /api/v1/identity/groups/{id}/owners`, the default group on the General tab and `GET`/`PUT /api/v1/identity/groups/default`, *Given to new users* on the role page; every new user (admin, registration, external sign-up and single sign-on, seed, new tenants, app imports through `UserManager`) gets the default roles and joins the default group. Seed: `IdentitySeedOptions.DefaultGroup`, `SeedRole.IsDefault`. See [identity](../features/identity.md#owners-default-group-and-default-role).
- OData: `Coworkee:OData:CaseInsensitive` (`CoworkeeODataOptions.CaseInsensitive`, default `true`) sets whether names in OData URIs match regardless of case (`$filter=name eq 'x'`); it was always on. See [OData](../web/odata.md).
- OData: `AddODataEntity<T>(..., o => o.Key(c => c.IsoCode))` registers a set keyed by another property of any primitive type; by-key reads are `/odata/Countries('DE')`. Record attachments, social, workflows, entity history and webhook entity events refuse entities without a Guid `Id` at registration; client entities skip such sets. See [OData](../web/odata.md#keys-other-than-id).
- OData: computed properties (`ODataComputedProperty`) can be selected (`$select=ReferenceNumberDisplay`) and then come back with their value; an expression over the row's own columns works on sets of external databases too. See [OData](../web/odata.md#computed-properties).
- The daily notification digest leaves out notifications that went out as a mail of their own.
- Notifications: types with categories and per-user preferences (`AddNotificationTypes`, scope Off/All/Followed, in the app and by e-mail, `cw.NotificationPreferences`), following entities (`Followable<T>`, `cw.NotificationFollows`, `CoworkeeFollowButton`), `INotifier.PublishAsync(NotificationMessage)` for recipients, followers and an audience, e-mails per notification (template `Notifications.Notification`) with delay and debounce (`cw.PendingNotificationMails`, job `coworkee-notification-mails`), done state, counts per category and search in the inbox (tabs *Inbox*, *Preferences*, *Following* on `/notifications`), new `ICoworkeeApi` members. Apps need a migration. See [realtime](../modules/realtime.md#preferences-following-and-delayed-mails).
- Comments: `Status` (`None`, `Open`, `Closed`) and app `Properties`, `PUT /api/v1/comments/{id}/status` with the new permission `Social.Comments.SetStatus`, `SocialOptions.ValidateComments` (a check before every change), the domain event `CommentChanged` (after the commit). `CoworkeeComments` shows the status, offers a status menu and takes `NewStatus` for new comments; `ISocialApi.SetCommentStatusAsync` and `AddCommentAsync(..., CommentRequest)`. `Comment` is an aggregate root now; apps need a migration. See [social](../modules/social.md#status-app-values-and-checks).
- Exports: `GET /api/v1/data/{set}/export/stream` streams progress lines (NDJSON) and ends with a one-time anonymous download link (five minutes); a client that leaves gets the file by mail. `POST /api/v1/data/{set}/export/mail` mails an export to the user and further recipients. Scheduled exports (`cw.ExportSchedules`, permission `DataTransfer.ExportSchedules`, job `coworkee-export-schedules`): *Schedule export* in the table's export menu, page *Scheduled exports*, `IDataTransferApi` members, mail template `Data.Export`, `IExportMailer`. `ReportSchedule` has `Every` and `Week` (monthly on the last Friday), also for report subscriptions (new columns). Apps need a migration. See [import and export](../web/import-export.md#progress-stream-and-one-time-download).
- Temporary file links: `POST /api/v1/files/{id}/token` and `POST /api/v1/attachments/{type}/{id}/{slot}/{attachmentId}/token` return a token that opens the file without sign-in for five minutes (`/api/v1/files/token/{token}/{name}`, inline or `?download=true`); *Copy temporary link* on the *Files* page, `IFilesApi.CreateTokenAsync`, `IAttachmentsApi.CreateTokenAsync`. `IAccessTokens` (table `cw.AccessTokens`, single use or until expiry, only hashes stored) for own anonymous links. Apps need a migration. See [files](../modules/files.md#temporary-links).
- `CodeEditor.Highlight`: a regular expression whose matches are highlighted; the mail body editor highlights `{{ ... }}`.
- Mail body editor: placeholders are chips showing their name, the visual toolbar has the mail formatting tools and *Insert placeholder*, Ctrl+Space opens the placeholder list in both modes, `{{` works like `{` in Visual. See [mailing](../modules/mailing.md).

### Changed

- OData facets whose value is read through a navigation into a set with row filters (`ValuePath = "Buyer.OrganizationId"`) are built and counted over the targets the user may see; a row whose target is hidden has no value there (as `$expand` shows `null`) and is left out of that group. Before, such facets were left out. Facets by the target's key (`it.Bin.Id`) follow the same rule now and no longer count hidden targets. A target set the user may not read, or whose row filters do more than `Where`, still leaves the facet out. A facet is also left out when its label path or a value path of the row other than its own property reads a member denied to the user, or a label path cannot be checked (an expression). See [OData](../web/odata.md#navigations-follow-their-target).
- A row filter that fails when read outside its set is logged once per type and process instead of on every request.
- The export menu of `CoworkeeDataTable` uses `IDataTransferApi.StreamExportAsync` instead of `ExportAsync`; component tests that stub `ExportAsync` for it stub `StreamExportAsync`. `IDataTransferApi` has the new member `CancelJobAsync`: hand-written implementations and test fakes add it.
- Notifications: `cw.PendingNotificationMails` gets `MailModel`; add a migration. Delayed notification mails render in the tenant that sent them (its template versions) and carry it in the mail log, like immediate ones. The mail layout links `unsubscribe_url` only when it is an absolute http(s) address.
- Turning on *Offered in the registration* (`RoleRequest.SelectableForRegistration`) or *Given to new users* needs `Identity.Users.Manage` and every permission of the role; `Roles.Manage` alone gets 403 (`identity.role_offer_more_permissions`). The same holds for making a group the default, adding roles to the default group and adding grants to a role or group new users get (`Groups.Manage` or `Permissions.Manage` alone).
- `IGroupScope` has two new members, `DefaultGroupIdAsync` and `OwnersAsync`; own implementations and test fakes add them, as they do for the new `ICoworkeeApi` members `SetGroupOwnersAsync`, `GetDefaultGroupIdAsync` and `SetDefaultGroupAsync`. `RoleRequest` and `GroupDto` have new optional parameters (`IsDefault`, `OwnerIds`); `RoleRequest.SelectableForRegistration` is a `bool?` now: a flag left null keeps its value, so the role page sends only the switch it changed. Add a migration: `cw.Groups.IsDefault`, `cw.GroupMembers.IsOwner` and `cw.Roles.IsDefault` are new columns, and the filtered unique index `IX_Groups_TenantId_IsDefault` allows one default group per tenant. Index filters of own model contributors may write booleans as `= TRUE`; on SQL Server they become `= 1`.
- `CodeCompletion.InsertText` is the whole text now, trigger included (`{{ name }}` instead of ` name }}`): a pick replaces what was typed of `CompletionTrigger` and the closing brackets Monaco added, and Ctrl+Space inserts a complete text anywhere. New `Snippet` flag for Monaco snippets (`{{ if $1 }}`). Own completions passed to `CodeEditor` need the trigger in their text.
- Mail body editor: bodies whose markup the visual editor would change (styles other than `color`, `background-color` and `text-align`, tags beyond text formatting, comments) open in Source, so a styled button is no longer lost on save. The shipped templates with a button open in Source.

### Fixed

- The BFF sends `X-Content-Type-Options: nosniff` once also on answers the reverse proxy forwards from the API (they carried it twice); an own `Referrer-Policy` of an answer is kept.
- OData: a value-type member read through a navigation into a set the user may not read (`$filter=Main/Id ne null`) answered `500`; it is `null` now, like the rest of that target.
- Groups page: the Roles tab showed no roles, and picking one removed the group's other roles; *Move all members to…* never showed. The `Groups` OData set serialized `Members` and `Roles` as empty lists. It now carries the real `Roles` and no `Members`, and the Users set its real `Groups`. `GroupRow` (Coworkee.Client.Blazor) has no `Members` any more and `GroupMemberRow` is gone; count members on `Users` with `Groups/any(m: m/GroupId eq {id})`.
- The visual mail editor showed an empty toolbar: `RichTextEditor` passed `Tools="null"`, which MudExRichTextEditor 9.5.5 reads as no tools. It passes `Tools` only when set now.
- Source mode of the mail editor: typing `{{` and picking a placeholder wrote `{{ name }}}}`, because Monaco had closed the braces already.
- Security, OData: row filters and set permissions now hold for navigations too. `$expand` shows only the rows the target set lists for the user (a hidden single navigation is `null`), `$filter` with `any`/`all`/`$count` and `$orderby` through a navigation see only visible rows, also in exports, `query_data`, facet filters, `ODataEntityAccess.FilteredAsync` and the global search. `$expand` into a set without its permission answers `403`; into a type whose `IODataEntityFilter<T>` does more than `Where` (`OrderBy`, `Take`, a new query) `400`. Make such filters plain `Where` calls if their type is reached through navigations. `ODataNavigationScope` applies the rules to own queries. See [OData](../web/odata.md#navigations-follow-their-target).
- Security, reports: fields through a navigation (`Customer/Name`) group and aggregate only over the rows the target set shows the user; a hidden target counts as empty. Before, only the set's permission applied. Table widgets and subscription sheets read them the same way.
- OData: `Hide` and `HideUnless` work for members a base class declares, also when the EDM shares the base type between sets (a navigation points to the base): the member stays in the model and is refused on the hiding set only (`403`), with a warning at startup. Protected properties are checked by the row's own type, so a `HideUnless` on an inherited property holds in lists and expanded rows. See [OData](../web/odata.md#hiding-properties).
- OData `400` answers carry OData's own message in `detail`; other query errors (EF cannot translate the query, which can quote row filters) carry none and are logged.
- Security, OData: the checks of protected properties, `$expand` permissions and navigation filters read the options as OData parses them; a key with a space (`?+$filter=`, `%20$expand=`) slipped past all of them. Parameter aliases (`@a=Size`) and `$apply` through navigations answer `400`. `[AutoExpand]` navigations follow their target (a hidden or forbidden target is `null` or empty).
- Security, OData: facets count on the narrowed rows (a `$filter` through a navigation counted hidden rows), and a facet label read through a navigation (`LabelPath = "it.Customer.Name"`) shows the key for rows the user may not see.
- Security, OData: computed properties with a `Permission` are refused behind navigations (`$expand=Bins($select=Volume)`, `$filter=Featured/Volume gt 0`) and left out of expanded rows; `Hide` on a navigation of a shared base holds on rows reached through the base.
- OData: two filtered reference levels (`Invoice/Shipment/Customer`) and a collection under a hidden reference translate; a row filter that fails on the in-memory query the scope reads it from hides only its own type, and only the navigation targets a query reaches are checked. `ODataNavigationScope.For(services, type)` with `ApplyAsync` replaces `ForAsync` and `Apply`; reports check each target once per query.
- OData: `/odata/<Set>/$count` answered `500`; the model's page size (`[Page]`) applies on entity sets again.
- Global search: fields through a navigation (`t => t.Bin!.Name`) are read in the query with the navigation's rules; a hidden target leaves the field empty. Before, the title read them from the loaded row, where navigations are not loaded.
- Reports on SQLite group `DateTimeOffset` fields of a Coworkee DbContext by date (year, quarter, month, week, day, in UTC); they were rejected. The DbContext stores them as numbers; the buckets are computed from those.
- Security, OData: the checks of protected, hidden and computed properties run on the bound query instead of its text: `Featured/ Size` (a space after `/`) and `$compute=Owner/ Code as C` slipped past them, and literals naming a property (`'a/Note'`) were refused. Export, report filters, facet filters and `query_data` use the same check. `$search` (lists and exports) matches only properties the user may read. Facets whose value is read through a navigation are left out. `$apply` through navigations is refused only into rows with row filters or permissions.
- Security, OData: entity-set aggregates in `$apply` (`aggregate(Employees(Salary with max as M))`) read protected properties past the checks; every member a parsed node holds is checked now, and a query the checks cannot parse answers `400`. `ISearchable` search fields through a navigation follow the target's rules. Facets through a navigation are left out only when the target narrows or the value is denied; keys and targets without rules stay. A member of a shared base hidden on one set stays readable on the others.
- Security, OData: `ISearchable` search fields are checked on every member they read (concatenations, method calls), and left out through navigations into filtered targets; a facet read by the target's key needs the row's own mapped, readable foreign key to EF's key, else it follows the target's rules; facets through a collection are refused at startup; a query node the checks cannot read answers `400`. Reports on SQLite refuse date buckets of an external context's `DateTimeOffset` cleanly.
- `AddODataImport` with an id (update, upsert) refuses a set keyed by something other than a Guid at registration, and updates rows of sets keyed by a Guid other than `Id`. `AddExtendedAttributes` refuses an entity without a Guid `Id`.
- Security, OData: query options without `$` (`filter=`, `orderby=`) are no longer read; they slipped past the checks of protected properties. Clients send `$filter`.

### Security

- Exports: every status change of an export job applies only from its expected status (running to queued, queued to running, running to completed or failed, running or queued to cancelled), also in the stale sweep, which fails jobs one by one. A cancel or the sweep that lands while a streamed export is handed to the queue or finishes wins: the stream ends with `cancelled` or `failed` instead of an error, and nothing is queued, kept or mailed. The export job mails only after its completed status is saved; a failed mail leaves it completed with a message (before, it turned the job failed).
- The per-user export limit covers streamed, background and mailed exports and is checked under a lock per user. Stale exports count from `StartedAt` (new column of `cw.DataTransferJobs`, whose `Status` is now a concurrency token) plus a margin; an export job runs only queued jobs and keeps a failure the sweep wrote meanwhile. Notification mails go only to active addresses; delayed ones keep the newest text when the outbox retries an older one. Apps need a migration.
- Anonymous token links (temporary file and attachment links, export downloads) are rate limited per address (policy `tokens`, 120 per minute), and their tokens are masked (`***`) in the logs of ASP.NET Core, HttpClient and YARP (scopes included) and in the activities of incoming, forwarded and outgoing requests, in the API and the BFF; `Coworkee.Core.Diagnostics.SecretPaths` for own hosts and logs. Coworkee.Bff now references Coworkee.Core. Expired tokens go with the retention target `access-tokens`.
- Exports: streamed exports have a per-user limit (`Coworkee:OData:MaxConcurrentExports`, 429), hand exports above `BackgroundExportRows` to the export job and time out (`Coworkee:OData:ExportTimeout`); stale running exports fail. Scheduled exports send nothing once the owner is deactivated or lost `DataTransfer.ExportSchedules` or the set's permission, and exports of selected groups fail when none of them is accessible instead of listing all.
- Notifications reach followers only while they still see the entity (checked as each follower against the `Followable<TEntity>` set); followers of `Followable(string)` types only through an `Audience`. Waiting notification mails are written through the outbox after the sending command commits, are unique per user, type and entity, are claimed by version and never fail the command. The job `coworkee-stale-exports` fails exports stuck past `ExportTimeout`; without the Retention module expired access tokens are deleted when another token is redeemed.
- Comments: changing a status, also by the author or when reopening, needs `Social.Comments.SetStatus`; authors give a status only when they write a comment.

## 0.0.1.41 (2026-10-27)

### Added

- Group tree and scope: groups have a parent and a `Code` path (create under a parent, move with `PUT /api/v1/identity/groups/{id}/parent`, delete removes the subtree), members can be added, removed and moved, `IGroupScope` (`Coworkee.Application.Groups`) gives filters the accessible, selected and active groups, `<GroupScopePicker />` lets users narrow lists to some groups, `AddGroupDetailTab` adds tabs to the groups page, group import by parent path. New permissions `Identity.Groups.ManageMembers` (implied by `Manage`) and `Identity.Groups.ScopeAll`; see [identity](../features/identity.md#group-tree-and-scope).
- External databases: `AddCoworkeeExternalDbContext<TContext>()` lets OData sets, row filters, search, export, reports and client entities read entities of a second, plain `DbContext`, and the unit of work saves it; client entities take `ChangedAt` date columns for entities without `IAuditable`. See [persistence](../fundamentals/persistence.md#external-databases).
- Users OData set: `Groups` memberships, filter `Groups/any(m: m/GroupId eq {id})`.
- Groups page: Import (`Groups.Manage`) and Export buttons. The `Groups` set has a computed `ParentPath` ("Customer A/Hamburg"), and the export writes `Name`, `Description` and `ParentPath` in tree order, so the file imports again, also into another tenant.
- Computed OData properties with `Exported = true` are export columns; `ComputedQueryRoot` (moved from Workflows) and `ODataComputedProperty.Inline` help to write subqueries in them.
- Log in as another user: permission `Identity.Users.Impersonate`, *Log in as* on the users list and the user page, *Back to my account* in the user menu. `POST /api/v1/identity/users/{id}/impersonation` issues a one-minute ticket, `/bff/impersonate` and `/bff/stop-impersonation` switch the sign-in through the auth server pages `/Account/Impersonate` and `/Account/StopImpersonation`. Tokens carry `impersonator` and `impersonator_name`, `/bff/user` returns `ImpersonatorId` and `ImpersonatorName`. `[NotWhileImpersonating]` refuses a request while impersonating; see [identity](../features/identity.md#log-in-as-another-user).
- `AuthClientOptions.AllowImpersonation` (`Coworkee:Auth:Clients:<n>:AllowImpersonation`, default off): only such clients serve someone signed in as another user, the others answer `access_denied`. `AddWeb` sets it for the web client; set it for own BFF clients that should support *Log in as*.
- `AuthServerOptions.MaxImpersonationDuration` (`Coworkee:Auth:MaxImpersonationDuration`, 8 hours): an impersonation ends at the next authorization or refresh after it. It also ends when the impersonator signs out everywhere, changes his password, is locked, or the rules no longer hold.
- `AuditQuery.ImpersonatorId` (`GET /api/v1/audit?impersonatorId=...`); `ImpersonatedUser`, `JobEnvelope` and `IntegrationMessage` have an optional `ImpersonatorId`.

### Changed

- Apps need a migration (`dotnet ef migrations add GroupTree`): `cw.Groups` gets `ParentId` and `Code`, the name is unique per parent instead of per tenant, new table `cw.GroupSelections`. The migrations host gives existing groups their codes.
- `SetGroupMembers` needs `Identity.Groups.ManageMembers` instead of `Manage`; roles with `Manage` keep working, it implies the new permission.
- `ICoworkeeApi` has new group members (`GetGroupChildrenAsync`, `SearchGroupTreeAsync`, `MoveGroupAsync`, `AddGroupMembersAsync`, `RemoveGroupMembersAsync`, `MoveGroupMembersAsync`, `GetMyGroupsAsync`, `SelectGroupsAsync`): hand-written implementations and test fakes no longer compile until they add them.
- `PUT /api/v1/identity/groups/{id}` with a `ParentId` other than the current parent answers 400; a group moves with `PUT /api/v1/identity/groups/{id}/parent`. A missing `ParentId` keeps the parent.
- `IUnitOfWork` resolves to a wrapper that saves the external contexts and then the app's context, no longer to the DbContext itself; code that cast it to a DbContext injects the context instead.
- Aspire 13.6.4 (app host SDK, `Aspire.Hosting.*`, `Aspire.Hosting.Testing`), CommunityToolkit Aspire packages 13.6.1, Nextended 10.1.48; `coworkee update` moves the pinned packages.
- Apps need a migration (`dotnet ef migrations add Impersonation`): `cw.AuditEntries` and `cw.OutboxMessages` get the nullable column `ImpersonatorId`.
- `ICoworkeeApi` has the new member `StartImpersonationAsync`, `ICurrentUser` the default member `ImpersonatorId` (null): hand-written implementations of `ICoworkeeApi` and test fakes no longer compile until they add it; own `ICurrentUser` implementations that read claims should return the `impersonator` claim.
- While someone is signed in as another user, the account and consent pages of the auth server answer 403, and changing the own e-mail address, creating API keys, exporting personal data, deleting the own account, choosing the active role and creating or changing webhooks and report subscriptions are refused (`auth.impersonating`).
- `IsLocalPath` of the BFF (`/bff/login`, `/bff/impersonate`, `/bff/stop-impersonation`) refuses return addresses with control characters or backslashes.
- `[Realtime]` still broadcasts to everyone with the view permission; with groups as customers in one tenant, clients of other units see record ids and changed property names. Per-group topics follow.

## 0.0.1.40 (2026-10-25)

### Fixed

- Kibana: the sign-in ended with 500 at `/oauth2/callback` ("id token issued by a different provider"); oauth2-proxy expects the issuer with the trailing slash the auth server puts into `iss`.

## 0.0.1.39 (2026-10-25)

### Added

- Open WebUI: `app.AddOpenWebUI(ollama)` adds a chat over the models of Ollama, signed in at the auth server like the other tools; template option `openWebUI` (`--open-web-ui`, with `--ai-provider ollama`), a card in the Studio and part of the preset *Everything*; deploy tool `openwebui`.

### Changed

- Grafana, WebDataStudio and AspireUI sign in at the app's auth server, with or without Keycloak, like Kibana's proxy: one client `{app}-{tool}` each, administrators of the system organisation only, as admins of the tool. The local administrator login stays. They no longer get clients of the Keycloak realm.
- Auth server: user info endpoint `/connect/userinfo` (sub, email, name, role, tenant). `Coworkee:Auth:DynamicBackchannel` names sign-in and sign-out by the issuer and token, user info and keys by the address asked, so tools in containers reach it over the container network while the browser uses the host address; the app host sets it with the issuer in a local run.
- Grafana 13.2.4 (Nextended 10.1.47); data sources and volumes of 11.5 keep working. **Action:** an app host that pins `Nextended.Aspire.Hosting.AspireUI` (`aspireUI` option) raises the pin to 10.1.47, or restore fails with NU1605.
- Studio: cards of options that do not matter right now stay visible, disabled, with the reason as tooltip; Kibana sits right after Search and is part of the preset *Everything*.

### Fixed

- Auth server: clients that ask for `response_mode=form_post` (ASP.NET Core's OpenID Connect handler, WebDataStudio) got a blank page after sign-in; the content security policy blocked the script that sends the answer on. It allows that one script by its hash now.
- Kibana: the sign-in of a local run sends the browser to the host addresses of the auth server and the proxy; it went to `aspire.dev.internal`, which only containers know. The dashboard no longer links `kibana-server`, which let everyone in without the proxy.
- AspireUI: a local run gives it the volume `{app}-aspireui-data` like a deployment. The shared `aspireui-data-aspireui` let the app started last set the Keycloak sign-in of every other app (404 on `/realms/<other app>/.well-known/openid-configuration`). The old volume stays; delete it with `docker volume rm aspireui-data-aspireui` once nothing uses it.

## 0.0.1.38 (2026-10-25)

### New

- Themes: six new built-in themes, 21 in total, which also differ in where the logo sits: GitHub (dark header with the logo, no logo in the menu), LinkHub (pill buttons through custom CSS, logo in the menu only), Terminal (no logo at all), Slate (dark sidebar with the logo, plain header), Ember and Mint (logo in the header only). Built-in themes can now bring custom CSS, app themes take it from their base. CLI/template `--theme`, Studio cards. See [Built-in themes](../modules/theming.md#built-in-themes).
- Kibana: `options.UseKibana()` puts Kibana next to the Elasticsearch container (template and CLI option `kibana`, Studio card *Kibana*, deploy tool `kibana`). oauth2-proxy in front of it signs in at the app's auth server, with Keycloak when it is on; Kibana's own single sign-on would need a paid Elastic license. New `AuthClientOptions.SystemAdministratorsOnly`: the auth server lets only administrators of the system organisation sign in at such a client. See [Kibana](../hosting/aspire.md#kibana).
- Backups: upload a downloaded zip again (*Upload backup* on `/admin/backups` and in the AirWorks backups app, `POST /api/v1/backups/upload?name=`, `UploadBackupCommand`); it is listed like a backup made here and restored the same way. See [Database backups](../modules/backups.md).

### Fixes

- Reports list: the favourite star and the menu of a report card sit on one line.

## 0.0.1.37 (2026-10-20)

### Breaking changes

- **Migration needed** in apps with `Coworkee.Reporting` (the template has it by default): the new tables `cw.ReportSubscriptions` (report subscriptions) and `cw.OutgoingMailAttachments` (Mailing, files of queued mails). `CoworkeeReportingModule` now depends on `CoworkeeMailingModule`.
- `DateRanges` moved from `Coworkee.Client.Blazor.Reporting.State` to `Coworkee.Contracts.Reporting` (the server uses it too); add the `using` where it is called directly.
- **MudBlazor.Extensions 9.11.6**: apps that pin MudBlazor.Extensions themselves move to 9.11.6.

### New

- Reporting: subscriptions by mail. *Subscribe by mail* on a report mails it daily, weekly or monthly at a time of a time zone, with an own date range and facets if wanted; the mail (`Reports.Subscription`, all languages) in the subscriber's language (else the default language of the organisation) shows KPIs with their threshold colours and the first rows of the other widgets (the latest buckets of a time series), an Excel workbook holds all rows, a link ends the subscription. The job `coworkee-report-subscriptions` runs each one as the subscriber, so their permissions and row filters apply. *Reports › Subscriptions* lists them; the new permission `Reports.Subscriptions` shows those of the organisation. Mailing: attachments (`MailAttachment`, `IMailSender.QueueWithAttachmentsAsync`, `MailEnvelope.Files`) for all four providers; own `IMailTransport`s that ignore `Files` keep working without them. See [Subscriptions by mail](../modules/reporting.md#subscriptions-by-mail).
- Reporting: create and change reports with AI. *Create with AI* on the report list and *Ask AI to change this report* in the designer send a prompt to `POST /api/v1/reports/generate` (`GenerateReportDefinitionQuery`, `Reports.Manage`, needs an AI model): the server builds the instructions from the sources the user may read, checks the answer like a save and asks again with the errors (at most twice); the definition opens unsaved in the designer (`reports/new` for a new one, undo for a change). New assistant/MCP tool `generate_report`; `create_report` and `update_report` are offered to the assistant now (they run after the user confirmed). See [Create a report with AI](../modules/reporting.md#create-a-report-with-ai).
- Reporting: thresholds. `WidgetOptions.Thresholds` (`ThresholdStop`: start value, theme colour `success`/`warning`/`error`/`info` or `#rrggbb`, label) colour KPI values and gauges, pivot cells, the table column `ThresholdColumn` and, with `ColorBarsByThreshold`, bars; every band also shows an icon and its label. The designer has a band editor with *Bands from the target*. See [Thresholds](../modules/reporting.md#thresholds).
- Reporting: switches for viewers. `WidgetOptions.Metrics` (`MetricView`: label, aggregates, number format, extra filter) and `WidgetOptions.Buckets` (`BucketView`: label, group-by field, date bucket, date field) offer alternatives that viewers pick in the widget header of KPIs, charts, pivots and tables; the report is not changed, exports use the choice, and the choice is kept per user in the new user setting `Reports.Views`. Saving checks every alternative. See [Switches for viewers](../modules/reporting.md#switches-for-viewers).
- AirWorks: full-screen app launcher. `Coworkee:AirWorks:Launcher` of the AirWorks host (`menu`, the default, or `overlay`) reaches the desktop as `launcher` of `/bff/user`; the template writes it to the host's `appsettings.json` (option `airworksLauncher`, CLI `--airworks-launcher`, Studio card *AirWorks app launcher*). The launcher lists the administration apps under *Administration* and other apps under their `launcherGroup` (new on `CoworkeeApp`, `entityApp` and `embedApp`, which also takes `shortcut`; `group` stays the section of the administration), with a context menu (*Open*, *Add to desktop*) and a focus trap. Existing AirWorks clients move `@fgilde/airworks` to commit 9657ff3 (AirWorks 0.6.0) in `ClientApp/package.json` to use it. See [App launcher](../web/airworks.md#app-launcher).

## 0.0.1.36 (2026-10-20)

### Breaking changes

- **MudBlazor.Extensions 9.11.5**: apps that pin MudBlazor.Extensions themselves move to 9.11.5.

### Fixes

- Navigation: the filter text typed after the filter chips stays in the filter box when a page is opened; it was emptied while the filter still applied. The fix comes with MudBlazor.Extensions 9.11.5.

## 0.0.1.35 (2026-10-20)

### Breaking changes

- Record attachments: `IRecordAttachments.PutAsync`, `DeleteAsync` and `DeleteAllAsync` no longer save; they join the caller's unit of work (the pipeline saves after a command, other code calls `IUnitOfWork.SaveChangesAsync`). Blobs written for rows that are never committed are deleted at the end of the scope, blobs of removed rows after the commit. App code that called them outside a command saves itself now; reads (`OpenAsync`, `ListAsync`) see saved rows only. The HTTP endpoints save as before. See [Record attachments](../modules/attachments.md#in-app-code).
- **Migration needed** in apps with `Coworkee.Social`: the new table `cw.Reactions` (emoji reactions).
- `Error.Validation(field, message).Message` is the given message instead of *One or more validation errors occurred.*; so is the `title` of the 400 problem details. `code` (`validation`) and `errors` are unchanged; the dictionary overload keeps the generic text.
- **Migration needed** in apps with `Coworkee.Workflows`: the new column `RequestedBy` of `cw.WorkflowApprovals` (who ran the transition into the approval). The escalation of an approval with `NotByRequester()` no longer adds the requester as an approver when they are in the escalation role; approvals started before the migration have no requester stored and are not filtered.

### Fixes

- `coworkee entity add`/`module add`: generated list pages show bool columns as translated *Yes*/*No*, enum columns by their translated label (`EnumLabels`), `DateTimeOffset` columns in local time and `DateOnly` columns as short dates in the user's culture, instead of *True*, member names and `+00:00` offsets. Existing generated pages can take the same `CellTemplate`s.
- Localization: 57 library texts that showed in English in every language now ship in all 22 languages: the setup wizard (labels, steps, hints, messages), the descriptions of the Reports, Chat and report data pages, *No reports yet*, *Chat with {0}*, the permission matrix and resource permissions (*Search permissions*, *User or group*, ...), version history, audit timeline, theme picker, *My settings* and the navigation pins. The literal-key test also checks `l[...]`, both texts of `L[a ? "…" : "…"]` and the texts passed to `PageHeader` and `CoworkeeDataTable`.
- Reporting: report names and descriptions, widget titles and value labels show their translation when the app has a text for them (seeded reports can be localized; the stored text stays the key, `CoworkeeLocalizer.Stored`); a widget added from a preset stores the preset's key instead of the translated title. The donut total and the target line are translated, and category labels of the x axis turn by 45° instead of being cut ("2…", "Back…"). See [Reporting](../modules/reporting.md#seeding-a-report-on-a-source).
- `CoworkeeDataTable`: column headers keep their label on one line, so a wide table scrolls sideways instead of squeezing its last columns ("Kostenstell", "Stat") under the sticky action column.
- Layout: the app title in the app bar stays on one line and ends with an ellipsis on narrow screens instead of wrapping.
- `CoworkeeWorkflow`: the due date of an approval keeps its space after the waiting text ("…listed. Due 25.10.").
- Aspire: `AddMigrations` wires the modules the migrations project references like any service (storage, mail, Redis, search, translation, `app.Modules` entries); files a seed stored went to the local folder of the migrations host before, and opened with 404 in the app. App hosts that wired `CoworkeeModules.Storage` into the migrations by hand can drop that line.
- Dialogs: a side sheet or dialog of the library opened from inside a dialog the app showed with the plain MudBlazor `ShowAsync` (for example the file preview of `RecordAttachment`) stayed invisible; MudBlazor.Extensions applied its options to the outer dialog. The layout now marks dialogs that are already open when a new one is added.
- Reporting: charts over a computed source (`AddReportSource`) with several rows per category and series no longer fail (the in-memory grouping split every row into its own group, the chart then threw on the duplicate keys); chart series add up duplicate categories.
- Record attachments: scopes created with `CreateScope()` (start-up code, the Elsa module, older services) no longer fail to dispose once the attachments module is on (`AttachmentBlobs` is `IDisposable` too).
- Security, social: comments, tags, ratings, reactions and their realtime topics of a type registered with its entity class (`Comments<T>`, ...) now require that the user sees the row through the type's OData set (set permission, organisation, soft delete, `IODataEntityFilter<T>` row filters); before, the permission and an existing id were enough. Tag counts and `GET /api/v1/tags/{entityType}/entities` only count visible rows. Types without an OData set keep the id check; `Authorize(...)` still adds checks on top, and hooks that only repeated the row filter can go. See [Social](../modules/social.md).
- Workflows: for an entity the command added in the same unit of work, `WorkflowEngine.LoadAsync` loads the `Include(...)` references through their foreign key when only the id was set, so `Describe`, guards and actions no longer see `null` there.
- `CoworkeeDataTable`: the sticky action column stays opaque on hovered and striped rows (the translucent row tint is painted over the surface), so long cell text no longer shows through under the buttons, in light and dark mode.
- `coworkee entity add`/`module add`: navigation entries, page titles and permission groups show names of several words as words ("Benefit enrollments", "Time off: Benefit enrollments") instead of the PascalCase plural; dialog titles and permission names already did.
- `coworkee entity add`/`module add`: generated pages pass text keys to `PageHeader` and `CreateText` instead of translated texts, which were translated a second time ("People" → "Personal" → "Persönlich"). Rule: `PageHeader` and `CoworkeeDataTable.CreateText` translate, callers pass keys. Generated pages of existing apps drop the `@L[...]` around these values.
- `coworkee entity add`/`module add`: reference facets get `LabelPath = "it.{Navigation}.{Display}"`, so a navigation named like a Dynamic LINQ keyword (`Parent`, `It`, `Root`, ...) no longer makes the OData set answer 500 when facets are asked for. Hand-written facets on such a navigation add the `it.` themselves. See [OData](../web/odata.md#facets).
- `ResourceCalendar`: a month fits the available width (day columns shrink, narrower resource column) and fades at the right edge when it scrolls; rows grow to a two-line resource cell instead of clipping it; a row with a `UserId` shows the avatar with presence plus `Title` and `Subtitle` instead of the user card without the subtitle.
- Security, workflows: the state, history, comments, transitions, decisions and realtime topic of a workflow now require that the user sees the row through its OData set (set permission, organisation, `IODataEntityFilter<T>` row filters); before, `Workflows.View` and an id were enough. Approvers of the row's open approval still see and decide it. `WorkflowEngine.LoadAsync` takes an optional `WorkflowAccess` (default `See`). See [Workflows](../modules/workflows.md#permissions).
- Template: `App.razor` links the scoped CSS bundle, so `.razor.css` files of the web client apply out of the box (the home page logo uses one). Existing apps whose web client has `.razor.css` files add `<link href="@Assets["MyApp.Web.styles.css"]" rel="stylesheet" />` (their web project name) after the MudBlazor.Extensions stylesheet.
- API tests of an app with `--event-bus rabbitMq` start without a broker: new setting `Coworkee:EventBus:RabbitMq:Enabled` (default `true`); the template fixture sets it to `false`, so events reach the handlers in process. Existing apps add `builder.UseSetting("Coworkee:EventBus:RabbitMq:Enabled", "false");` to their `ApiFactory`. See [Testing](../testing.md).
- `coworkee spec validate` refuses an entity whose plural equals its name (the generated feature namespace hid the entity type and the app did not build).

### New

- Record attachments: realtime topic `attachments:{entityType}:{entityId}` (`AttachmentTopics.Record`) on every added, replaced or deleted attachment, for users who may read a slot of the record; `RecordAttachment` follows it and reloads. Personal data export section `attachments` (the user's uploads, metadata only; erasing keeps the files like the `files` section). See [Record attachments](../modules/attachments.md#realtime-and-personal-data).
- Workflows: `State(...).Approval(ctx => ..., rejected, a => a.ApprovedTo(...))` chooses the approved (and with a second function the rejected) state from the entity when the approval is decided, e.g. a second approval for large amounts behind one submit transition; the possible states are listed with `ApprovedTo`/`RejectedTo` and checked at start-up and at every decision. `ApprovalStep.ApprovedState`/`RejectedState` are `null` for such approvals; `ApprovedTargets`/`RejectedTargets` list the states. See [Workflows](../modules/workflows.md#approvals).
- Blazor: `CoworkeeDetailPanel<TKey>`, the details of a board or list item in a right drawer (full screen on phones) bound to a query parameter (`?item={id}`, `QueryParameter`): links, reload and the back button open and close it; Escape and the close button close it; `Title`, `Actions` and `ChildContent` fragments get the key, `Width`, `KeyChanged`, `Open(key)`. See [Detail panel](../ui/detail-panel.md).
- Record attachments (`Coworkee.Files`, module `CoworkeeAttachmentsModule`, **migration needed** for the table `cw.RecordAttachments`): `services.AddRecordAttachments<LeaveRequest>("LeaveRequests", a => a.Slot("certificate", maxBytes, "application/pdf", "image/*").MultiSlot("documents").WriteRequires(permission))`; endpoints `/api/v1/attachments/{type}/{id}/{slot}` (list, inline or download, upload, delete) whose reads follow the row visibility of the type's OData set, writes also the write permission and `Authorize` checks; `IRecordAttachments` (`PutAsync`/`OpenAsync`/`DeleteAsync`/`DeleteAllAsync`/`ListAsync`) for app code, `IAttachmentScanner` hook (virus scan), retention target `orphaned-attachments`. Client: `IAttachmentsApi` and the `RecordAttachment` component (one slot: upload with `MudExUploadEdit`, view with `MudExFileDisplay`, delete). `ODataEntityAccess.VisibleIdsAsync<T>`: the ids the current user sees. See [Record attachments](../modules/attachments.md).
- Anonymous records: `IAnonymous` (or the base `AnonymousEntity` with random `Guid.NewGuid()` ids) for rows that must not point to their author: no `CreatedBy`/`ModifiedBy`/`DeletedBy`, no audit trail entry, snapshots without `CreatedBy`, outbox/webhook/Elsa trigger messages without user and trace id, `CreatedAt`/`ModifiedAt`/`DeletedAt` cut to the UTC day (`IAnonymous.TimestampPrecision`, `record.Truncate(time)` for own timestamps). See [Auditing](../modules/auditing.md#anonymous-records).
- OData: `services.AddODataChildFilter<TalkItem, Talk>(i => i.Talk)` makes child rows follow the row filters of their parent (visible when `ODataEntityAccess.VisibleAsync<Talk>` contains the parent; subquery on the foreign key), instead of a hand-written filter repeating the parent's. See [OData](../web/odata.md#child-rows-follow-their-parent).
- Blazor: small charts without the Reporting module in `Coworkee.Client.Blazor.Components.Charts`: `CoworkeeBarChart` (horizontal or `Vertical`, values, colours, `ShowPercent`, `Max`), `CoworkeeDonut` (segments, centre label, legend) and `CoworkeeSparkline`; plain HTML/SVG in the theme colours (dark mode), texts readable by screen readers. See [Small charts](../ui/charts.md).
- iCalendar files: `IcsCalendar`/`IcsEvent`/`IcsTime` in `Coworkee.Application.Calendar` (all-day, UTC or `TZID` times, location, URL, status, categories, organizer, attendees; RFC 5545 escaping and UTF-8 safe folding at 75 octets) and `Results.Ics(calendar, fileName?)` in `Coworkee.AspNetCore.Http` (`text/calendar; charset=utf-8`). See [Calendar feeds](../web/calendar-feeds.md) for subscription addresses with a token and caching headers.
- Reporting: own data sources. `services.AddReportSource<HeadcountRow>("HeadcountByMonth", "Headcount by month", permission, async (context, ct) => rows)` registers rows of a plain type (an `IQueryable` of the database or a list, aggregated in memory) that reports list after the entity sets (`ReportSourceDto.Computed`, sum icon in the designer) and aggregate like a set: OData filter parsed against the row type, group by with date buckets, all functions; `ReportSourceContext` carries the request services and the date range of the widget's filter (`DateFrom`/`DateTo`). Tables read their rows from `POST /api/v1/reports/rows` (`IReportsApi.RowsAsync`, new interface member); no data table widget or facets for them, drill-down only when `ReportingOptions.DrillDown` names a page. See [Reporting](../modules/reporting.md#own-data-sources).
- AirWorks (`@coworkee/airworks`): the report viewer and designer handle computed report sources: tables on them read `POST /api/v1/reports/rows`, data tables skip them (the designer offers only entity sets there), the source picker marks them with ∑, the date range of a date-only field filters by plain days. `@coworkee/client` has `ReportSourceDto.computed`, `ReportRowsRequest` and `ReportRowsResult`.
- Social: emoji reactions. `AddCoworkeeSocial(s => s.Reactions<Product>("Products").CommentReactions())`, permissions `Social.Reactions.View`/`.Create`, `GET/POST /api/v1/reactions/{entityType}/{entityId}` (toggle `{ "emoji" }`), realtime topic `reactions:{entityType}:{entityId}`, component `<CoworkeeReactions EntityType="Products" EntityId="id" />` (counts, own ones filled, who reacted on hover, picker of `SocialReactions.Defaults`); with `CommentReactions()` every comment of `CoworkeeComments` gets the same row (`CommentDto.Reactions`, `CommentThreadDto.ShowReactions/CanReact`). Personal data export and erase include reactions. `ISocialApi` has `GetReactionsAsync`/`ToggleReactionAsync`. See [Comments, tags, ratings and reactions](../modules/social.md#reactions).
- Workflows: `WorkflowEngine.LoadAsync` finds an entity the current unit of work added and has not saved yet in the change tracker, so a command adds a record and runs its first transition in one `SaveChanges` (no early save; a refused transition saves nothing). See [Workflows](../modules/workflows.md).
- Background jobs: `TenantJobRunner.ForEachTenantAsync((services, tenantId, ct) => ..., ct)` runs work once per active organisation as its system and in an own scope, logs and returns failed organisations and goes on with the others; `ForTenantsAsync(ids, ...)` for the organisations a query found. `ITenantDirectory.GetActiveTenantIdsAsync`. The `workflow-deadlines` job uses it (an error in one organisation no longer stops the run). See [Background jobs](../modules/background-jobs.md).
- Client: `ClientUser.From(principal)` (`IsAuthenticated`, `UserId`, `TenantId`, `Email`, `DisplayName`) and the scoped `CurrentUserInfo` (`GetAsync()`, `Changed`) registered by `AddCoworkeeClient`; the library components use it instead of parsing `sub`, and the client principal carries the `tenant_id` claim. See [Client](../ui/client.md#current-user).
- Permissions: computed permissions grant a defined permission from data (`services.AddComputedPermission(HrPermissions.LeadsPeople, (c, ct) => db.Employees.AnyAsync(e => e.LeaderUserId == c.UserId, ct))` or `IComputedPermission`), evaluated once per request and user after the role grants; they count for `[RequiresPermission]`, `IPermissionChecker`, OData, MCP and the client's permission list (navigation, `PermissionGate`, policies). `CoworkeeNavItem(..., Visible: sp => ...)` hides an entry from a client-side callback. See [Permissions](../security/permissions.md#computed-permissions).
- `ODataPicker`/`OptionalODataPicker`: `TextProperty="FirstName,LastName"` shows several properties joined with spaces, `$select`s and sorts by them and finds a row when every word of the search appears in one of them; with one property a search of several words now also matches when the words are not adjacent. See [Data tables](../ui/data-table.md#edit-dialogs).
- `ResourceCalendar`: `CalendarResource.WorkDays` overrides the work days for one row (part-time people), and unmatched attributes (`id`, `data-testid`, ...) reach the root element. See [Resource calendar](../ui/resource-calendar.md).
- Workflows: `EntityWorkflow<T>.Include(e => e.Employee)` loads a navigation with the entity, so `Describe`, guards and actions can use it (`Describe(l => $"Vacation of {l.Employee.Name}")`). See [Workflows](../modules/workflows.md#states-and-transitions).
- OData sets: `AddODataEntity<T>(set, permission, o => o.Hide(...).HideUnless(e => e.Salary, permission))` shows a property only to users with the permission; lists, single reads, `$filter`/`$orderby`/`$select`/`$expand`, facets, exports, reports, the global search, the assistant's data tools, the entity history and webhooks respect it. `ODataEntityRegistration.ProtectedProperties`, `ODataEntityAccess.DeniedPropertiesAsync`. See [OData](../web/odata.md#properties-behind-a-permission).
- `ISystemDispatcher.SendAsync(request, permissions, ct)` runs a request as the system in the caller's organisation, with exactly the given permissions and in its own scope (audit: *system*); `CurrentUserScope.BeginSystem(tenantId, permissions)` and `SystemActor` underneath. `AnonymousCurrentUser` and `TestCurrentUser` now pass on the ambient `ClientId`/`ClientPermissions`. See [Permissions](../security/permissions.md#acting-as-the-system).
- `CoworkeeDataTable`: `RowHref` (`Func<T, string?>`) and `OnRowClick` (`EventCallback<T>`) open a row by clicking it (not its buttons or checkbox) or by its open button in the action column (keyboard, real link for `RowHref`). See [Data tables](../ui/data-table.md#row-links).
- `ResourceCalendar` (Blazor): resources against days with bars, half days, lanes, holidays and drag to select days. See [Resource calendar](../ui/resource-calendar.md).
- Workflows: `ApprovalStep.UsersFrom(context => ...)` finds approvers from the entity when the approval starts, e.g. the manager of the requester.

### Fixes

- A stored secret setting that the current Data Protection key ring cannot decrypt (for example after the key ring changed) reads as unset with a warning in the log, instead of failing every read of the settings (`/api/v1/ai/status` answered 500 on every page). Save the secret again. `SettingProtector` takes an `ILogger<SettingProtector>`.

## 0.0.1.34 (2026-10-18)

### Breaking changes

- **Migration needed**: passkeys live in the new table `cw.UserPasskeys` (ASP.NET Core Identity schema version 3: key `CredentialId`, `Data` as JSON, cascade from `cw.Users`). Own `ICoworkeeApi` implementations add `ResetUserPasskeysAsync`.
- **Migration needed** in apps that add the new module `Coworkee.Retention`: the table `cw.RetentionRuns`. Apps without it need nothing.
- `SettingWriter` and `SettingProtector` of `Coworkee.Settings` are public now (for modules that write their own settings).

### New

- Passkeys (WebAuthn) on the auth server: *Sign in with a passkey* and the browser's autofill on the sign-in page, the account page *Passkeys* to add (at most 20), rename and remove them, *Passkeys (n)* in the security tab of the profile, *Passkeys: n* with *Remove all* in the admin sign-in panel (`POST /api/v1/identity/users/{id}/passkeys/reset`), `PasskeyCount` in `ProfileDto` and `UserDetailDto`, passkeys in the personal data export. A passkey sign-in skips two-step verification. The setting `Account.Passkeys.Enabled` (default on) and the login mode *External* turn them off; `Coworkee:Auth:Passkeys` binds `IdentityPasskeyOptions` (`ServerDomain` behind a proxy without forwarded headers). See [Passkeys](../security/passkeys.md).
- The audit trail writes binary keys as base64url in `EntityId` instead of `System.Byte[]`.
- `Coworkee.Retention`: days to keep per kind of data (audit trail, snapshots, processed outbox and inbox, soft deleted records, AI tool calls and conversations, webhook deliveries, mail log, notifications, import and export jobs, deleted files with their blobs, backups, OpenIddict tokens), the nightly job `coworkee-retention` (`Coworkee:Retention:Cron`, default `41 2 * * *`), the admin page *Retention* (`/admin/retention`, permission `Retention.Manage`, system organisation only) with live counts and *Delete now*, endpoints `/api/v1/retention` and a section in the system status. Every kind of data that was kept forever stays so until days are set; only the webhook log keeps its 30 days. Modules and apps add their own with `IRetentionTarget` and `services.AddRetentionTarget<T>()`; `ExecuteDeleteInBatchesAsync` deletes in batches of 1000. Template, CLI and Studio option `retention` (on); new apps keep processed messages and tokens 14 days and import and export jobs 30. See [Retention](../modules/retention.md).
- Webhooks: `WebhookOptions.LogRetentionDays` is the default of `Retention.webhook-deliveries.Days`; with the Retention module the old daily webhook log cleanup does nothing.
- `CoworkeeMigrationsOptions.AfterSeed` runs the app's own data steps after the migration and the seed, before Keycloak is reconciled.

## 0.0.1.33 (2026-10-17)

### Breaking changes

- **Migration needed**: a filtered unique index `IX_Themes_Name` on `cw.Themes` (built-in themes, `TenantId` null) and the column `cw.ChatAttachments.ThumbnailKey`. The index keeps two app instances from seeding the built-in themes twice on SQL Server and SQLite (Postgres already refused it); the seed no longer cleans up such duplicates. If the migration reports a duplicate key, delete the extra built-in row first.
- **History restore checks its preview**: `EntityHistoryPreviewDto.Version` and `EntityHistoryRestoreRequest.Version` are new; `POST /api/v1/history/{set}/{id}/restore` answers `409` when the version is missing or the record changed since the preview. The history dialog, the audit log undo and the AirWorks record window preview again. Own `IEntityHistoryApi` implementations and direct API calls pass the version; regenerate OpenAPI snapshots and SDKs. See [Auditing](../modules/auditing.md#record-history-and-restore).
- **`Coworkee.Chat` depends on `Coworkee.BackgroundJobs`** and brings SkiaSharp (MIT) with its native Linux assets for the thumbnails.

### New

- `coworkee update` inserts single lines itself (rule kind `insertions` in `upgrade-rules.json`: after the first line matching a pattern, with its indentation, skipped where the line is already there; `--dry-run` only lists them). The step of 0.0.1.32 (`builder.ConfigureContainer(new DefaultServiceProviderFactory());` in `src/*.Migrations/Program.cs`) is applied automatically now.
- New apps have an `AGENTS.md` with the rules for coding agents (layout, required patterns, pitfalls, migrations, tests, CLI and MCP) and a `CLAUDE.md` that imports it. Existing apps can copy them from a new app of the same options.
- AirWorks: the theme and mail template editors of the administration are the pages of the web app in a window when the BFF knows the web app (`embedOr`), the TypeScript editors stay the fallback; *Workflow designer* opens Elsa Studio in a browser tab (`Workflows.Elsa.Manage`); the record window has *Open in the web app* (the page of the record's global search hit). New text key `Open in the web app`.
- `Coworkee:Auth:FrameAncestors`: origins that may frame the account pages of the auth server (default none), so an AirWorks window can show the sign-in page of an embedded web page. Same site only; see [AirWorks](../web/airworks.md#pages-of-the-web-app-embedapp).
- `app.UseCoworkeeSecurityHeaders()` (`Coworkee.Bff`) sends a Content-Security-Policy for the Blazor WebAssembly client (frame-ancestors from `Coworkee:Bff:FrameAncestors`, MudEx file previews from blob and data URLs, hot reload in Development), `nosniff` and a Referrer-Policy; extra sources per directive or an own policy through `Coworkee:Bff:SecurityHeaders`. The template's web host uses it; existing apps add it before `UseStaticFiles` and drop a hand-written policy. Apps with the cloud pickers of the Files module add their hosts. See [Security headers of the web app](../security/authentication.md#security-headers-of-the-web-app).
- `Coworkee:Bff:MaxRequestBodySize` caps what the web host forwards to the API; by default its forwarded routes have no limit and the API checks its own. A hand-written `ConfigureKestrel(k => k.Limits.MaxRequestBodySize = ...)` in the web or AirWorks host is not needed and can go.
- `builder.AddCoworkeeMigrations<TDbContext>(...)` and `host.RunCoworkeeMigrationsAsync()` (`Coworkee.Identity.Setup`) are the migrations host: migrate with retries (`Migrations:Attempts`), seed the development users or the first administrator of a deployment, keep the development users in step, reconcile Keycloak, and the container fix of 0.0.1.32. The template uses it; existing apps replace their hand-written `src/*.Migrations/Program.cs` with it, so later fixes come with the package (`coworkee update` points at it). See [Migrations and seeding](../fundamentals/persistence.md#migrations-and-seeding).
- Chat pictures get a small WebP the server makes (at most 480 px, turned upright, `GET /api/v1/chat/attachments/{id}/thumbnail`, `ChatAttachmentDto.HasThumbnail`); the message list shows it, a click opens the full file.
- Every chat file opens in the MudEx file viewer (`MudExFileDisplay`), also an upload before it is sent. The rule for own pages is on [Files](../modules/files.md#showing-files).
- The policy of `UseCoworkeeSecurityHeaders` allows the CDNs the file viewer loads its viewers from (`Coworkee:Bff:SecurityHeaders:FileViewerCdns`: jsDelivr, esm.sh, unpkg) in `script-src`, `style-src` and `connect-src`, so Word, Excel, maps and the other viewers work out of the box; clear the list for a policy without third-party script. See [Security headers of the web app](../security/authentication.md#security-headers-of-the-web-app).
- Files uploaded to a chat but never sent are deleted after `Coworkee:Chat:UnsentAttachmentLifetime` (default 24 hours, an hourly job).

### Fixes

- The SDKs page described an `sdk/openapi.json` with a snapshot test and an `sdk/typescript` client that the template never had; it now shows them as a recipe for apps that need them.
- `npm run build` of `@coworkee/client` and `@coworkee/airworks` empties `dist` first, so packs no longer carry files of removed sources.
- The built-in themes Coworkee, Forest and Sunset meet WCAG AA on button text in light mode (slightly darker primary or secondary color); the contrast test covers every built-in theme.
- The file viewer never hands a private file to the online Office viewer of Microsoft.
- Files forwarded by the web host keep their own sandbox policy: `UseCoworkeeSecurityHeaders` adds the app policy only to answers without one (before, forwarded files carried both).
- The content endpoints of files, public files, chat files and thumbnails answer `HEAD`, which the image viewer sends first (it got 405).


## 0.0.1.32 (2026-10-17)

### Fixes

- The migrations of a local run crashed at start since 0.0.1.31: they run as Development, whose service validation fails on the MVC services of OData in a host without a web environment. The template builds the container of the migrations with the production defaults; existing apps add `builder.ConfigureContainer(new DefaultServiceProviderFactory());` after `Host.CreateApplicationBuilder(args)` in `src/*.Migrations/Program.cs` (`coworkee update` points at it).

## 0.0.1.31 (2026-10-17)

### Breaking changes

- **Migration needed** (apps with Chat): direct and group chats bring the tables `cw.ChatConversations`, `cw.ChatMembers`, `cw.ChatReactions`, `cw.ChatAttachments` and new columns of `cw.ChatMessages`. Earlier direct messages move into conversations at the next start; what was read stays read.
- **`Coworkee.Chat` depends on `Coworkee.Storage`** (attachments) and references `Coworkee.Notifications` (mention notifications when that module is there).
- **Chat contracts**: `ChatMessageDto.ToUserId` is nullable (empty in groups) and the DTO has new properties (`ConversationId`, `Html`, `Source`, `EditedAt`, `Deleted`, `ReplyTo`, `Reactions`, `Attachments`, `HasEntityMentions`); `ChatReadDto` has `ConversationId`. `IChatApi` gained the conversation members; own implementations add them. New endpoints under `/api/v1/chat/chats`, `/messages` and `/attachments`: regenerate OpenAPI snapshots and SDKs. The plain text endpoints by person stay.
- **`UserAvatar` opens a menu with *Chat* and *Profile*** for other people when the user may chat (`OfferChat`, default `true`); set `OfferChat="false"` where the avatar sits in something that reacts to clicks. New library page `person` at `/people/{id}`.

### New

- Eight more built-in themes, each with light and dark palettes, own fonts, radius and options: Octo, Code, Arctic, Vampire, Solar, Atom, Paper and Aubergine (CLI/spec `theme`, template, Studio gallery). Their text meets WCAG AA contrast. See [Theming](../modules/theming.md#built-in-themes).
- The setup token is easy to find in a local run: the app host gives every service one token and, while the system is not set up, prints it on its console (`coworkee run`), in the api's log and in the Aspire dashboard (*Setup* link with the token on the web resource, *Setup token* property on the api). Coworkee Studio shows it with a copy button on the run card and under *My apps*; `coworkee deploy` names `<APP>_SETUP_TOKEN` when no administrator is set. `/setup?token=...` fills the token in. See [Setup wizard or seed](../security/authentication.md#setup-wizard-or-seed).
- `@coworkee/airworks`: *Inbox* (`coworkee.inbox`, approvals and notifications) replaces `notificationsApp`; *Records* with a record window (`coworkee.record`: fields, history with undo and restore, workflow); the profile is the first tab of *Settings* (`profileApp` is gone, `renderProfile` stays); the API documentation moved into the administration (*Monitoring*). Apps that registered `notificationsApp`, `profileApp` or `apiDocsApp` by name take `defaultApps` or the new names.
- Pages of the web app in AirWorks windows: `embedApp`, `openWebPage`; `CoworkeeLayout` shows only the page with `?embed=1`. `BffOptions.WebAppUrl` (reported as `appUrl` of `/bff/user`) and `BffOptions.FrameAncestors` (lets those origins frame the pages; antiforgery's `X-Frame-Options` is suppressed then); `AddAirWorks` sets both under Aspire.
- Badges on the inbox and chat tiles with AirWorks' `setBadge` (AirWorks 0.5; older versions just show none).
- Chat: group chats (name, add and remove people, leave), formatted messages with the rich text editor (Enter sends), `@` mentions of people (link to the person, notification for members of the chat) and `#` mentions of records from the global search (shown only to readers whose search finds them, otherwise *restricted*), replies, emoji reactions, editing and deleting own messages, files and pictures by button, drag and drop or paste with upload progress (members only, setting `Chat.MaxAttachmentMb`, hook `IChatAttachmentScanner`), read marks per reader, typing indicator and search in a chat. The server sanitizes every message. See [Chat](../modules/chat.md).
- Mini chats: a dock at the bottom right with up to three collapsible chat windows (unread count when minimized, *Open in the chat*, kept per user across reloads, full screen on phones). They open from the chat page, the command palette (**Chat with…**, `@name`), any avatar, the person page, the snackbar of a new message and mention notifications. `ChatDock` opens them from own components.
- `RichTextEditor` takes `Tools` (toolbar) and `Placeholder`.

### Fixes

- A new app run locally showed its setup page instead of signing in with the development users: the migrations project has no launch profile and ran as Production, so `DemoSeed` was skipped. `AddMigrations` passes the app host's environment (`DOTNET_ENVIRONMENT`) to the migrations of a local run.
- The setup page of a system that is already set up goes to the app; a setup tab left open leaves for the app when it gets the focus again or another tab finishes the setup.
- Built-in themes were listed twice when requests seeded them at the same moment (SQL Server and SQLite let the unique index repeat null tenants). Seeding runs once at a time per process and removes such copies (the one an organisation uses stays).

## 0.0.1.30 (2026-10-16)

### New

- The audit log undoes changes of entity sets registered with `AddEntityHistory`: per entry *Undo this change*, *Restore the state before this change*, *Restore record* (soft delete) and *Open record history*, through the history preview and restore. `EntityHistoryRestoreRequest` has a `Mode` (`After`, `Before`, `Undo`), the preview marks fields a later entry changed (`ChangedLater`), and `GET /api/v1/history` lists the readable sets. `IEntityHistoryApi` has `GetSetsAsync` (own implementations add it).

## 0.0.1.29 (2026-10-16)

### New

- Workflow state as a server-side filter: every OData set whose entity has a workflow gets the virtual properties `WorkflowState` and `WorkflowAwaitsMe` for `$filter` and `$orderby` (a tenant-filtered subquery, or the `MirrorTo` column) and a facet `WorkflowState` with the states of the definition and *Awaiting my approval*; both need `Workflows.View`. `CoworkeeWorkflowColumn` for `CoworkeeDataTable` filters, sorts and groups by it; `WorkflowState<T>.WithColor(...)` colors a state. Replace `TemplateColumn` + `CoworkeeWorkflowActions` with `<CoworkeeWorkflowColumn T="..." EntityType="..." />`.
- OData sets can carry computed properties of other modules (`IODataComputedPropertySource`, `ODataComputedProperty`): bound into `$filter`/`$orderby`, never serialized, optional facet. The library configures the OData route itself now instead of Nextended's `AddODataAuto`.

### Fixes

- `SyncDevelopmentUsersAsync()` runs for the migrations of a local Aspire run: the migrations project has no launch profile and ran as Production, so the sync never happened there. `AddMigrations` sets `Coworkee:Identity:SyncDevelopmentUsers` in local development runs; the sync runs in Development or with that setting.
- `SyncDevelopmentUsersAsync()` also gives seed users the roles and seeded roles the permissions added to the seed since (Development only, nothing is removed), so a database set up earlier picks up e.g. a new role of a demo user and new workflow permissions of a demo role.

## 0.0.1.28 (2026-10-16)

### Breaking changes

- **Migration needed** (apps with Reporting): new table `cw.DashboardReports`.
- **`IReportsApi`** gained `GetDashboardAsync` and `SetDashboardAsync`; own implementations add them. New endpoints under `/api/v1/reports/dashboard`: regenerate OpenAPI snapshots and SDKs.
- **`AddCommandPaletteEntitySet` and `CommandPaletteEntitySet<T>` are removed**: the command palette finds records through the new global search of the server. Register the set next to its OData set, e.g. `services.AddGlobalSearch<Product>(s => s.Fields(p => p.Name, p => p.Barcode).Page("/catalog/products"))` (`coworkee update` points at the old calls).
- New endpoints `/api/v1/search`, `/api/v1/search/stream` and `/api/v1/search/providers`: regenerate OpenAPI snapshots and SDKs.
- **`ICoworkeeApi`** gained `GetMailTemplateHistoryAsync`; own implementations add it.
- **MudBlazor.Extensions 9.11.4 and MudExRichTextEditor 9.5.5**: apps that pin MudBlazor.Extensions themselves move to 9.11.4.

### New

- A report as dashboard: every user can make a report their dashboard, holders of the new permission `Reports.Dashboard` the organisation's default; the user's choice wins. `ReportDashboard` shows it live and falls back to the app's own dashboard. The template's dashboard page uses it, lists *Dashboard* before *Reports* and the sample setup makes *Catalog overview* the organisation's dashboard. See [A report as dashboard](../modules/reporting.md#a-report-as-dashboard).
- **Global search**: one search over users, roles, groups, files, reports, chats and the app's own sets (`AddGlobalSearch<T>` for OData sets, `IGlobalSearchProvider` for anything else, `AddGlobalSearchIndex` for an Elasticsearch alias). Prefix before part, `"exact"`, `users:max` type filters and ids; scores comparable across providers, a timeout per provider, the same permissions, organisation and row rules as the OData lists. The command palette shows the hits group by group as they arrive, `/search?q=` lists all with a filter per type, `GET /api/v1/search/stream` streams JSON lines through the BFF, and the MCP tool `global_search` hands them to AI clients. See [Global search](../web/global-search.md).
- The files page opens the preview of `?file={id}`.
- Template samples: brands, products and documents are in the global search.
- `coworkee module add` and `coworkee entity add` register generated entities with text properties in the global search (`AddGlobalSearch<T>` with those fields and the list page).
- **Rich text editor setting**: `Editors.RichTextEditor` (TipTap, the default, or Quill) picks the engine of every rich text editor of the library; `RichTextEditor` brings the same choice to own pages. Mail placeholders work as mentions in both. See [Mailing](../modules/mailing.md#editing-a-template).
- **Mail template editor**: the editor fills the window, a preview sheet follows every change (desktop or phone width, light or dark mail client, inbox line), version history with a line diff and restore (`GET /api/v1/mail/templates/{name}/{culture}/history`), a guard against leaving unsaved changes, language chips next to the title and a searchable placeholder list.
- **Workflow designer**: `Coworkee.Workflows.Elsa.Studio` hosts Elsa Studio as an app of its own that signs in at the auth server (permission `Workflows.Elsa.Manage`) and works with the Elsa API of the api; `app.AddElsaStudio<T>()` (or `AddProjects()` for `*_ElsaStudio`) wires the client, the API address and the designer link, `coworkee deploy --without elsastudio` leaves it out. Template option `elsaStudio` (`--elsa-studio`). See [Elsa Studio](../modules/workflows-elsa.md#elsa-studio).

### Fixes

- Dialogs and side sheets of the library (import wizard, campaign wizard, theme, logo, code editor, API key, workflow comment) carry the initial class of MudBlazor.Extensions, so they show up only at their final position instead of flashing in the middle first. Own dialogs opened with `ShowExAsync` or `ShowSideSheetAsync` set `Class="@MudExCss.Classes.Dialog.Initial"` on their `MudDialog`.
- The approvals inbox shows title, details and deadline of an approval on lines of their own.
- Apps with `Coworkee.Workflows.Elsa` keep the property names of their validation errors (`Brand.Name`); the Elsa API (FastEndpoints) had switched FluentValidation to camelCase for every validator (`brand.Name`).
- Elsa's endpoints (`/api/elsa/...`) no longer land in the app's OpenAPI document: regenerate OpenAPI snapshots and SDKs of apps with `Coworkee.Workflows.Elsa`.


## 0.0.1.27 (2026-10-16)

### Fixes

- Links to addresses of the server (e.g. *Sign in* at the end of the setup, `/bff/login`) load from the server again; since the library pages have a catch-all route, the app showed *Not found.* for them. Nothing to change in apps.

## 0.0.1.26 (2026-10-16)

### Breaking changes

- **`ICoworkeeApi`** gained `GetSystemStatusAsync`; own implementations add it.
- **Library pages under their own prefix**: admin pages of the library moved from `/admin/...` to `/cw/admin/...` (`CoworkeeClientOptions.PagePrefix`, `""` keeps the old addresses); old addresses go on to the new ones. The library pages have no `@page` routes any more, one catch-all page (`/{*Path}`) renders them: an app with its own catch-all page gets an ambiguous route. Apps can replace or turn off pages by key (`options.Pages`), see [Replacing components](../ui/customizing.md#pages-of-the-library).
- **Deployments take the app host's tools along**: a published app host now deploys Keycloak, Grafana, WebDataStudio, LibreTranslate and AspireUI too. Apps from an older template copy three things from a new one: in `Migrations/Program.cs` the seed of `InitialAdmin.From(configuration)` (with `DemoSeed.ConfigureDeployment`) and `ReconcileKeycloakRealmAsync()`, in `ServiceDefaults/Extensions.cs` the Grafana exporter per signal with `GRAFANA_OTLP_PROTOCOL`, and in `AppHost.cs` `app.Deploys(...)` for Ollama and `aspireUi.WithCoworkee(app)` for AspireUI. `KeycloakRealm` moved to `Coworkee.Contracts.Identity`.
- **Migration needed**: new tables `cw.PushSubscriptions` (Notifications), `cw.DataTransferJobs` and `cw.ImportProfiles` (OData, so every app). Workflows and Webhooks bring their own tables when an app adds them.
- **`ICoworkeeApi`** gained `AddMailTemplateLanguageAsync`, `GetPushSettingsAsync`, `SavePushSubscriptionAsync` and `DeletePushSubscriptionAsync`; own implementations add them.
- **`Notification`** derives from `AggregateRoot` now (it raises `NotificationCreated` while push is configured). No schema change from that.
- **`IODataClient.ExportAsync` and `ImportAsync` removed**: use `IDataTransferApi` (export of the current view in three formats, the import wizard). Own `IODataClient` fakes drop the two methods.
- **`ODataImportRegistration`** has `Create`, `Update` and `Delete` instead of `Send`; `AddODataImport` takes `(Guid? id, row) => command` and an optional delete command for updates and undo.
- **`CoworkeeODataModule` depends on `CoworkeeBackgroundJobsModule`**: imports and large exports run as jobs. Apps from the template have it already (mailing); test hosts set `Coworkee:Jobs:ConnectionStringName` and create their tables before `UseCoworkee()`.
- The *Import* button of `CoworkeeDataTable` opens the import wizard instead of uploading an Excel file at once; Excel, CSV and JSON exports of OData sets come from the server with the visible columns.
- Phone layout: apps add `viewport-fit=cover` to the viewport tag of `App.razor` (`coworkee update` does it).
- New endpoints (push, mail template languages, import and export, record history, workflows, webhooks): regenerate OpenAPI snapshots and SDKs.

`coworkee update` knows all of these (upgrade rules of 0.0.1.26).

### New

- Template samples: the command palette offers *New product* (opens the dialog through `/catalog/products?new=true`) and finds products by name or barcode.
- **Webhooks: rotate secret**: a new secret shown once, the old one signs next to it for `Coworkee:Webhooks:SecretGracePeriod` (24 h), see [Webhooks](../modules/webhooks.md). Two new columns on `cw.WebhookSubscriptions` (apps with webhooks need a migration).
- **Workflow chips in tables** load the states of a page in one request (`POST /api/v1/workflows/{entityType}/states`, `IWorkflowApi.GetStatesAsync`) instead of one per row; own `IWorkflowApi` implementations add the method.
- **Range sliders in column filters**: *between* on number and date columns slides between the smallest and largest value the server reports; a column with a date or number range facet (e.g. the demo's order date) shows that facet's histogram and slider instead of a check box per bucket.
- **System status** page for the system organisation (`/cw/admin/system-status`): versions, database and pending migrations, outbox, background jobs with the last failures, mail, realtime, Redis, files, translation and AI; modules and apps add cards with `ISystemStatusContributor`, see [Admin UI](../features/blazor-ui.md#system-status).
- **Workflows and approvals** (`Coworkee.Workflows`, optional): states and guarded transitions per entity type, approvals by roles or users with deadline, reminder and escalation, a history, the components `CoworkeeWorkflow`, `CoworkeeWorkflowActions` and `CoworkeeWorkflowTimeline` and the page *Approvals*, see [Workflows and approvals](../modules/workflows.md).
- **Elsa workflows** (`Coworkee.Workflows.Elsa`, optional): Elsa Workflows 3 in the API with Coworkee activities and triggers, see [Elsa workflows](../modules/workflows-elsa.md).
- **Webhooks** (`Coworkee.Webhooks`, optional): endpoints per organisation get signed events (Standard Webhooks style) about changes of opted-in entity sets, workflow transitions and the app's own events, shaped by what the endpoint's owner may read; retries with backoff, switch-off after repeated failures, delivery log, test events and redelivery on `/admin/webhooks`, SSRF protection. See [Webhooks](../modules/webhooks.md).
- **Import wizard** per entity set: CSV, Excel and JSON, detected encoding, separator and header, column mapping with suggestions and saved mappings, conversion with the file's language, preview with the validation of the commands, add, update by key or both, dry run, background job with live progress, file of the failed rows and undo of the last import, see [Import and export](../web/import-export.md). **Admin page** *Import and export* (`/admin/data-transfer`, permission `DataTransfer.Use`; grant it to the roles that should see it). **Exports** of the current view as Excel, CSV or JSON (`format`, `columns`); more than `Coworkee:OData:BackgroundExportRows` rows (10 000) run as a job with a download notice.
- **Record history and restore** (`AddEntityHistory`, `History="true"` on `CoworkeeDataTable`, `CoworkeeEntityHistory`): timeline with word diff, restore of a state or a single field with preview, deleted records of `ISoftDelete` sets come back, see [Auditing](../modules/auditing.md#record-history-and-restore).
- **Command palette** (Ctrl+K): pages, records, actions and the assistant as fallback, extensible with `AddCommandPaletteProvider`, see [Command palette](../ui/command-palette.md).
- **Phone layout** of the Blazor shell and the sign-in pages: overflow menu in the app bar, navigation as overlay, full-screen edit sheets, facet menus as bottom sheets, sticky row actions, 44 px touch targets and safe areas, see [Phones, installable app and push](../ui/phones-and-pwa.md).
- **Installable app**: `<Coworkee.Bff.Pwa.CoworkeePwa />` in the head of `App.razor` links the web manifest in the theme's colours; `Coworkee.Bff` serves manifest, service worker (it keeps only the offline page), icon and offline page; update and install prompts in the app.
- **Web Push** for the notifications: `options.UsePush()` in Aspire, or `Coworkee:Notifications:Push:PublicKey`/`PrivateKey`; users switch it on per device on the notifications page.
- **Languages of mail templates**: *Add language* on Administration > Mail templates adds a variant for a language switched on later, copied or machine translated (texts only, tags and placeholders kept), and removes it again, see [Mailing](../modules/mailing.md#languages-of-a-template). A mail in a language without a variant uses the default language (organisation, system, Languages page) before English (`IDefaultLanguage`); machine translation is available to other modules as `IMachineTranslator`.
- **Deployment**: the app host publishes for Docker Compose, Azure Container Apps or Kubernetes (public addresses, token certificates, setup token, the first administrator and the mail server as parameters, stable volumes, fixed ports); the tools of the app host (Keycloak with its realm, Grafana with the app's dashboards, WebDataStudio, LibreTranslate, Ollama, AspireUI) go along with volumes and public addresses, each one can be left out (`DeployTool`, `coworkee deploy --without`), Mailpit only with `--with mailpit`; `coworkee deploy compose|azure|k8s` asks for the administrator and the mail server and lists every address and the sign-in at the end; Coworkee Studio offers *Deploy* after creating an app; token certificates can come as Base64 from a secret. Only services that process jobs create the Hangfire schema. See [Deployment](../hosting/deployment.md).
- **CLI**: `coworkee add`/`remove` turn template options on or off in an existing app (merged into your files, conflicts as `.rej`, options kept in `.coworkee/app.json`), `coworkee update` applies the upgrade rules of the versions in between, `coworkee db reset|seed|backup|restore`, `coworkee entity import --from db|openapi|csv`, six starter specs (`coworkee specs list|show`, `coworkee new --template-spec`), options `--workflows`, `--elsa`, `--webhooks` and `--pwa` (on by default). MCP tools `add_option` and `import_entities`. See [CLI](../getting-started/cli.md) and [Starter specs](../getting-started/gallery.md).
- **Studio**: open an existing app and change it, *My apps* (start, stop, links), *Start from a template*, entity diagram (drag, draw references, auto layout, PNG export) and entity import with a preview.
- **Template**: sample products are soft deleted and, with auditing, show their history and come back; the dashboard works on SQLite (it returned 500 there); demo users are seeded only in Development, migrations wait for the database.
- **`coworkee doctor`** compares versions inside an app: dotnet-ef with EF Core, Aspire CLI with the app host's Aspire SDK, coworkee with `CoworkeeVersion`, and finds ports of the launch profiles in use, each with a fix.
- **Development users stay in step**: `SyncDevelopmentUsersAsync()` (Development only) adds seed users and roles a database set up earlier lacks and gives seed users their seeded password again; the template's migrations host calls it after `SeedCoworkeeIdentityAsync()`, so changes to `DemoUsers.cs` reach an existing database.

## 0.0.1.25 (2026-10-15)

Fixes only: the loading screen script is its own file, so a strict CSP runs it, and app pages are sent with `Cache-Control: no-cache, no-store`. Nothing to change in apps.

## 0.0.1.24 (2026-10-15)

### Breaking changes

- **`ClientEntityIndicator` removed**: every data table of a mirrored set shows the `ClientEntitySwitch` in its tool bar (added by `AddCoworkeeClientEntities`). Delete the `<ClientEntityIndicator>` lines and an own *Compare* button from your pages.
- **`ODataPicker.Margin`** (and `OptionalODataPicker.Margin`) is `Margin?` now: unset, the picker follows the density of the theme. Code that reads the value as `Margin` adds `?? Margin.Dense`.
- **`CliOption`** (Coworkee.Cli.Spec) gained the constructor parameter `DependsOn`, `OptionDependency` gained `Or`: source compatible, binary incompatible for tools compiled against an older Coworkee.Cli.Spec.
- **`LoadingScreenDto`** gained the positional parameter `SignedIn`; regenerate OpenAPI snapshots and SDKs.
- **Enums in every `MudExObjectEdit`** render with the `EnumEditor` (localized labels from `EnumLabels`, `[Flags]` as multi select of the single-bit members) and nullable enums with the clearable `NullableEnumEditor`. A meta's `RenderWith` still wins.
- **`--sign-in-media` with the layout `Card`** is ignored (not passed, not copied) unless `--loading-screen SignInMedia` shows it behind the loading screen.

### New

- **Loading screen** in the theme's colours with the real download progress, a friendly error state when the start fails, and the user's colour mode, theme and language, see [Theming](../modules/theming.md#loading-screen). **Every app adds one line** as the first line of `<body>` in `MyApp.Web/App.razor`: `<Coworkee.Bff.CoworkeeLoadingScreen Logo="coworkee-icon.svg" />`. Its background (`Animated`, `SignInMedia`, `Plain`) is set on the *Sign-in page* card, with `options.SignIn.LoadingScreen` in Aspire or `--loading-screen` in the CLI. The page is now sent with `Cache-Control: no-cache, no-store`; the logo comes from `/bff/loading-screen/logo`, the script from `/bff/loading-screen/script.js` (no inline script, so apps with a strict Content-Security-Policy keep working).
- **Public files**: managers make a file public (`PUT /api/v1/files/{id}/public`, file manager bar, preview); anyone loads it from `GET /api/v1/files/public/{id}/{name}`, e.g. as sign-in or loading screen media, picked with *Choose from files*. **The model gained `StoredFile.IsPublic`: apps with the Files module add a migration.**
- **Page mode of data tables**: `CoworkeeDataTable.PageMode` (`Pager`, `EndlessScroll`) and the setting `DataTable.DefaultPageMode` (global and per user), see [Data table](../ui/data-table.md).
- **Client entity switch** in the tool bar of mirrored tables: search in the browser or on the server, sync state as a ring, *Compare and choose the faster* picks the faster side; the choice is kept per user.
- `ImageDataUrlEdit` uploads with `MudExUploadEdit`; enums get the `EnumEditor` everywhere (see Breaking changes).
- The texts of the MudBlazor.Extensions components the library shows (upload field, style and cron editors, file manager, file preview) ship in all languages; their stored machine translations are replaced at the next start.
- CLI and Studio: options that need another one (`--airworks-packages` without `--airworks`, `--ai-provider`, `--ai-model` and `--ai-endpoint` without `--ai`, `--backup` off Postgres, `--sign-in-media` with the layout `Card` unless the loading screen shows it, `--sign-in-media-side` without a media) are no longer passed to the template; the CLI warns (`coworkee spec validate` too) and the Studio hides their cards. Sign-in media of a `Card` layout is therefore not copied into the app any more. New `coworkee spec show` and a spec from the Studio that lists every library module with `true`/`false`; `coworkee options` prints `Needs:` and the websites of the products an option brings, the Studio cards show icons and open buttons, see [CLI](../getting-started/cli.md#options).

## 0.0.1.23 and earlier

### Breaking changes

- **`IMailSender`**: the interface now requires the six-parameter `QueueAsync(to, template, model, culture, campaignId, cancellationToken)`. The five-parameter overload is a default method that passes `null` as the campaign. Own implementations (test doubles, wrappers) implement the six-parameter method; callers are unchanged.
- **`IMailTemplateRenderer`**: gained `RenderContentAsync(content, layout, model, cancellationToken)`, which renders with an already resolved layout (the campaign job uses it to resolve template and layout once per run). Own implementations add the method; callers are unchanged.
- **Positional records gained parameters**: `MailTemplateSummaryDto` (`IsCustom`, `Description`), `MailTemplateDto` (`IsCustom`) and `OutgoingMailDto` (`CampaignId`). Code that constructs or deconstructs them positionally, and generated clients, need the new parameters. Regenerate OpenAPI snapshots and SDKs.
- **Removed with the MudEx 9.11.3 adoption**: `ChipListEditor`, `CronEditor`, `CronSchedule` and `SettingsFormRules.WrapInColumns`. Lists of strings render as `MudExTagField<string>` and `[Cron]` renders `MudExCronEdit`; use those directly.

### New

- AirWorks client: chat, reports with their designer, assistant, the administration apps (`adminApps`) and realtime, see [AirWorks client](../web/airworks.md). Generated apps take `@coworkee/client` and `@coworkee/airworks` from the tarballs inside the template; every release also publishes them to npm (`--airworks-packages npm`). `coworkee new --template-source` adds the local package folder to the app's `nuget.config`. Apps made with the first AirWorks version: add `...adminApps` to `ClientApp/src/main.ts` and, for the file preview, the MudEx hosting of the template (`mudex-webcomponents`, `vite.config.ts`, `.dat` content type in `Program.cs`).
- Mail campaigns with recipient presets, saved queries and manual selection, scheduled sending and an unsubscribe confirmation page, see [Mailing](../modules/mailing.md).
- Own mail templates with a visual and a source editor, and a Monaco based `CodeEditor` component.
- Entity model changes for campaigns, recipient lists and own templates: add a migration to your app.
