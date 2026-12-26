# PDF tools (Stirling-PDF)

[Stirling-PDF](https://www.stirlingpdf.com/) is a self-hosted web app with more than 50 PDF tools: merge, split, rotate, compress, convert to and from Office and images, OCR, sign, redact, watermark and more. `options.UseStirlingPdf()` runs it next to the app for the users. The files are processed on your servers and not kept.

It is a tool for people, not a render engine: the app's PDF templates are still rendered by Gotenberg ([PDF templates](../modules/pdf.md)).

## Turning it on

```csharp
var app = builder.AddCoworkeeApp("myapp", options => options.UseStirlingPdf());
```

`coworkee new --stirling-pdf`, `coworkee add stirlingPdf` (and `coworkee remove stirlingPdf`), the option `"stirlingPdf": true` of a spec and the card *PDF tools (Stirling-PDF)* in the Studio do the same. It is off by default. `UseStirlingPdf(stirling => ...)` lets you change the container, for example another image tag or more OCR languages:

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

The app host switches off what Stirling sends out or asks for itself:

- `SECURITY_ENABLELOGIN=false`: the proxy decides who gets in.
- `SYSTEM_ENABLEANALYTICS`, `SYSTEM_ENABLEPOSTHOG` and `SYSTEM_ENABLESCARF` `false`: no usage data.
- `SYSTEM_SHOWUPDATE=false`: no update check; the tag is pinned.
- `SYSTEM_ENABLEFEEDBACK=false`: no feedback to Stirling.
- `SYSTEM_SHOWSETTINGSWHENNOLOGIN=false`: without Stirling's login every user would see the server settings.

The proxy passes its session cookie on to Stirling, and that cookie grows with the permissions of the user (7 KB for an administrator). Stirling's limit for the request header is 8 KB, and it would answer such a user with 431. `SERVER_MAX_HTTP_REQUEST_HEADER_SIZE=64KB` raises the limit.

![The card PDF tools (Stirling-PDF) in Coworkee Studio, found with the filter](../assets/screenshots/studio-pdf-tools-dark.webp)

## Sign-in

Stirling-PDF offers OAuth2/OIDC sign-in in its free plan, but that plan is limited to 5 users, and every user who signs in becomes a user of Stirling ([plans and licences](https://docs.stirlingpdf.com/Server/Licensing/Plans-and-Licences/)). So the app handles it like the tools without single sign-on: Stirling runs with its login switched off and is reachable only through oauth2-proxy (`stirlingpdf-signin`), which signs the browser in at the app's auth server ([Tools sign in at the auth server](aspire.md#tools-sign-in-at-the-auth-server)). This way there is no user limit, and you need no licence.

Unlike the administrator tools, the PDF tools are not limited to the administrators of the system tenant. The client `{app}-stirlingpdf` has `Permission = "PdfTools.Use"` (`AuthClientOptions.Permission`), and the auth server lets in users of every tenant who hold that permission, through a role, a group or a grant of their own. A client with `Permission` and `SystemAdministratorsOnly` requires both.

The proxy refreshes its session every five minutes. At every sign-in and refresh the auth server reads the permission from the database, not from its cache. Whoever loses the permission therefore loses the PDF tools at the next refresh, within five minutes, even if the change was made in another process and there is no Redis to tell the auth server.

| | |
|---|---|
| Permission | `PdfTools.Use` (`Coworkee.Contracts.Pdf.PdfToolsPermissions.Use`), group *PDF tools*. The api and the auth server define it only while the app host lists Stirling (`Coworkee:Services:stirlingpdf-signin:Url`), so apps without it see no new permission. The administrator role has it like every permission; give it to other roles under *Administration > Roles* |
| Navigation | no entry of its own: users open a PDF of the app in the PDF tools from the file viewer ([Opening a PDF](#opening-a-pdf)). An administrator who wants an entry adds a link to `/api/v1/pdf-tools` in the [navigation editor](../ui/client.md#navigation-editor); the address sends users with the permission to Stirling |
| Services page | administrators find it on *Administration > System > Services* as *PDF tools*, with its state |

Everyone who gets in works as Stirling's one (anonymous) user, so Stirling's own settings are shared by all. Without the auth server (a local run with only Keycloak, for example) Stirling is open on its local address; a deployment leaves it out then.

![Stirling-PDF after the sign-in: its start page, with no login of its own](../assets/screenshots/stirling-home-light.webp){ .shot loading=lazy }

Administrators see the state on the services page:

![The services page with the entry PDF tools](../assets/screenshots/stirling-services.webp){ .shot loading=lazy }

## Opening a PDF

Every file display of the app (`MudExFileDisplay`: the file preview, attachments, documents) offers *Open in PDF tools* for a PDF to users with `PdfTools.Use`. The action opens a new tab with the document already in Stirling, ready for its tools; it is not a viewer of the app. Without Stirling in the app host the permission does not exist, so nobody sees the action.

Stirling has no address that opens a document, so the app adds one:

1. The click opens a new tab at once (no popup blocker stops it) and asks `GET /api/v1/pdf-tools/open` for the address of Stirling's page `coworkee-open.html` (users without the permission get 403).
2. The tab goes there, through the sign-in proxy (the first time with the sign-in at the auth server), and the page tells the app that it is ready.
3. The app reads the file with the user's session and sends it with `postMessage` to that page's origin only. The page accepts it only from the window that opened it and passes it to Stirling's own file input in a frame of the same origin. The address bar then shows Stirling, and the document stays in Stirling's file list in that browser.

The app host writes the page into the container before Stirling starts (`CoworkeeApp.StirlingPdfOpenPage`, from the environment variable `COWORKEE_PDF_OPEN`, served from `/customFiles/static`). This needs no volume and works the same locally and in every deployment. Afterwards it runs the image's own start script (`tini -- /scripts/init.sh`), so an image or tag of your own in `UseStirlingPdf(...)` needs the same start script.

The action is a `MudExFileAction` of MudBlazor.Extensions, registered in the client's services. Every `MudExFileDisplay` shows it in its menu (also in dialogs, zip archives and the file manager). For a file shown from a stream it passes the blob address of the page to Stirling. An app registers its own file actions in the same way:

```csharp
builder.Services.AddScoped(sp => new MudExFileAction
{
    Label = "Send to the archive",
    Icon = Icons.Material.Outlined.Archive,
    Condition = MudExFileAction.ForContentTypes("application/pdf"),
    OnClick = file => sp.GetRequiredService<ArchiveApi>().SendAsync(file.Url, file.FileName),
});
```

To open a PDF from your own code, use `PdfToolsFileAction` (client, scoped). It has `AppliesTo(contentType, fileName)`, `FileAction` and `OpenAsync(url, fileName)` for an address the browser may read.

![The menu of a PDF in the file display with Open in PDF tools, dark (Mint)](../assets/screenshots/pdf-tools-file-action-dark.webp){ .shot loading=lazy }

![A PDF of the app opened in the PDF tools: Stirling with the document in its viewer and its tools beside it](../assets/screenshots/stirling-opened-pdf-light.webp){ .shot loading=lazy }

## Security

Stirling runs without its login, so the app host closes off what users of different tenants should not reach (checked against 3.6.1):

- **No server-side loading of addresses.** URL to PDF is switched off and removed (`SYSTEM_ENABLEURLTOPDF=false`, `ENDPOINTS_TOREMOVE=url-to-pdf`; Stirling itself says it is for internal use only). HTML and Markdown conversions load no remote resources (`SYSTEM_HTML_URLSECURITY_LEVEL=MAX` with an empty allow list), and signature validation fetches no certificates from the network (`SECURITY_VALIDATION_ALLOWAIA=false`).
- **No shared automations.** Stirling keeps saved policies (automations), their sources and server processing folders in one store for everybody, and with its login switched off anyone can write to it. The Automation group is therefore removed (`ENDPOINTS_GROUPSTOREMOVE=Automation`), and the sign-in proxy answers `/api/v1/policies`, `/api/v1/sources` and `/api/v1/processing-folders` with 404 (`CoworkeeApp.StirlingPdfBlockedPaths`). Document ingestion is off (`DOCPARSE_ENABLED=false`).
- **Admin and settings stay closed.** With its login switched off, Stirling refuses access to its admin and settings endpoints (`/api/v1/admin/...`, users, teams, licence, database: 403). The analytics switch is fixed by the environment. So nobody can change the server through them.

Change these settings in `UseStirlingPdf(stirling => ...)` only if all users of the installation may reach the same Stirling and its network.

## Deployment

Stirling-PDF is deployed with every target when there is an auth server (`--without stirlingpdf` leaves it out). Only the proxy gets a public address.

| Target | |
|---|---|
| Docker Compose | `stirlingpdf-signin` listens on `127.0.0.1:8108` for the reverse proxy in front (`<app>-stirlingpdf-signin-url`); Stirling stays on the compose network |
| Azure Container Apps | the proxy is the external ingress (`https://stirlingpdf-signin.<environment domain>`), Stirling internal, one replica with 1 CPU and 2 GiB (Java with LibreOffice and OCRmyPDF; its docs suggest 4 GB for heavy use: raise it in `UseStirlingPdf(...)`) |
| Kubernetes | the container and the proxy like the other tools |

The proxy waits up to five minutes for an answer (`OAUTH2_PROXY_UPSTREAM_TIMEOUT=300s`), long enough for OCR of large scans.

## Limits

- There is no sign-in per user inside Stirling: no settings per user, no saved automations (see [Security](#security)) and no URL to PDF.
- There is one instance for all tenants. The files are not stored, but everyone with the permission uses the same Stirling.
- The image tag is fixed (`3.6.1`); test a new tag before you set it.
