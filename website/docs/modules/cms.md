# CMS pages

`Coworkee.Cms` (server) and `Coworkee.Client.Blazor.Cms` (client) add pages that administrators write in Markdown or HTML: an imprint, a privacy page, help, a landing page.

- Every save is a version, and a page can have a translation per language.
- A page is open to everyone, to signed-in users, to roles or to groups. It can also be limited to networks and domains.
- It is shown with or without the app's layout and can have entries in the navigation, the header and a footer.
- HTML pages can contain the app's [web components](../web/web-components.md).

The server renders and sanitizes the pages; the browser only shows the result.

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

Add `typeof(Coworkee.Client.Blazor.Cms.CmsOptions).Assembly` to the router's `AdditionalAssemblies` (in `Routes.razor` and in `AddAdditionalAssemblies` of the web host) and create a migration for the tables `cw.CmsPages` and `cw.CmsPageVersions`. The template does all of this with the option `--cms` (off by default). In an existing app, `coworkee add cms` adds the same lines and the migration `AddCms`.

Administrators get the permission through the system role *Admin*. Give `Cms.Manage` to other roles that should edit pages.

## Options

```csharp
builder.Services.AddCoworkeeCms(baseAddress, cms => cms.BasePath = "content");   // pages at /content/{slug}
```

| Option | Default | |
|---|---|---|
| `CmsOptions.BasePath` | `pages` | the path of the pages, without slashes: a page opens at `/{BasePath}/{slug}`. Change it if your app needs `/pages` for something else; the links in navigation, header, footer and admin list follow. |

