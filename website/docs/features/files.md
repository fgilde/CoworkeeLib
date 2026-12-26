---
title: "File storage, file manager and search for .NET"
description: "Blob storage on disk, S3 or Azure, a Blazor file manager with previews and folder permissions, public file links and Elasticsearch search in Coworkee."
---

# Files and search

With `IBlobStorage` you store, open and delete bytes under a key. Whether they land in a local folder, an S3 bucket (MinIO works too) or Azure Blob Storage is a single setting, `Coworkee:Storage:Provider`:

```csharp
await storage.PutAsync($"documents/{document.Id}", stream, contentType, ct);
await using var content = await storage.OpenReadAsync($"documents/{document.Id}", ct);
```

For a download link in a mail, `BlobLinks` signs one that expires.

## The Files page

The Files module adds a file manager for the tenant: a folder tree, tiles or details, and drag and drop to upload and move. A double-click opens the preview in a side sheet. You can grant roles access per folder, and the grant covers everything below it. Uploads stream to storage, up to 2 GB per file by default. An uploaded HTML or SVG file can be viewed, but its scripts do not run.

The page is live: a file or folder that someone else uploads, renames, moves or deletes shows up within a moment, and the folder you are in stays open. If an upload is refused, the page says why, for example because of the virus scanner.

Forms pick files with `CoworkeeFilePicker`:

```razor
<CoworkeeFilePicker @bind-Value="_logoId" Accept="image/*" Label="Logo" />
```

The library uses it too. The theme editor takes its logo from the files, and the sign-in page its background image or video.

![The Themes page with the sign-in page card: layouts Card, Split and Slide and the image or video address field](../assets/screenshots/themes-light.webp){ .shot loading=lazy }

The background image or video has to load without a session, so it comes from a public file. Any single file can be made public (*Make public*, then *Copy public link*) and is then served under `/api/v1/files/public/{id}/{name}` to anyone. Browsers cache it for five minutes at most, so making it private again takes effect shortly after. `PublicFileChooser.ChooseAsync(...)` lets the user pick a file, asks for confirmation and publishes it, all in one call.

You can also share a private file for a short time: *Copy temporary link* (`POST /api/v1/files/{id}/token`) gives a link that opens it without sign-in for five minutes ([temporary links](../modules/files.md#temporary-links)).

Administrators see a user's files on that user's page in the *Files* tab, with registration documents and other uploads listed separately ([users](identity.md#user-administration)).

## Files on a record

[Record attachments](../modules/attachments.md) put files on a row of your own entity, in named slots (`services.AddRecordAttachments<LeaveRequest>("LeaveRequests", a => a.Slot("certificate", ...))`). Whoever can see the row in its OData set may read its files. The `RecordAttachment` component uploads, shows and deletes them.

## Search

`Coworkee.Search` describes an index, the Elasticsearch package implements it, and your app decides what goes in:

```csharp
var schema = new SearchSchema("myapp-products",
[
    new SearchField("name", SearchFieldType.Text),
    new SearchField("brand", SearchFieldType.Keyword),
]);
await index.EnsureAsync(schema, ct);
```

It supports full text, filters, facets and cursor paging. `CreateIndexAsync` and `SwapAsync` rebuild an index in the background and switch the alias without downtime.

The [global search](../web/global-search.md) needs no index. It is one search over users, roles, groups, files, reports, chats and the sets you register with `AddGlobalSearch<T>`, under the same permissions and row rules as the lists. The command palette and `/search` use it; you can add an Elasticsearch alias to it with `AddGlobalSearchIndex`.

**Status:** public files came in [0.0.1.24](../reference/changelog.md) and need a migration in apps that use the Files module. Folders cannot be made public; you publish each file on its own.

Reference: [File storage](../modules/storage.md), [Files](../modules/files.md), [public files](../modules/files.md#public-files), [Record attachments](../modules/attachments.md), [Search](../modules/search.md), [Global search](../web/global-search.md).
