# CMS pages

`Coworkee.Cms` (server) and `Coworkee.Client.Blazor.Cms` (client) add pages that administrators write in Markdown or HTML: an imprint, a privacy page, help, a landing page. Every save is a version, a page can have a translation per language, access is open to everyone, to signed-in users, to roles or to groups, a page can be limited to networks and domains, it shows with or without the app's layout, HTML pages can hold the app's [web components](../web/web-components.md), and pages become entries of the navigation, the header and a footer. The server renders and sanitizes; the browser only shows the result.

## Setup

```csharp
// API: tables, endpoints, the permission Cms.Manage, the OData set CmsPages and live updates
[DependsOn(typeof(CoworkeeCmsModule))]
public sealed class MyAppDatabaseModule : CoworkeeModule;
```

```csharp
// WebAssembly client: the page view under /pages, the admin pages, navigation and header entries, the footer links
builder.Services.AddCoworkeeCms(baseAddress);
```

Add `typeof(Coworkee.Client.Blazor.Cms.CmsOptions).Assembly` to the router's `AdditionalAssemblies` (in `Routes.razor` and in `AddAdditionalAssemblies` of the web host) and create a migration for the tables `cw.CmsPages` and `cw.CmsPageVersions`. The template does all of this with the option `--cms` (off by default); in an existing app `coworkee add cms` merges the same lines and adds the migration `AddCms`. Administrators get the permission through the system role *Admin*; give `Cms.Manage` to other roles that should edit pages.

## Options

```csharp
builder.Services.AddCoworkeeCms(baseAddress, cms => cms.BasePath = "content");   // pages at /content/{slug}
```

| Option | Default | |
|---|---|---|
| `CmsOptions.BasePath` | `pages` | where pages live, without slashes: a page opens at `/{BasePath}/{slug}`. An app that needs `/pages` for something else hosts them elsewhere; links of navigation, header, footer and the admin list follow. |