The page view is a library page with a catch-all route (`{*Slug}`) and the key `cms-page`. The admin pages have the keys `cms-pages` (list), `cms-page-new` and `cms-page-edit` and live under the [admin prefix](../ui/customizing.md#pages-of-the-library) (`/cw/admin/pages`). You can use these keys with `options.Pages.Replace(...)` and `Disable(...)` of `AddCoworkeeClient`, as for every library page.

## Writing pages

*Administration → User interface → Pages* (`Cms.Manage`) shows the pages of the tenant in a data table (search, filters, sorting, export) with title, address, access, format, footer, version and last change. The table updates live when another administrator saves.

![The Pages admin list with title, address, access, format and footer columns](../assets/screenshots/cms-pages-light.webp){ .shot loading=lazy }

The editor has:

- **Title** and **Address** (the slug). The address consists of lower-case letters, digits and hyphens, with a slash between parts, e.g. `help/getting-started` (`^[a-z0-9]+(-[a-z0-9]+)*(/[a-z0-9]+(-[a-z0-9]+)*)*$`, at most 200 characters). For a new page it is suggested from the title. It is unique per tenant.
- **Format** (`Markdown` or `Html`) and the **content** (at most 200,000 characters), with a live preview rendered by the server. Markdown pages are edited as source in the code editor, HTML pages in the page editor with the modes **Visual** and **Source**, see [below](#the-visual-mode). If the app has web components, *Insert web component* adds one at the cursor, see [below](#web-components-on-pages).
- **Access**, with the role list and the group picker for *Selected roles* and *Selected groups* (at most 100 each). A chosen role that the administrator cannot read, because it was deleted or `Roles.View` is missing, appears as *Unknown role* and can still be removed. Every save sends the access (`SaveCmsPageRequest.Access`). A request without it answers `400` (*Choose who may open the page.*), so an update can never open up a restricted page by leaving it out.
- **Only from**: *Allowed IP ranges* and *Allowed domains*, one per line. Empty fields restrict nothing, see [below](#allowed-ip-ranges-and-domains).
- **Placement**:
    - An icon for the page list. Pick it in the icon picker (stored as its SVG, up to 4,000 characters) or type it, as in the navigation: the name of a Material icon (`HelpOutline` for the outlined one, `Filled.Help` for another style), font icon classes (`fas fa-circle-question`) or plain SVG shapes. Other markup is refused with `400`. A single word that is not the name of a Material icon shows the default icon.
    - *Show with app bar, navigation and footer* and *Full width* (see [below](#without-layout)).
    - *Link in the footer* and its *Position in the footer* (lower numbers first).
- **Language**, shown when more than one language is switched on or the page has translations. *Default* edits the page's own title and content, which every language without a translation shows. Every other language edits its translation, see [Languages](#languages).
- **Versions**, newest first, with author and time. A click previews a version with its translations. *Restore* saves its title, format, source and translations as a new version; access and placement stay as they are. All versions are kept.

Every save writes a version and the sanitized HTML. If someone else has saved the page in the meantime, the editor says *This page was changed by someone else.* and offers *Load newest*. The save itself answers `409 Conflict` (`SaveCmsPageRequest.ExpectedVersion`, `RestoreCmsPageVersionCommand.ExpectedVersion`), so nobody overwrites a newer version without seeing it. If two people save at the same instant, the later save gets the same `409`. The messages of refused saves are texts of the library and appear in the user's language.

If you leave with unsaved changes, also through *Pages* at the top left (back to the list), the editor asks first. When you restore a version, it warns that they will be lost. Deleting a page also deletes its versions.

![The versions list with author and time and the preview of an older version](../assets/screenshots/cms-versions-light.webp){ .shot loading=lazy }

### The visual mode

HTML pages use the same editor as [mail templates](mailing.md#editing-a-template) (`MailBodyEditor`, here without placeholders), in layout mode. The content appears with the page's styles (`cw-cms-content` and the app's CSS).

- **What you can edit.** The visual mode keeps containers (`div`, `section`, `header`, `footer`, `nav`, `main`, `article`, `aside`, `figure`, `blockquote`), lists and inline elements with their classes, `role`, `aria-*` and other attributes. A designed page therefore shows its structure, and every text in it can be edited. When you save after changing a text, the same elements are written back in the same order.
- **What stays a protected chip.** Web components, tables, forms, scripts, event handlers and elements that contain text and blocks side by side, as well as images with a `data:` address. A page that would be a single chip opens in Source with a hint.
- **Lists and links.** The list buttons of the toolbar also work on kept lists: the same button takes an item out of the list, the other one switches between `ul` and `ol` and keeps the list's attributes. The link button edits or removes the address of a kept link and keeps its other attributes.
- **What is lost.** Indentation and line breaks between elements are removed at the first visual save. Elements, attributes and their order stay.

The visual mode always runs on TipTap here, even if the setting *Rich text editor* (`Editors.RichTextEditor`) is Quill, because Quill has no nested containers.

## Languages

A page has its own title and content, the *default*. For each language it can also have a translation of title and content, in the same format as the page and rendered and sanitized in the same way (`SaveCmsPageRequest.Translations`, `CmsPageTranslationDto`, at most 50).

The editor's *Language* picker offers the languages that are switched on in the app (*Administration → Languages*) and those the page already has a translation for. A check marks the translated ones. A new translation starts empty, with the default title as a hint. If a translation has no title, the default title is shown with its content; if it has no content, its title is shown over the default content. To remove a translation, empty its title and content or choose *Remove translation*; it is gone after the next save.

Visitors get the page in the language of the request (`Accept-Language`; the app sends the language the user chose). The page shows the translation for that culture. If there is none, it shows the one for the neutral culture (for `de-AT` that is `de`), and otherwise the default content. A translation for `de-AT` is not used for `de`. `CmsPageViewDto.Culture` names the translation shown (null for the default), and the page view sets it as `lang` of the page. Navigation, header and footer show the title in the same language.

When the language is switched in the app (in its menu, or with a [`cw-language-switch`](../web/web-components.md#library-components) on a page), the open page is loaded again in the new language. A public page with a language switch therefore shows one language at a time.

Translations are stored as JSON with the page (`cw.CmsPages.Translations`) and with every version (`cw.CmsPageVersions.Translations`, without HTML). An update that leaves `Translations` out (`null`, for example from an older client or a tool) keeps them; an empty list removes them. When the format changes, the kept translations are rendered again.

## Access rules

| `CmsAccess` | Text | Who may open the page |
|---|---|---|
| `Anonymous` | Everyone, also signed out | every visitor, signed in or not |
| `SignedIn` | Everyone signed in | every signed-in user of the tenant (the default) |
| `Roles` | Selected roles | holders of one of `RoleIds` |
| `Groups` | Selected groups | users whose active groups include one of `GroupIds`. Active groups (`IGroupScope.ActiveAsync`) are the groups they are members of and those below them, narrowed by their group selection; [report sharing](reporting.md#sharing-and-permissions) uses the same rule |

`CmsAccessService.VisibleAsync` applies the rule whenever a visitor reads: for a page by its address and for the list of visible pages. A missing page and a page the caller may not open both answer `404`, never `403`, so nobody can find out that a page exists.

A signed-out visitor has no tenant, so the tenant filter would hide every page. For these visitors it is ignored, and only `Anonymous` pages of active tenants are returned. This is why the address of an `Anonymous` page must be unique across tenants. If another tenant already uses the address for everyone, saving fails with *A page of another tenant already uses this address for everybody.* Pages with other access may have the same address as another tenant's page; each tenant sees its own.

If a signed-out visitor opens a page in the client that they may not see or that does not exist, they are sent to the sign-in, with the page as return address. A signed-in user sees *Not found.* in this case. `CmsPageView` is marked `[AllowAnonymous]`, so signed-out visitors can open public pages even with `CoworkeeClientOptions.AllowAnonymous = false` (see [Registration and sign-in rules](../security/registration.md)).

## Without layout

If *Show with app bar, navigation and footer* is off (`WithLayout = false`), the page view calls `LayoutState.SetBare(true)`. `CoworkeeLayout` then shows only the page, without app bar, navigation, footer and assistant, as with `?embed=1`. Going to another page restores the layout. See [Client and layout](../ui/client.md#embedded-pages).

If such a page is opened directly (`[LayoutAfterLoad]`), the layout waits until the page has loaded. App bar and navigation are never started, nor is anything they would load. If the page fails to load, the layout comes back with the error and *Try again*. For signed-out visitors the layout requests nothing that needs a sign-in.

In the navigation, the entry of such a page opens in a new tab by default (`CmsVisiblePageDto.WithLayout`). When you turn the layout on or off, its entries change at once, see [How an entry opens](../ui/client.md#how-an-entry-opens).

Normally the content sits in a readable column of about 860 pixels with padding. *Full width* (`FullWidth`, off by default) removes both, so the content uses the whole width the layout gives it, with or without the app's layout. This is useful for a map, a wide table or a dashboard of web components. Like the layout, the setting is part of the page and not of a version: it stays when a version is restored and when an update leaves it out (`null`, for example from an older client or a tool).

A standalone page like this can replace a page of another site. Take a tracking page with a `cw-data-table` that customers open from their own site under a domain of its own (*Allowed domains*): it shows nothing of the app except its content and its components.

## Allowed IP ranges and domains

*Only from* in the editor limits a page to networks and host names (`SaveCmsPageRequest.AllowedIpRanges`, `AllowedDomains`, at most 50 each):

- **Allowed IP ranges**: addresses or CIDR ranges (`203.0.113.0/24`, `2001:db8::/32`). Behind trusted proxies, the actual client address is used.
- **Allowed domains**: plain host names (`tracking.example.com`), in lower case, without scheme, path or port.

Visitors outside them get `404`, and the page is missing from the navigation, the header and the footer, exactly as if it did not exist. If both lists are set, both must match; empty lists restrict nothing. The admin pages and endpoints ignore the restrictions, so editors still find the page. An update that leaves a list out (`null`, e.g. from an older client or a tool) keeps it; an empty list removes it. Use IP ranges if a page needs protection; domains only control where it appears. See [IP and domain restrictions](../security/ip-and-domain-restrictions.md).

![The access section of the page editor with Only from: allowed IP ranges and allowed domains, light](../assets/screenshots/cms-page-restrictions-light.webp){ .shot loading=lazy }

## Web components on pages

HTML pages keep the tags of the app's registered [web components](../web/web-components.md), with the attributes each one declares plus `group` and `class`. The page view renders the real components in their place, also inside other elements:

```html
<h2>Our products</h2>
<div class="cols">
  <cw-data-table set="Products" columns="Name,Price" group="shop"></cw-data-table>
  <cw-record set="Products" fields="Name,Price,Description" group="shop"></cw-record>
</div>
```

*Insert web component* (shown when the API serves components) opens a dialog with the component picker, a description, the attribute form of the [developer portal](../web/web-components.md#the-developer-portal-page) and the resulting HTML. It inserts the plain tag at the cursor, as text in Source and as a protected chip in Visual. For data components you pick the set and the columns from the sets you may read (see [the developer portal page](../web/web-components.md#the-developer-portal-page)).

In Visual, a click on the chip of a component opens the same dialog with its attributes. *Apply* rewrites these attributes in the tag and keeps the others (class, id, style, data-*), the children and the end tag (`MailBodyEditor.EditChip`). The preview of the editor renders the components live.

![The page editor with a web component chip in the visual mode and the live preview of the components, dark](../assets/screenshots/web-components-cms-editor-dark.webp){ .shot loading=lazy }

Inside the app, the components use the app's sign-in (no popup, no publishable key) and its realtime connection, and they read with the visitor's permissions. A signed-out visitor sees what anonymous components show, and *Sign in* leads to the app's sign-in. If a component asks for the [captcha](../web/web-components.md#anonymous-use), the dialog and the proof-of-work solver are the same as on other sites, with the texts, the language and the light or dark mode of the app.

To turn this on, the web client references `MyApp.Widgets.Components`:

```csharp
builder.Services.AddCoworkeeCms(baseAddress);
builder.Services.AddCoworkeeCmsWidgets(baseAddress, WidgetCatalog.Register);
```

The template does this when both options `cms` and `widgets` are on. Without it, pages render without the components.

If an attribute of a component cannot be read, the component renders without it. A component that fails is left out, and editors (`Cms.Manage`) see a line that says which one. HTML pages are rendered from their source with the components registered at that moment. A component you register later therefore also appears on pages saved before, without saving them again.

![A CMS page with web components rendered inside the app, light](../assets/screenshots/web-components-cms-page-light.webp){ .shot loading=lazy }

## Navigation, header and footer

`CmsNavigationTargets` is an `INavigationTargetProvider` of kind `page`. The [navigation editor](../ui/client.md#navigation-editor) and the header page offer every page as an entry (`page:<id>`), labelled with its access text. Only users who may open the page see the entry, and its address follows the slug. Title and icon do not follow: the entry shows the fixed page icon and the title the page had when the entry was added. Administrators change both on the entry itself; renaming the page has no effect on it.

![The Add entry menu of the navigation editor listing pages with their access text](../assets/screenshots/cms-nav-add-entry-dark.webp){ .shot loading=lazy }

`CmsFooterContributor` is an `IFooterContributor`. It adds the pages marked *Link in the footer* that the visitor may open, ordered by footer position and then by title. For signed-out visitors these are the `Anonymous` pages. The footer belongs to the layout of the library, see [Client and layout](../ui/client.md#footer).

## Live updates

When a page is saved, deleted or gets other access, the signal `CmsTopics.Changed` (`tenant:cms-pages`, without payload) goes to every signed-in user of the tenant. Open pages, navigation, header and footer then reload and leave out what the user may no longer open. They also reload when roles or groups change (`tenant:permissions`, `global:permissions`). The admin list follows `type:CmsPage`, which only reaches holders of `Cms.Manage`. Signed-out visitors are not connected to the realtime hub; they see changes on the next load.

## Styling pages with the app's CSS classes

Elements in HTML pages, and in raw HTML in Markdown pages, may have a `class`: `<section class="hero">`. Class names may only contain letters, digits, `-`, `_` and `:` (so `md:flex-row` works); others are dropped. The rules are defined in the app's stylesheet (`.hero { ... }`). The page cannot bring its own CSS: `<style>` and `style` values with script addresses are removed. `role` and `aria-*` (`aria-label`, `aria-hidden` ...) stay for accessibility. `id`, `name`, `data-*` and event handlers are removed. Web components keep only their own attributes (and `class`).

## Rendering and sanitizing

The source is stored as it is. On every save, and for the preview, `CmsRenderer.Render(format, content, elements)` turns it into the HTML that visitors get. Markdown pages are served as stored. HTML pages are rendered again from their source on every read, with the web components registered at that moment (`CmsRenderer.Current`). The steps are:

1. Markdown goes through Markdig with the advanced extensions (tables, task lists, footnotes and more). HTML inside Markdown is kept, because both formats pass the same sanitizer next. Line breaks inside a paragraph work as in standard Markdown, with two spaces or a backslash at the end of the line; the page editor keeps both. If you prepare pages in a text editor and send them through the API, use the backslash: some editors strip trailing spaces when they save.
2. `HtmlSanitizer` removes everything that runs or submits: `<script>`, `<iframe>`, `<object>`, `<embed>`, `<form>` and form fields, `on*` event handler attributes, `style` values with `expression(` or `url(javascript:...)`, `javascript:` and `data:` addresses (except `data:image/` in `<img src>`). `id` and `name` are removed as well, so a page cannot overwrite document properties (DOM clobbering), and `data-*`, so a page cannot feed data to widgets. `class`, `role` and `aria-*` stay on every element, so the app's CSS can style the content (see above). `mailto:` and `tel:` links stay.
3. Registered custom elements (`CustomElementOptions`, filled by `Coworkee.Widgets.Server` from the manifest) stay in HTML pages but not in Markdown, each only with its own attributes. `on*` attributes, `srcdoc` and values starting with `javascript:`, `vbscript:` or `data:` are never kept, not even behind control characters. The sanitizer's URL and style rules still apply. Only valid custom element names can be allowed (lower-case ASCII with a hyphen, not an SVG or MathML name such as `font-face`), so `script` or `iframe` can never get through this way.
4. Links to other sites (an absolute address, `//host`, anything that is not a plain path of this site) get `rel="noopener noreferrer"`.

The client only renders the HTML the server sends, never Markdown or the source. If the app has web components, the client splits this HTML into markup and component tags. If it cannot do that (a tag it does not know, a raw `<`, nesting deeper than 256 levels), it shows the whole page as plain markup without components.

The source and the rendered HTML are not copied into the audit trail, because the versions are the history. When a user is erased, the author of a version (`CreatedBy`) is replaced, as in every `CreatedBy` column.

## Permissions

| Permission | Allows |
|---|---|
| `Cms.Manage` (`CmsPermissions.Manage`) | the admin pages, every admin endpoint, the OData set `CmsPages` and the realtime topic `type:CmsPage` |

No permission is needed to read pages; the access rule of each page decides. The requests are also available as tools of the [AI assistant](ai.md), except for deleting a page.

## Endpoints

| Endpoint | |
|---|---|
| `GET /api/v1/cms/pages/by-slug/{slug}` | a page as a visitor sees it, in the language of `Accept-Language` (`CmsPageViewDto`: id, slug, title, sanitized HTML, `WithLayout`, version, the culture of the translation shown); also signed out; `404` when it is missing, not visible or requested from outside its IP ranges and domains |
| `GET /api/v1/cms/pages/visible` | the pages the caller may open from their address and host (`CmsVisiblePageDto`, titles in the language of `Accept-Language`), ordered by footer position and title; also signed out |
| `GET /api/v1/cms/pages` | all pages of the tenant (`CmsPageSummaryDto`), by address |
| `POST /api/v1/cms/pages`, `GET`, `PUT`, `DELETE /api/v1/cms/pages/{id}` | create (version 1), read with source, save as a new version (`409` with a stale `ExpectedVersion`), delete with the versions |
| `GET /api/v1/cms/pages/{id}/versions`, `GET /api/v1/cms/pages/{id}/versions/{number}` | the versions without source, one version with source, HTML and translations |
| `POST /api/v1/cms/pages/{id}/versions/{number}/restore?expectedVersion=` | the version's content as a new version |
| `POST /api/v1/cms/pages/preview` | `{ "format": "Markdown", "content": "..." }` → the sanitized HTML, nothing stored |
| OData `CmsPages` | the admin list (`Cms.Manage`); source, HTML, translations, roles and groups are not part of it |

All endpoints except the two for visitors need `Cms.Manage`. The client wraps them in `ICmsApi`.

## Limits

- There are no drafts and no publishing schedule.
- A page has one address for all languages; only its content follows the language.
- There is no media library. Use images by their address, for example a public link of [Files](files.md).
- Pages have no menus inside them and no comments.
- There is no page builder. The visual mode edits the text of a layout; you write new sections and cards in Source.
- HTML is sanitized on every read, which costs more with larger pages and more traffic.
- Signed-out visitors get no live updates.
