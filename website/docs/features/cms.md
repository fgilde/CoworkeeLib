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

This is the whole setup, plus one migration for the tables `cw.CmsPages` and `cw.CmsPageVersions`. For a new app, use the template option `--cms` (off by default). For an existing one, run `coworkee add cms`, which also adds the migration.

Administrators with `Cms.Manage` then write pages under *Administration → User interface → Pages*: the imprint, a privacy page, help, a landing page. Changing a sentence does not need a deployment.

![The Pages admin list: imprint, privacy policy, help, a page for selected roles, a page without layout and one for selected groups](../assets/screenshots/cms-pages-light.webp){ .shot loading=lazy }

## Write, version, restore

A page has a title, an address (`imprint`, `help/getting-started`) and its content in **Markdown** or **HTML**. You write HTML pages in the same editor as mail templates, **Visual** or **Source**, and Markdown pages as source. Next to it the editor shows a live preview, rendered by the server exactly as visitors will get it.

Every save creates a new version. The version list shows who saved when, and you can preview and restore any version. Restoring saves the old content as the newest version, so the history stays complete. Two administrators who work on the same page do not overwrite each other: the second save gets *This page was changed by someone else* and loads the newest version first.

![The editor of the imprint: Markdown source on the left, the preview rendered by the server on the right](../assets/screenshots/cms-editor-dark.webp){ .shot loading=lazy }

The imprint in the editor: the Markdown source on the left, the preview the server rendered on the right.

A designed HTML page keeps its structure in **Visual**: its sections, cards, header, footer and lists keep their elements, classes, `role` and `aria-*` and are shown with the page's styles. You can change every text in place, and saving writes the same structure back with the new text.

Web components and everything the editor cannot represent (scripts, forms, tables, an element with text and blocks side by side) appear as chips. A page that would be one big chip opens in Source with a hint.

![A designed help page in the visual mode: the header and the steps styled as on the page, the heading just edited, the preview next to it](../assets/screenshots/cms-visual-layout-light.webp){ .shot loading=lazy }

![The versions of the imprint, version 2 selected and shown in the preview next to the list](../assets/screenshots/cms-versions-light.webp){ .shot loading=lazy }

The list has five versions with author and time. Version 2 is shown in the preview, and the arrow next to a version restores it.

## Who may open a page

| Access | Who |
|---|---|
| Everyone, also signed out | every visitor, without signing in (imprint, privacy) |
| Everyone signed in | every signed-in user of the tenant |
| Selected roles | holders of one of the page's roles |
| Selected groups | members of one of the page's groups, by the same rule as report sharing |

The API checks the rule on every read. A page the visitor may not open is *not found*, never *forbidden*, so nobody learns that it exists. A signed-out visitor who opens such a page is sent to the sign-in and lands on the page afterwards if they may see it.

![Access set to Selected groups with Europe and North America chosen, next to the placement switches](../assets/screenshots/cms-editor-access-light.webp){ .shot loading=lazy }

This page is for two groups. The group picker is under *Access*, the switches for layout and footer are under *Placement*.

## Only from certain networks or domains

*Only from* limits a page to IP ranges (`203.0.113.0/24`) and to host names (`tracking.example.com`). For everyone else the page does not exist: it answers `404` and is missing from navigation, header and footer. Domains only decide where a page appears; to protect a page, use IP ranges. See [IP and domain restrictions](../security/ip-and-domain-restrictions.md).

![The access section of the editor with allowed IP ranges and allowed domains, light](../assets/screenshots/cms-page-restrictions-light.webp){ .shot loading=lazy }

## Web components inside pages

If the app has [web components](../web/web-components.md), you can use them in an HTML page as plain tags (`<cw-data-table set="Products">`). With *Insert web component* you pick one and set its attributes, and the editor's preview shows it live. Visitors get the real components with the app's sign-in and live updates: a product list, a tracking table or a quote form inside a help or landing page, written without a deployment.

![A page with a data table and a record rendered inside the app, light](../assets/screenshots/web-components-cms-page-light.webp){ .shot loading=lazy }

## With or without layout

By default a page opens at `/pages/{address}` inside the app, with app bar, navigation and footer. If you switch the layout off, only the content is shown. That suits a page that is opened from another site.

![A warehouse board written in HTML, shown without app bar, navigation or footer](../assets/screenshots/cms-without-layout-dark.webp){ .shot loading=lazy }

This warehouse board is an HTML page without layout, made for the screen at the loading dock.

## Navigation, header and footer

The [navigation editor](../ui/client.md#navigation-editor) and the header page offer pages as entries, next to reports and links. Each entry only shows to users who may open the page.

If a page is marked *Link in the footer*, it appears in a footer below every page of the layout, ordered by its position. Signed-out visitors see the footer links of the pages that are open to everyone.

When a page is renamed, the footer and open pages change at once for every signed-in user. Entries in navigation and header keep the fixed page icon and the title the page had when the entry was added, until an administrator edits the entry. When a page is deleted or its access is narrowed, it disappears at once from open pages, navigation, header and footer.

![The Add entry menu of the navigation editor: a report and five pages, each with who may open it](../assets/screenshots/cms-nav-add-entry-dark.webp){ .shot loading=lazy }

*Add entry* in the navigation editor offers reports and pages and shows for each who may open it.

![The privacy policy opened signed out, with the footer links Imprint and Privacy policy](../assets/screenshots/cms-public-page-light.webp){ .shot loading=lazy }

This is the privacy policy as a signed-out visitor sees it. The footer at the bottom lists the pages open to everyone.

![A help page on a phone](../assets/screenshots/cms-phone-dark.webp){ .shot loading=lazy width=300 }

A help page on a phone.

## What visitors can and cannot receive

The source is stored as written; the server renders it (Markdig for Markdown) and sanitizes the HTML on every save, HTML pages again on every read. Of the custom elements, only the registered web components are kept, each with its own attributes. Scripts, frames, objects, forms, event handlers like `onerror` and `javascript:` addresses never reach a visitor, no matter what an administrator pastes. The browser only shows the sanitized HTML; it never renders Markdown or the source itself.

**Status:** There are no drafts, no publishing schedule and no comments. There is no media library either; you add images by address or with a public link from [Files](../modules/files.md). The visual mode edits text and is not a page builder. Details, endpoints and options: [CMS pages module](../modules/cms.md).
