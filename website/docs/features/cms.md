---
title: "CMS pages for Blazor apps"
description: "Imprint, help and landing pages for Blazor and ASP.NET Core apps: Markdown or HTML with a visual editor, versions, access rules, IP ranges and domains, web components inside pages, with or without layout, in navigation, header and footer."
---

# CMS pages

```csharp
[DependsOn(typeof(CoworkeeCmsModule))]
public sealed class MyAppDatabaseModule : CoworkeeModule;

builder.Services.AddCoworkeeCms(baseAddress);
```

That is the setup (plus one migration for the tables `cw.CmsPages` and `cw.CmsPageVersions`). In a new app it is the template option `--cms` (off by default), in an existing one `coworkee add cms`, which also adds the migration. Administrators with `Cms.Manage` then write pages under *Administration → User interface → Pages*: the imprint, a privacy page, help, a landing page. No deployment for a changed sentence.

![The Pages admin list: imprint, privacy policy, help, a page for selected roles, a page without layout and one for selected groups](../assets/screenshots/cms-pages-light.webp){ .shot loading=lazy }

## Write, version, restore

A page has a title, an address (`imprint`, `help/getting-started`) and its content in **Markdown** or **HTML**. HTML pages are written in the same editor as mail templates, **Visual** or **Source**; Markdown pages as source. The editor shows a live preview next to it, rendered by the server exactly as visitors will get it. Every save is a new version; the version list shows who saved when, previews any version and restores it, which saves its content as the newest version, so the history stays complete. Two administrators on the same page do not overwrite each other: the second save gets *This page was changed by someone else* and loads the newest version first.

![The editor of the imprint: Markdown source on the left, the preview rendered by the server on the right](../assets/screenshots/cms-editor-dark.webp){ .shot loading=lazy }

The imprint in the editor: the Markdown source on the left, the preview the server rendered on the right.

A designed HTML page stays what it is in **Visual**: its sections, cards, header, footer and lists keep their elements, classes, `role` and `aria-*`, show with the page's styles, and every text in them can be changed in place; saving writes the same structure back with the new text. Only web components and what the editor cannot hold (scripts, forms, tables, an element with text and blocks side by side) are chips; a page that would be one big chip opens in Source with a hint.

![A designed help page in the visual mode: the header and the steps styled as on the page, the heading just edited, the preview next to it](../assets/screenshots/cms-visual-layout-light.webp){ .shot loading=lazy }

![The versions of the imprint, version 2 selected and shown in the preview next to the list](../assets/screenshots/cms-versions-light.webp){ .shot loading=lazy }

Five versions with author and time; version 2 is shown in the preview, the arrow next to a version restores it.

## Who may open a page

| Access | Who |
|---|---|
| Everyone, also signed out | every visitor, without signing in (imprint, privacy) |
| Everyone signed in | every signed-in user of the tenant |
| Selected roles | holders of one of the page's roles |
| Selected groups | members of one of the page's groups, by the same rule as report sharing |

The API checks the rule on every read. A page the visitor may not open is *not found*, never *forbidden*, so nobody learns that it exists. A signed-out visitor who opens such a page is sent to the sign-in and lands on the page afterwards if he may see it.

![Access set to Selected groups with Europe and North America chosen, next to the placement switches](../assets/screenshots/cms-editor-access-light.webp){ .shot loading=lazy }

A page for two groups: the group picker under *Access*, the layout and footer switches under *Placement*.

## Only from certain networks or domains

*Only from* limits a page to IP ranges (`203.0.113.0/24`) and to host names (`tracking.example.com`). Outside them the page does not exist: `404`, and it is gone from navigation, header and footer. Domains decide where a page appears, IP ranges protect it, see [IP and domain restrictions](../security/ip-and-domain-restrictions.md).

![The access section of the editor with allowed IP ranges and allowed domains, light](../assets/screenshots/cms-page-restrictions-light.webp){ .shot loading=lazy }

## Web components inside pages

With [web components](../web/web-components.md) in the app, an HTML page holds them as plain tags (`<cw-data-table set="Products">`), and *Insert web component* picks one and sets its attributes; the editor's preview shows it live. Visitors get the real components with the app's sign-in and live updates: a product list, a tracking table or a quote form inside a help or landing page, written without a deployment.

![A page with a data table and a record rendered inside the app, light](../assets/screenshots/web-components-cms-page-light.webp){ .shot loading=lazy }

## With or without layout

By default a page opens at `/pages/{address}` inside the app: app bar, navigation, footer. Switched off, only the content shows, nothing around it, for a page opened from another site.

![A warehouse board written in HTML, shown without app bar, navigation or footer](../assets/screenshots/cms-without-layout-dark.webp){ .shot loading=lazy }

A warehouse board in HTML with the layout switched off, for the screen at the loading dock.

## Navigation, header and footer

Pages are entries the [navigation editor](../ui/client.md#navigation-editor) and the header page offer next to reports and links, and each entry shows only to the users who may open the page. Marked *Link in the footer*, a page appears in a footer below every page of the layout, ordered by its position; signed-out visitors see the footer links of the pages open to everyone. The footer and open pages follow a rename at once for every signed-in user; navigation and header entries keep the fixed page icon and the title the page had when the entry was added (the administrator edits the entry). Deleting a page or narrowing its access removes it at once from open pages, navigation, header and footer.

![The Add entry menu of the navigation editor: a report and five pages, each with who may open it](../assets/screenshots/cms-nav-add-entry-dark.webp){ .shot loading=lazy }

*Add entry* in the navigation editor offers reports and pages, each with who may open it.

![The privacy policy opened signed out, with the footer links Imprint and Privacy policy](../assets/screenshots/cms-public-page-light.webp){ .shot loading=lazy }

The privacy policy signed out: the footer at the bottom lists the pages open to everyone.

![A help page on a phone](../assets/screenshots/cms-phone-dark.webp){ .shot loading=lazy width=300 }

A help page on a phone.

## Safe by construction

The source is stored as written; the server renders it (Markdig for Markdown) and sanitizes the HTML on every save, HTML pages again on every read. Only the registered web components pass, each with its own attributes. Scripts, frames, objects, forms, event handlers like `onerror` and `javascript:` addresses never reach a visitor, whatever an administrator pastes. The browser only shows the sanitized HTML, it never renders Markdown or the source itself.

**Status:** no drafts or publishing schedule, no media library (images by address or a public link of [Files](../modules/files.md)), no page builder (the visual mode edits text), no comments. Details, endpoints and options: [CMS pages module](../modules/cms.md).
