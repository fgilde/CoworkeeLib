---
title: "CMS pages for Blazor apps"
description: "Imprint, help and landing pages for Blazor and ASP.NET Core apps: Markdown or HTML, versions, access rules, with or without layout, in navigation, header and footer."
---

# CMS pages

```csharp
[DependsOn(typeof(CoworkeeCmsModule))]
public sealed class MyAppDatabaseModule : CoworkeeModule;

builder.Services.AddCoworkeeCms(baseAddress);
```

That is the setup (plus one migration for the tables `cw.CmsPages` and `cw.CmsPageVersions`). In a new app it is the template option `--cms` (off by default), in an existing one `coworkee add cms`, which also adds the migration. Administrators with `Cms.Manage` then write pages under *Administration → User interface → Pages*: the imprint, a privacy page, help, a landing page. No deployment for a changed sentence.

## Write, version, restore

A page has a title, an address (`imprint`, `help/getting-started`) and its source in **Markdown** or **HTML**. The editor shows a live preview next to the source, rendered by the server exactly as visitors will get it. Every save is a new version; the version list shows who saved when, previews any version and restores it, which saves its content as the newest version, so the history stays complete. Two administrators on the same page do not overwrite each other: the second save gets *This page was changed by someone else* and loads the newest version first.

## Who may open a page

| Access | Who |
|---|---|
| Everyone, also signed out | every visitor, without signing in (imprint, privacy) |
| Everyone signed in | every signed-in user of the tenant |
| Selected roles | holders of one of the page's roles |
| Selected groups | members of one of the page's groups, by the same rule as report sharing |

The API checks the rule on every read. A page the visitor may not open is *not found*, never *forbidden*, so nobody learns that it exists. A signed-out visitor who opens such a page is sent to the sign-in and lands on the page afterwards if he may see it.

## With or without layout

By default a page opens at `/pages/{address}` inside the app: app bar, navigation, footer. Switched off, only the content shows, nothing around it, for a page opened from another site.

## Navigation, header and footer

Pages are entries the [navigation editor](../ui/client.md#navigation-editor) and the header page offer next to reports and links, and each entry shows only to the users who may open the page. Marked *Link in the footer*, a page appears in a footer below every page of the layout, ordered by its position; signed-out visitors see the footer links of the pages open to everyone. The footer and open pages follow a rename at once for every signed-in user; navigation and header entries keep the fixed page icon and the title the page had when the entry was added (the administrator edits the entry). Deleting a page or narrowing its access removes it at once from open pages, navigation, header and footer.

## Safe by construction

The source is stored as written; the server renders it (Markdig for Markdown) and sanitizes the HTML on every save. Scripts, frames, objects, forms, event handlers like `onerror` and `javascript:` addresses never reach a visitor, whatever an administrator pastes. The browser only shows the sanitized HTML, it never renders Markdown or the source itself.

**Status:** no drafts or publishing schedule, no media library (images by address or a public link of [Files](../modules/files.md)), no page builder, no comments. Details, endpoints and options: [CMS pages module](../modules/cms.md).
