# Files

`Coworkee.Files` stores the folders and files of a tenant in the [blob storage](storage.md). Users create nested folders, upload, download, move, rename and delete files, and preview nearly every file type. Permissions can be set per folder.

Think of it as the tenant's shared drive. The *Documents* sample of the app template is something else: a list of typed records, each with an owner and either private or public. An app can have both side by side. If your code copies a stored file elsewhere, it reads the file with `OpenFile` as the current user, so the folder permissions apply. For files that belong to one record (a certificate, a CV), use [record attachments](attachments.md) instead: they have no folders, and whoever may see the record sees them.

```csharp
[DependsOn(typeof(CoworkeeFilesModule))]
public sealed class MyAppDatabaseModule : CoworkeeModule;
```

- The page `/files` (`Files.View`) uses `MudExFileManager`: a folder tree, files as tiles or details, drag and drop for moving and uploading. A double-click opens the file in `MudExFileDisplay` in a side sheet.
- `Files.View` allows reading, `Files.Upload` uploading and creating folders, `Files.Manage` renaming, moving and deleting. Users may always rename, move and delete the files they uploaded themselves.
- To give access per folder, grant a role on the resource type `FileFolder` (`ResourcePermissionsPanel ResourceType="FileFolder"`). The grant covers all subfolders. The root needs a global permission; users without one see the folders granted to them there.
- Global grants do not cover the *Registrations* tree with the registration documents. Only `Files.Registrations.View` (administrators) opens it, plus the grant each user has on their own folder. Users with `Files.View` see *Registrations* at the root, but only their own folder in it. The OData sets leave the tree out.
- Deleting a folder is a soft delete of the folder and everything below it. The blobs stay until the [retention](retention.md) target `deleted-files` removes the rows and their content. It has no default, so nothing is removed until you set a number of days. Every change is written to the audit log and sent on the realtime topics `type:StoredFile` and `type:FileFolder`.
- The OData sets `StoredFiles` and `FileFolders` (`Files.View`) are there for search and filters.
- An upload is the raw request body, streamed to a temp file and from there into the storage. The limit is `Coworkee:Files:MaxFileSize` (bytes, default 2 GB). If the web host sets `Coworkee:Bff:MaxRequestBodySize`, that limits forwarded uploads as well.
- The `IAttachmentScanner`s of [record attachments](attachments.md#in-app-code) also check uploads to the drive. They get `StoredFile` (`FileUploads.EntityType`) as `EntityType`, the folder as `EntityId` (the empty GUID for the root) and the slot `files`. A refused file is never stored, and the API answers 400 with the scanner's reason. Chat files have a hook of their own (`IChatAttachmentScanner`). Registration documents are not scanned.
- The personal data export lists the user's uploads in the section `files` (metadata only). Erasing a user keeps the files, with the erased-user placeholder as uploader, but deletes the user's registration documents with their content and folder.

| Endpoint | |
|---|---|
| `GET /api/v1/files/folders/content?folderId=` | subfolders and files, plus `canUpload` and `canManage` for the folder |
| `POST /api/v1/files/folders` | create `{ "parentId": null, "name": "Docs" }` |
| `PUT /api/v1/files/folders/{id}/name` | rename a folder |
| `POST /api/v1/files?name=&folderId=` | upload: body is the file, `Content-Type` its type |
| `GET /api/v1/files/{id}` | metadata: name, size, type, owner, created |
| `PUT /api/v1/files/{id}/name` | rename a file |
| `POST /api/v1/files/move` | `{ "fileIds": [], "folderIds": [], "targetFolderId": null }` |
| `POST /api/v1/files/delete` | `{ "fileIds": [], "folderIds": [] }` |
| `GET /api/v1/files/{id}/content` | inline, `?download=true` as attachment; `HEAD` too |
| `PUT /api/v1/files/{id}/public` | `{ "isPublic": true }`, see [Public files](#public-files) |
| `GET /api/v1/files/public/{id}/{name}` | a public file, without sign-in |
| `POST /api/v1/files/{id}/token` | a temporary link, see [Temporary links](#temporary-links) |
| `GET /api/v1/files/token/{token}/{name}` | the file of a temporary link, without sign-in |

When a file is served inline, the response has the headers `Content-Security-Policy: sandbox; default-src 'none'; ...` and `X-Content-Type-Options: nosniff`. An uploaded HTML or SVG file can therefore be viewed, but it runs no script and loads nothing. If your own endpoints serve uploaded content, return the same response with `BlobContentResult` (`Coworkee.AspNetCore.Http`):

```csharp
return new BlobContentResult(content.Stream, content.ContentType, content.FileName, download: download == true);
```

It streams with range support and always sets `nosniff` and `Cache-Control: private, no-store`; inline it also sets the sandbox policy. For public files see below.

## Choosing files in a form

```razor
<CoworkeeFilePicker @bind-Value="_logoId" Accept="image/*" Label="Logo" />
<CoworkeeFilePicker Multiple="true" @bind-Values="_attachmentIds" />
```

The button opens a side sheet with the file manager, where the user picks or uploads files. You can also use it as an editor in `MudExObjectEdit`:

```csharp
meta.Property(p => p.LogoId).RenderWith<CoworkeeFilePicker, Guid?>(p => p.Value)
    .WithAdditionalAttribute(nameof(CoworkeeFilePicker.Accept), "image/*");
```

`IFilesApi` is the typed client. `FileUrls.FileUrl(navigation, id)` returns the absolute address that `MudExFileDisplay` needs; it loads with its own `HttpClient`, so a relative address does not work.

`FilePreviewDialog.ShowAsync(dialogs, file)` previews a stored file in a side sheet. `FilePreviewDialog.ShowAsync(dialogs, url, contentType, name)` previews any other content of the app by its address, for example the documents of your own module; it turns a relative address into an absolute one.

### Showing files

The Coworkee UI shows every file with `MudExFileDisplay` from MudEx, which has a viewer for each type: pictures, video, audio, PDF, Word, Excel, PowerPoint, OpenDocument, code, Markdown, CSV, ZIP, e-mails, 3D models and more. The file manager, the file picker and the chat (including uploads there) all open `FilePreviewDialog`. A small picture in a list, such as a chat thumbnail, only opens the viewer when clicked. Do the same in your own pages: call `FilePreviewDialog.ShowAsync` for a stored file instead of writing your own `<img>`, `<iframe>` or download link.

The viewer loads the file from the app's own address with the session cookie, so the endpoint's permission checks apply (chat files, for example, only open for the members). Private files are never sent to Microsoft's online Office viewer; only public files may use it.

Some viewers load their script from a CDN (jsDelivr, esm.sh, unpkg) the first time they show a type, and the map viewer loads OpenStreetMap tiles. `UseCoworkeeSecurityHeaders` allows these sources, see [Security headers of the web app](../security/authentication.md#security-headers-of-the-web-app).

## Public files

You make a file public with `PUT /api/v1/files/{id}/public` and `{ "isPublic": true }`. Because anyone can read it afterwards, this needs `Files.Manage` on its folder, even for the user who uploaded it.

Public files are served without sign-in under `GET /api/v1/files/public/{id}/{name}` (`FileLinks.Public(id, name)`), also through the web app's `/api`. They support ranges and are sent with `Cache-Control: public, max-age=300`, so when you make a file private again, it disappears from browsers within five minutes. `StoredFileDto.IsPublic` tells you which files are public. The preview of a public file says so and offers *Make private*.

On the *Files* page, the bar above the file manager has the actions for the selected file: *Make public* (asks first, and only with `Files.Manage` on the folder), *Make private* and *Copy public link*. Public files have a globe in the file area and a *Public* chip in the bar. Folders cannot be public; every file is published on its own. In your own pages, use `FilePublishing.SetPublicAsync`, `PublicLink` and `CopyPublicLinkAsync`.

`PublicFileChooser.ChooseAsync(...)` picks a file for pages that anyone can see. It opens the file picker, asks before it makes a private file public and returns the absolute public address. The sign-in design uses it for its image or video.

## Temporary links

A private file can be opened without sign-in for a short time, for example by a viewer or a native download that sends no cookie. Anyone who may open the file can call `POST /api/v1/files/{id}/token`, which returns `FileTokenDto(Token, Url, ExpiresAt)`. `GET` or `HEAD` on the `Url` (`/api/v1/files/token/{token}/{name}`, `FileLinks.Token(token, name)`) then serves the file inline, or as attachment with `?download=true`. The link works for five minutes and can be used repeatedly, because the viewer sends several requests. The token reveals nothing about the file, and the database stores only its hash.

On the *Files* page, *Copy temporary link* copies such a link. In your own pages, use `IFilesApi.CreateTokenAsync` and `FilePublishing.CopyTemporaryLinkAsync`.

The tokens come from `IAccessTokens` (`Coworkee.Infrastructure.Tokens`, table `cw.AccessTokens`), which you can use for anonymous links of your own:

- `Issue(purpose, targetId, lifetime, singleUse)` adds a token to the unit of work.
- `RedeemAsync(purpose, token)` returns the target and the tenant and user that issued the token. It returns null if the token is unknown or expired, or if a single-use token has already been redeemed.

The retention target `access-tokens` removes expired tokens. In apps without the Retention module they are removed a day after they expire, when another token is redeemed.

The anonymous routes are rate limited per address (policy `tokens`, 120 per minute). The token never appears in logs or traces, neither in the API nor in the BFF that forwards the links. `/token/***/` and `/downloads/***` are written instead:

- in the logs of ASP.NET Core, HttpClient and YARP (messages, values and scopes such as `RequestPath`),
- in the activities of incoming, forwarded and outgoing requests (`url.path`, `url.full`, `url.query` and their names).

`AddCoworkee` and `AddCoworkeeBff` switch this on. For your own hosts and logs there is `Coworkee.Core.Diagnostics.SecretPaths` (`Redact(string)`, `Redact(Activity)`, `AddSecretPathRedaction`). The activities are masked by a listener that the first call registers before the OpenTelemetry provider is built at host start.

Secrets in query strings are masked the same way, for example in the request lines of `Microsoft.AspNetCore.Hosting.Diagnostics` (`GET /hubs/realtime?access_token=***`). This covers the values of `access_token` (which is how a SignalR WebSocket sends its token), `id_token`, `id_token_hint`, `refresh_token`, `token`, `code`, `code_verifier`, `client_secret`, `client_assertion` and `password`.

If a host replaces the logger factory after `AddCoworkee`, as some logging libraries do, the masking is lost. In that case, turn the request lines off with `"Logging": { "LogLevel": { "Microsoft.AspNetCore.Hosting.Diagnostics": "Warning" } }`.

## Cloud file pickers

Every `MudExUploadEdit` of the app can also take files from Google Drive, OneDrive and Dropbox: the upload of the file manager (on the Files page and in the side sheet of `CoworkeeFilePicker`), the document upload of the template and the upload fields of your own pages. A picker appears as soon as its client id or app key is set.

Administrators enter the ids under **Settings**, tab **System** (system tenant only), section **Cloud file pickers**. Each provider has a switch, so a picker can be turned off without losing its id. As with every setting, defaults come from the configuration:

```json title="appsettings.json"
{
  "Coworkee": {
    "Settings": {
      "Defaults": {
        "FilePickers.GoogleDrive.ClientId": "1234-abc.apps.googleusercontent.com",
        "FilePickers.OneDrive.ClientId": "00000000-0000-0000-0000-000000000000",
        "FilePickers.Dropbox.AppKey": "abcdefghijklmno"
      }
    }
  }
}
```

Every signed-in browser receives the ids with the client settings and applies them when the app loads, so a changed id takes effect after a reload. The ids identify the app at the provider and are not secret. No client secret is needed or stored.

| Provider | Where | Steps |
|---|---|---|
| Google Drive | [Google Cloud console](https://console.cloud.google.com/apis/credentials) | enable the [Google Picker API](https://console.cloud.google.com/apis/library/picker.googleapis.com) and the Google Drive API, set up the OAuth consent screen, then **Create credentials > OAuth client ID** of type *Web application* with the address of the app (`https://localhost:7300` in development) as authorised JavaScript origin. The client id ends with `.apps.googleusercontent.com`. [Picker guide](https://developers.google.com/drive/picker/guides/overview) |
| OneDrive | [Microsoft Entra app registrations](https://entra.microsoft.com/#view/Microsoft_AAD_RegisteredApps/ApplicationsListBlade) | **New registration** for accounts in any tenant and personal Microsoft accounts, platform *Single-page application* with the address of the app as redirect URI (the picker returns to the origin of the page). The *Application (client) ID* is the id. [File picker guide](https://learn.microsoft.com/onedrive/developer/controls/file-pickers/) |
| Dropbox | [Dropbox App Console](https://www.dropbox.com/developers/apps) | **Create app** with scoped access, then add the domain of the app (`localhost` in development) under *Chooser / Saver / Embedder domains*. The *App key* is the key. [Chooser guide](https://www.dropbox.com/developers/chooser) |

The pickers load their scripts from the providers (`apis.google.com`, `accounts.google.com`, `js.live.net`, `login.microsoftonline.com`, `onedrive.live.com`, `www.dropbox.com`). The content security policy of `UseCoworkeeSecurityHeaders` allows none of these hosts. Add them for scripts and frames as described in [Security headers of the web app](../security/authentication.md#security-headers-of-the-web-app).

## Database

The tables `cw.FileFolders` and `cw.StoredFiles` come with the model; add a migration in your app.