The page view is a library page with a catch-all route (`{*Slug}`), registered under the key `cms-page`; the admin pages are `cms-pages` (list), `cms-page-new` and `cms-page-edit` and live under the [admin prefix](../ui/customizing.md#pages-of-the-library) (`/cw/admin/pages`). `options.Pages.Replace(...)` and `Disable(...)` of `AddCoworkeeClient` work with these keys like with every library page.

## Writing pages

*Administration → User interface → Pages* (`Cms.Manage`) lists the pages of the tenant in a data table (search, filters, sorting, export) with title, address, access, format, footer, version and last change; it updates live when another administrator saves.

![The Pages admin list with title, address, access, format and footer columns](../assets/screenshots/cms-pages-light.webp){ .shot loading=lazy }

The editor has:

- **Title** and **Address** (the slug): lower-case letters, digits and hyphens, a slash between parts, e.g. `help/getting-started` (`^[a-z0-9]+(-[a-z0-9]+)*(/[a-z0-9]+(-[a-z0-9]+)*)*$`, at most 200 characters). A new page suggests the address from the title. The address is unique per tenant.
- **Format** (`Markdown` or `Html`) and the **content** (at most 200,000 characters), with a live preview rendered by the server. HTML pages use the page editor with the modes **Visual** and **Source**, the same editor as [mail templates](mailing.md#editing-a-template) (`MailBodyEditor` without placeholders) in layout mode: the visual mode keeps containers (`div`, `section`, `header`, `footer`, `nav`, `main`, `article`, `aside`, `figure`, `blockquote`), lists and inline elements with their classes, `role`, `aria-*` and other attributes, so a designed page shows its structure and every text in it stays editable, and saving after a text change writes the same elements in the same order back. It shows the content with the page's styles (`cw-cms-content` and the app's CSS). Web components, tables, forms, scripts, event handlers and an element that holds text and blocks side by side stay protected chips; a page that would be a single chip opens in Source with a hint. The toolbar's list buttons work on kept lists too (the same button takes an item out of the list, the other one switches between `ul` and `ol` and keeps the list's attributes), and the link button edits or removes the address of a kept link and keeps its other attributes. Not kept: the formatting whitespace between tags (indentation and line breaks between elements go at the first visual save; elements, attributes and order stay); tables and images with a `data:` address always stay chips. The visual mode always runs on TipTap here, also when the setting *Rich text editor* (`Editors.RichTextEditor`) chooses Quill, which has no nested containers. Markdown pages are edited as source in the code editor. With web components in the app, *Insert web component* adds one at the cursor, see [below](#web-components-on-pages).
- **Access**, with the role list and the group picker for *Selected roles* and *Selected groups* (at most 100 each; a chosen role the administrator cannot read, without `Roles.View` or deleted, shows as *Unknown role* and can still be taken away). Every save sends it (`SaveCmsPageRequest.Access`); a request without it answers `400` (*Choose who may open the page.*), so an update that leaves it out never widens a restricted page.
- **Only from**: *Allowed IP ranges* and *Allowed domains*, one per line; empty fields restrict nothing, see [below](#allowed-ip-ranges-and-domains).
- **Placement**: an icon for the page list from the icon picker (stored as its SVG, up to 4,000 characters), or typed: the name of a Material icon (`HelpOutline` for the outlined one, `Filled.Help` for another style), font icon classes (`fas fa-circle-question`) or plain SVG shapes, as in the navigation. Other markup is refused with `400`; a single word that names no Material icon shows the default icon instead of a blank, *Show with app bar, navigation and footer*, *Full width* (see [below](#without-layout)), *Link in the footer* and its *Position in the footer* (lower numbers first).
- **Language** (shown when more than one language is switched on, or the page has translations): *Default* edits the page's own title and content, which every language without a translation shows; each other language edits its translation, see [Languages](#languages).
- **Versions**: newest first with author and time; a click previews one with its translations, *Restore* saves its title, format, source and translations as a new version (access and placement stay). All versions stay.

Every save writes a version and the sanitized HTML. When someone else saved the page meanwhile, the editor says *This page was changed by someone else.* with *Load newest*; the save itself answers `409 Conflict` (`SaveCmsPageRequest.ExpectedVersion`, `RestoreCmsPageVersionCommand.ExpectedVersion`), so nobody overwrites a newer version unseen; of two saves in the same instant the later one gets the same `409`. Every message of a refused save is a text of the library and shows in the user's language. Leaving with unsaved changes asks first, also through *Pages* at the top left (back to the list), and restoring a version then says that they are lost. Deleting a page deletes its versions.

![The versions list with author and time and the preview of an older version](../assets/screenshots/cms-versions-light.webp){ .shot loading=lazy }

## Languages

A page has its own title and content, the *default*, and optionally a translation per language: title and content in that language, in the page's format, rendered and sanitized like the page (`SaveCmsPageRequest.Translations`, `CmsPageTranslationDto`, at most 50). The editor's *Language* picker offers the languages switched on in the app (*Administration → Languages*) and those the page already has a translation for; a check marks the translated ones. A new translation starts empty with the default title as hint; a translation without a title shows the default title with its own content, one without content its own title over the default content. Emptying title and content, or *Remove translation*, removes it on the next save.

Visitors get the page in the language of the request (`Accept-Language`; the app sends the language the user chose): the translation of that culture, else that of its neutral culture (`de-AT`, then `de`), else the default content. A translation of `de-AT` is no fallback for `de`. `CmsPageViewDto.Culture` names the translation shown (null: the default), and the page view sets it as `lang` of the page. The navigation, the header and the footer list the title in the same language. Switching the language in the app (its menu, or a [`cw-language-switch`](../web/web-components.md#library-components) on a page) loads the open page again in the new language, so a public page with a language switch shows one language at a time.

Translations are stored as JSON with the page (`cw.CmsPages.Translations`) and with every version (`cw.CmsPageVersions.Translations`, without HTML); an update that leaves `Translations` out (`null`, an older client or a tool) keeps them, an empty list removes them. A change of format renders the kept translations again.

## Access rules

| `CmsAccess` | Text | Who may open the page |
|---|---|---|
| `Anonymous` | Everyone, also signed out | every visitor, signed in or not |
| `SignedIn` | Everyone signed in | every signed-in user of the tenant (the default) |
| `Roles` | Selected roles | holders of one of `RoleIds` |
| `Groups` | Selected groups | users whose active groups (`IGroupScope.ActiveAsync`: the groups they are members of and those below them, narrowed by their group selection) include one of `GroupIds`, the same rule as [report sharing](reporting.md#sharing-and-permissions) |

`CmsAccessService.VisibleAsync` applies the rule to every visitor read: the page by address and the list of visible pages. A page that is missing and one the caller may not open both answer `404`, never `403`, so the existence of a page does not leak.

Signed out there is no tenant, so the tenant filter would hide every page. The visitor reads then ignore the tenant filter and keep only `Anonymous` pages of active tenants. That is why the address of an `Anonymous` page must be unique across tenants: saving one whose address another tenant already uses for everyone fails with *A page of another tenant already uses this address for everybody.* Pages with other access may share an address with another tenant's page; each tenant sees its own.

In the client, a signed-out visitor who opens a page he may not see (or one that does not exist) goes to the sign-in, with the page as return address; signed in, he sees *Not found.*. `CmsPageView` is marked `[AllowAnonymous]`, so with `CoworkeeClientOptions.AllowAnonymous = false` the shell still lets signed-out visitors open public pages (see [Registration and sign-in rules](../security/registration.md)).

## Without layout

With *Show with app bar, navigation and footer* off (`WithLayout = false`) the page view calls `LayoutState.SetBare(true)`: `CoworkeeLayout` shows only the page, no app bar, navigation, footer or assistant, as with `?embed=1`. Opened directly (`[LayoutAfterLoad]`), the layout shows only the page until it loaded, so a page without layout never starts the app bar, navigation and their loads (a page that fails to load brings the layout back with the error and *Try again*); signed out, the layout asks nothing that needs a sign-in. Going to another page restores the layout. See [Client and layout](../ui/client.md#embedded-pages). In the navigation, an entry of such a page opens in a new tab by default (`CmsVisiblePageDto.WithLayout`); turning the layout on or off moves its entries along at once, see [How an entry opens](../ui/client.md#how-an-entry-opens).

*Full width* (`FullWidth`, off by default) drops the readable column of about 860 pixels and its padding: the content uses the whole width the layout gives it, with or without the app's layout, for a map, a wide table or a dashboard of web components. Like the layout it is part of the page, not of a version: a restore keeps it, and so does an update that leaves it out (`null`, an older client or a tool).

Such a standalone page can replace a page of another site: a tracking page with a `cw-data-table`, opened from the customer's own site under a domain of its own (*Allowed domains*), shows nothing of the app but its content and its components.

## Allowed IP ranges and domains

*Only from* in the editor limits a page to networks and host names (`SaveCmsPageRequest.AllowedIpRanges`, `AllowedDomains`, at most 50 each):

- **Allowed IP ranges**: addresses or CIDR ranges (`203.0.113.0/24`, `2001:db8::/32`), the client address found behind trusted proxies;
- **Allowed domains**: plain host names (`tracking.example.com`), lower case, no scheme, path or port.

A visitor outside them gets `404` for the page, and the page is left out of the navigation, the header and the footer, exactly as if it did not exist. Both lists must match when both are set; empty lists restrict nothing. The admin pages and endpoints ignore the restrictions, so editors still find the page. An update that leaves a list out (`null`, e.g. an older client or a tool) keeps it, an empty list removes it. Domains place a page, IP ranges protect it: see [IP and domain restrictions](../security/ip-and-domain-restrictions.md).

![The access section of the page editor with Only from: allowed IP ranges and allowed domains, light](../assets/screenshots/cms-page-restrictions-light.webp){ .shot loading=lazy }

## Web components on pages

HTML pages keep the tags of the app's registered [web components](../web/web-components.md), with the attributes each one declares (plus `group` and `class`), and the page view renders them as the real components in their place, also inside other elements:

```html
<h2>Our products</h2>
<div class="cols">
  <cw-data-table set="Products" columns="Name,Price" group="shop"></cw-data-table>
  <cw-record set="Products" fields="Name,Price,Description" group="shop"></cw-record>
</div>
```

*Insert web component* (shown when the API serves components) opens a dialog with the component picker, its description, the attribute form of the [developer portal](../web/web-components.md#the-developer-portal-page) and the resulting HTML, and inserts the plain tag at the cursor: in Source as text, in Visual as a protected chip. The set and columns of the data components are picked from the sets the user may read (see [the developer portal page](../web/web-components.md#the-developer-portal-page)). A click on a component's chip in Visual opens the same dialog with its attributes; *Apply* rewrites its attributes in that tag and keeps the others (class, id, style, data-*), its children and end tag (`MailBodyEditor.EditChip`). The preview of the editor renders the components live.

![The page editor with a web component chip in the visual mode and the live preview of the components, dark](../assets/screenshots/web-components-cms-editor-dark.webp){ .shot loading=lazy }

Inside the app the components use the app's sign-in (no popup, no publishable key) and its realtime connection, and read with the visitor's permissions; a signed-out visitor sees what anonymous components show and *Sign in* leads to the app's sign-in. A component that asks for the [captcha](../web/web-components.md#anonymous-use) gets the same dialog and proof-of-work solver as on other sites, in the app's texts, language and light or dark mode. The web client turns it on with a reference to `MyApp.Widgets.Components`:

```csharp
builder.Services.AddCoworkeeCms(baseAddress);
builder.Services.AddCoworkeeCmsWidgets(baseAddress, WidgetCatalog.Register);
```

The template does this when both options `cms` and `widgets` are on. Without it pages render as before. A component whose attribute cannot be read renders without that attribute, and one that fails is left out; editors (`Cms.Manage`) see a line saying which. HTML pages render from their source with the components registered now, so a component registered later shows on pages saved before without another save.

![A CMS page with web components rendered inside the app, light](../assets/screenshots/web-components-cms-page-light.webp){ .shot loading=lazy }

## Navigation, header and footer

`CmsNavigationTargets` is an `INavigationTargetProvider` of kind `page`: the [navigation editor](../ui/client.md#navigation-editor) and the header page offer every page as an entry (`page:<id>`), labelled with its access text. An entry shows only to users who may open the page, and its address follows the slug. Its title and icon do not: the entry shows the fixed page icon and the title the page had when the entry was added; the administrator changes both on the entry itself, renaming the page does not.

![The Add entry menu of the navigation editor listing pages with their access text](../assets/screenshots/cms-nav-add-entry-dark.webp){ .shot loading=lazy }

`CmsFooterContributor` is an `IFooterContributor`: the pages marked *Link in the footer* that the visitor may open, ordered by footer position, then title. Signed out, the footer lists the `Anonymous` pages. The footer belongs to the layout of the library, see [Client and layout](../ui/client.md#footer).

## Live updates

A saved, deleted or re-shared page sends the payload-free signal `CmsTopics.Changed` (`tenant:cms-pages`) to every signed-in user of the tenant; open pages, navigation, header and footer reload and drop what the user may no longer open. Changed roles or groups (`tenant:permissions`, `global:permissions`) reload them too. The admin list follows `type:CmsPage`, which reaches only holders of `Cms.Manage`. Signed-out visitors are not connected to the realtime hub; they see changes on the next load.

## Styling pages with the app's CSS classes

HTML pages (and raw HTML in Markdown pages) may carry `class`: `<section class="hero">`. Only tokens of letters, digits, `-`, `_` and `:` count (so `md:flex-row` works); other tokens are dropped. The app's stylesheet defines the rules (`.hero { ... }`); the page brings no CSS of its own (`<style>` and `style` values with script addresses are removed). `role` and `aria-*` (`aria-label`, `aria-hidden` ...) stay for accessibility. `id`, `name`, `data-*` and event handlers are removed. Web components keep only their own attributes (and `class`).

## Rendering and sanitizing

The source is stored as it is; on every save (and for the preview) `CmsRenderer.Render(format, content, elements)` turns it into the HTML visitors get. HTML pages are rendered again from their source on every read with the web components registered now (`CmsRenderer.Current`); Markdown pages are served as stored:

1. Markdown goes through Markdig with the advanced extensions (tables, task lists, footnotes and more); HTML inside Markdown is kept, because both formats pass the same sanitizer next. A line break inside a paragraph is standard Markdown: two spaces or a backslash at the end of the line; the page editor keeps both. Text editors that strip trailing spaces on save (a script that sends pages through the API) lose the two spaces; the backslash survives them.
2. `HtmlSanitizer` removes everything that runs or submits: `<script>`, `<iframe>`, `<object>`, `<embed>`, `<form>` and form fields, `on*` event handler attributes, `style` values with `expression(` or `url(javascript:...)`, `javascript:` and `data:` addresses (except `data:image/` in `<img src>`). `id` and `name` attributes go as well, so a page cannot overwrite document properties (DOM clobbering). `class`, `role` and `aria-*` stay on every element, so app CSS can style page content (below); `data-*` goes, so a page cannot feed widgets data. `mailto:` and `tel:` links stay.
3. Registered custom elements (`CustomElementOptions`, filled by `Coworkee.Widgets.Server` from the manifest) stay in HTML pages, never in Markdown, each with its own attributes only. `on*` attributes, `srcdoc` and values starting with `javascript:`, `vbscript:` or `data:` are never kept, also behind control characters; the sanitizer's URL and style rules still apply. Only valid custom element names can be allowed (lower case ASCII with a hyphen, not an SVG or MathML name such as `font-face`), so `script` or `iframe` never pass this way.
4. Links to other sites (an absolute address, `//host`, anything that is not a plain path of this site) get `rel="noopener noreferrer"`.

The client renders only the HTML the server sends; it never renders Markdown or the source. With web components it reads that HTML into markup and component tags; when it cannot read it (a tag it does not know, a raw `<`, nesting deeper than 256 levels) the whole page shows as plain markup without components (fail closed). The source and the rendered HTML are not copied into the audit trail (the versions are the history); the author of a version (`CreatedBy`) is replaced when the user is erased, like every `CreatedBy` column.

## Permissions

| Permission | Allows |
|---|---|
| `Cms.Manage` (`CmsPermissions.Manage`) | the admin pages, every admin endpoint, the OData set `CmsPages` and the realtime topic `type:CmsPage` |

Reading pages needs no permission: the access rule of each page decides. The requests are tools of the [AI assistant](ai.md) as well (deleting a page is not).

## Endpoints

| Endpoint | |
|---|---|
| `GET /api/v1/cms/pages/by-slug/{slug}` | a page as a visitor sees it, in the language of `Accept-Language` (`CmsPageViewDto`: id, slug, title, sanitized HTML, `WithLayout`, version, the culture of the translation shown); also signed out; `404` when missing, not visible or outside its IP ranges and domains |
| `GET /api/v1/cms/pages/visible` | the pages the caller may open from his address and host (`CmsVisiblePageDto`, titles in the language of `Accept-Language`), ordered by footer position and title; also signed out |
| `GET /api/v1/cms/pages` | all pages of the tenant (`CmsPageSummaryDto`), by address |
| `POST /api/v1/cms/pages`, `GET`, `PUT`, `DELETE /api/v1/cms/pages/{id}` | create (version 1), read with source, save as a new version (`409` with a stale `ExpectedVersion`), delete with the versions |
| `GET /api/v1/cms/pages/{id}/versions`, `GET /api/v1/cms/pages/{id}/versions/{number}` | the versions without source, one version with source, HTML and translations |
| `POST /api/v1/cms/pages/{id}/versions/{number}/restore?expectedVersion=` | the version's content as a new version |
| `POST /api/v1/cms/pages/preview` | `{ "format": "Markdown", "content": "..." }` → the sanitized HTML, nothing stored |
| OData `CmsPages` | the admin list (`Cms.Manage`); source, HTML, translations, roles and groups are not part of it |

All but the two visitor reads need `Cms.Manage`. The client wraps them in `ICmsApi`.

## Limits

No drafts or publishing schedule, no address per language (one slug, the content follows the language), no media library (images by address, for example a public link of [Files](files.md)), no menus inside pages, no page builder (the visual mode edits the text of a layout, new sections and cards are written in Source), no comments. HTML is sanitized on every read, a cost that grows with page size and traffic. Signed-out visitors get no live updates.
