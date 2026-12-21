# PDF tools (Stirling-PDF)

[Stirling-PDF](https://www.stirlingpdf.com/) is a self-hosted web app with more than 50 PDF tools: merge, split, rotate, compress, convert to and from Office and images, OCR, sign, redact, watermark and more. `options.UseStirlingPdf()` runs it next to the app for the users. The files are processed on your servers and not kept.

It is a tool for people, not a render engine: the PDF templates of the app keep rendering with Gotenberg ([PDF templates](../modules/pdf.md)).

## Turning it on

```csharp
var app = builder.AddCoworkeeApp("myapp", options => options.UseStirlingPdf());
```

`coworkee new --stirling-pdf`, `coworkee add stirlingPdf` (and `coworkee remove stirlingPdf`), the option `"stirlingPdf": true` of a spec and the card *PDF tools (Stirling-PDF)* in the Studio do the same. It is off by default. `UseStirlingPdf(stirling => ...)` gets the container to change, for example another image tag or more OCR languages:

```csharp
options.UseStirlingPdf(stirling => stirling
    .WithImageTag("3.6.1-fat")
    .WithBindMount("./tessdata", "/usr/share/tessdata"));
```

What the app host starts:

| Resource | |
|---|---|
| `stirlingpdf` | Stirling-PDF (image `stirlingtools/stirling-pdf:3.6.1`, `CoworkeeApp.StirlingPdfImage`/`StirlingPdfTag`, the standard variant with Tesseract and OCRmyPDF, without the AI engine of `-fat`). No volume: it keeps nothing worth keeping |
| `stirlingpdf-signin` | oauth2-proxy in front of it, with the auth server only (see [Sign-in](#sign-in)) |

The app host switches off what Stirling sends out or asks itself: `SECURITY_ENABLELOGIN=false` (the proxy decides who gets in), `SYSTEM_ENABLEANALYTICS`, `SYSTEM_ENABLEPOSTHOG` and `SYSTEM_ENABLESCARF` `false` (no usage data), `SYSTEM_SHOWUPDATE=false` (no update check; the tag is pinned), `SYSTEM_ENABLEFEEDBACK=false` (no feedback to Stirling) and `SYSTEM_SHOWSETTINGSWHENNOLOGIN=false` (without its login every user would see the server settings). The proxy passes its session cookie on to Stirling, and it grows with the permissions of an administrator (7 KB): `SERVER_MAX_HTTP_REQUEST_HEADER_SIZE=64KB` lifts Stirling's limit of 8 KB for the request header, which otherwise answers that user with 431.

![The card PDF tools (Stirling-PDF) in Coworkee Studio, found with the filter](../assets/screenshots/studio-pdf-tools-dark.webp)

## Sign-in

Stirling-PDF offers OAuth2/OIDC sign-in in its free plan, but that plan is limited to 5 users, and every user who signs in becomes a user of Stirling ([plans and licences](https://docs.stirlingpdf.com/Server/Licensing/Plans-and-Licences/)). So the app does it the way it does for the tools without single sign-on: Stirling runs with its login switched off and is reachable only through oauth2-proxy (`stirlingpdf-signin`), which signs the browser in at the app's auth server ([Tools sign in at the auth server](aspire.md#tools-sign-in-at-the-auth-server)). There is no user limit and no licence.

Unlike the administrator tools, the client `{app}-stirlingpdf` does not let only the administrators of the system tenant in: it carries `Permission = "PdfTools.Use"` (`AuthClientOptions.Permission`), and the auth server lets in users of every tenant who hold that permission, through a role, a group or a grant of their own. The proxy refreshes its session every five minutes, and at every sign-in and refresh the auth server reads the permission from the database, not from its cache: whoever loses the permission loses the PDF tools at the next refresh, within five minutes, also when the change was made in another process and no Redis told the auth server. A client with `Permission` and `SystemAdministratorsOnly` needs both.

| | |
|---|---|
| Permission | `PdfTools.Use` (`Coworkee.Contracts.Pdf.PdfToolsPermissions.Use`), group *PDF tools*. The api and the auth server define it only while the app host lists Stirling (`Coworkee:Services:stirlingpdf-signin:Url`), so apps without it see no new permission. The administrator role has it like every permission; give it to other roles under *Administration > Roles* |
| Navigation | no entry of its own: users open a PDF of the app in the PDF tools from the file viewer ([Opening a PDF](#opening-a-pdf)). An administrator who wants an entry adds a link to `/api/v1/pdf-tools` in the [navigation editor](../ui/client.md#navigation-editor); the address sends users with the permission to Stirling |
| Services page | administrators find it on *Administration > System > Services* as *PDF tools*, with its state |

Everyone who gets in works as Stirling's one (anonymous) user: Stirling's own settings are shared. Without the auth server (a local run with only Keycloak, for example) Stirling is open on its local address; a deployment leaves it out then.

![Stirling-PDF after the sign-in: its start page, with no login of its own](../assets/screenshots/stirling-home-light.webp){ .shot loading=lazy }

Administrators see the state on the services page:

![The services page with the entry PDF tools](../assets/screenshots/stirling-services.webp){ .shot loading=lazy }

## Opening a PDF

Every file display of the app (`MudExFileDisplay`: the file preview, attachments, documents) offers *Open in PDF tools* for a PDF to users with `PdfTools.Use`. The action opens a new tab with the document already in Stirling, ready for its tools; it is not a viewer of the app. Without Stirling in the app host the permission does not exist, so nobody sees the action.

Stirling has no address that opens a document, so the app brings one along:

1. The click opens a new tab at once (no popup blocker stops it) and asks `GET /api/v1/pdf-tools/open` for the address of Stirling's page `coworkee-open.html` (users without the permission get 403).
2. The tab goes there, through the sign-in proxy (with its sign-in at the auth server the first time), and the page tells the app it is ready.
3. The app reads the file with the user's session and sends it with `postMessage` to that page's origin only; the page takes it only from the window that opened it and hands it to Stirling's own file input in a frame of the same origin. The address bar then shows Stirling, the document stays in Stirling's file list of that browser.

The app host writes the page into the container before Stirling starts (`CoworkeeApp.StirlingPdfOpenPage`, from the environment variable `COWORKEE_PDF_OPEN`, served from `/customFiles/static`): no volume, the same locally and in every deployment. It starts the image's own start script afterwards (`tini -- /scripts/init.sh`); an own image or tag in `UseStirlingPdf(...)` needs the same start script.

The action is a `MudExFileAction` of MudBlazor.Extensions registered in the client's services, which every `MudExFileDisplay` shows in its menu (also in dialogs, zip archives and the file manager); for a file shown from a stream it hands Stirling the blob address of the page. Its own file actions an app registers the same way:

```csharp
builder.Services.AddScoped(sp => new MudExFileAction
{
    Label = "Send to the archive",
    Icon = Icons.Material.Outlined.Archive,
    Condition = MudExFileAction.ForContentTypes("application/pdf"),
    OnClick = file => sp.GetRequiredService<ArchiveApi>().SendAsync(file.Url, file.FileName),
});
```

From own code: `PdfToolsFileAction` (client, scoped) has `AppliesTo(contentType, fileName)`, `FileAction` and `OpenAsync(url, fileName)` for an address the browser may read.

![The menu of a PDF in the file display with Open in PDF tools, dark (Mint)](../assets/screenshots/pdf-tools-file-action-dark.webp){ .shot loading=lazy }

![A PDF of the app opened in the PDF tools: Stirling with the document in its viewer and its tools beside it](../assets/screenshots/stirling-opened-pdf-light.webp){ .shot loading=lazy }

## Security

Stirling runs without its login, so the app host closes what users of different tenants should not reach (checked against 3.6.1):

- **No server-side loading of addresses.** URL to PDF is off and removed (`SYSTEM_ENABLEURLTOPDF=false`, `ENDPOINTS_TOREMOVE=url-to-pdf`; Stirling calls it internal only), HTML and Markdown conversions load no remote resources (`SYSTEM_HTML_URLSECURITY_LEVEL=MAX` with an empty allow list), signature validation fetches no certificates from the network (`SECURITY_VALIDATION_ALLOWAIA=false`).
- **No shared automations.** Stirling keeps saved policies (automations), their sources and server processing folders in one store for everybody and lets anyone without its login write it: the Automation group is removed (`ENDPOINTS_GROUPSTOREMOVE=Automation`) and the sign-in proxy answers `/api/v1/policies`, `/api/v1/sources` and `/api/v1/processing-folders` with 404 (`CoworkeeApp.StirlingPdfBlockedPaths`). Document ingestion is off (`DOCPARSE_ENABLED=false`).
- **Admin and settings stay closed.** Without its login Stirling refuses its admin and settings endpoints (`/api/v1/admin/...`, users, teams, licence, database: 403), and the analytics switch is fixed by the environment, so nobody changes the server through them.

Change these settings in `UseStirlingPdf(stirling => ...)` only for an installation whose users all may reach the same Stirling and its network.

## Deployment

Stirling-PDF goes along to every target with the auth server (`--without stirlingpdf` leaves it out). Only the proxy gets a public address.

| Target | |
|---|---|
| Docker Compose | `stirlingpdf-signin` listens on `127.0.0.1:8108` for the reverse proxy in front (`<app>-stirlingpdf-signin-url`); Stirling stays on the compose network |
| Azure Container Apps | the proxy is the external ingress (`https://stirlingpdf-signin.<environment domain>`), Stirling internal, one replica with 1 CPU and 2 GiB (Java with LibreOffice and OCRmyPDF; its docs suggest 4 GB for heavy use: raise it in `UseStirlingPdf(...)`) |
| Kubernetes | the container and the proxy like the other tools |

The proxy waits up to five minutes for an answer (`OAUTH2_PROXY_UPSTREAM_TIMEOUT=300s`), long enough for OCR of large scans.

## Limits

- No sign-in per user inside Stirling: no own settings per user, no saved automations (see [Security](#security)), no URL to PDF.
- One instance for all tenants; the files are not stored, but everyone with the permission uses the same Stirling.
- The image tag is fixed (`3.6.1`); test a new tag before you set it.
