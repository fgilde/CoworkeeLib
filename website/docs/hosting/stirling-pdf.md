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

The app host switches off what Stirling sends out or asks itself: `SECURITY_ENABLELOGIN=false` (the proxy decides who gets in), `SYSTEM_ENABLEANALYTICS`, `SYSTEM_ENABLEPOSTHOG` and `SYSTEM_ENABLESCARF` `false` (no usage data), `SYSTEM_SHOWUPDATE=false` (no update check; the tag is pinned), `SYSTEM_ENABLEFEEDBACK=false` (no feedback to Stirling) and `SYSTEM_SHOWSETTINGSWHENNOLOGIN=false` (without its login every user would see the server settings).

## Sign-in

Stirling-PDF offers OAuth2/OIDC sign-in in its free plan, but that plan is limited to 5 users, and every user who signs in becomes a user of Stirling ([plans and licences](https://docs.stirlingpdf.com/Server/Licensing/Plans-and-Licences/)). So the app does it the way it does for the tools without single sign-on: Stirling runs with its login switched off and is reachable only through oauth2-proxy (`stirlingpdf-signin`), which signs the browser in at the app's auth server ([Tools sign in at the auth server](aspire.md#tools-sign-in-at-the-auth-server)). There is no user limit and no licence.

Unlike the administrator tools, the client `{app}-stirlingpdf` does not let only the administrators of the system tenant in: it carries `Permission = "PdfTools.Use"` (`AuthClientOptions.Permission`), and the auth server lets in users of every tenant who hold that permission, through a role, a group or a grant of their own. The proxy refreshes its session every five minutes; whoever loses the permission loses the PDF tools within minutes.

| | |
|---|---|
| Permission | `PdfTools.Use` (`Coworkee.Contracts.Pdf.PdfToolsPermissions.Use`), group *PDF tools*. The api and the auth server define it only while the app host lists Stirling (`Coworkee:Services:stirlingpdf-signin:Url`), so apps without it see no new permission. The administrator role has it like every permission; give it to other roles under *Administration > Roles* |
| Navigation | the entry *PDF tools* for everyone with the permission; it opens `/api/v1/pdf-tools`, which sends the browser to Stirling's address, in a new tab |
| Services page | administrators find it on *Administration > System > Services* as *PDF tools*, with its state |

Everyone who gets in works as Stirling's one (anonymous) user: Stirling's own pipelines and settings are shared. Without the auth server (a local run with only Keycloak, for example) Stirling is open on its local address; a deployment leaves it out then.

## Deployment

Stirling-PDF goes along to every target with the auth server (`--without stirlingpdf` leaves it out). Only the proxy gets a public address.

| Target | |
|---|---|
| Docker Compose | `stirlingpdf-signin` listens on `127.0.0.1:8108` for the reverse proxy in front (`<app>-stirlingpdf-signin-url`); Stirling stays on the compose network |
| Azure Container Apps | the proxy is the external ingress (`https://stirlingpdf-signin.<environment domain>`), Stirling internal, one replica with 1 CPU and 2 GiB (Java with LibreOffice and OCRmyPDF; its docs suggest 4 GB for heavy use: raise it in `UseStirlingPdf(...)`) |
| Kubernetes | the container and the proxy like the other tools |

The proxy waits up to five minutes for an answer (`OAUTH2_PROXY_UPSTREAM_TIMEOUT=300s`), long enough for OCR of large scans.

## Limits

- No sign-in per user inside Stirling: no own pipelines or settings per user.
- One instance for all tenants; the files are not stored, but everyone with the permission uses the same Stirling.
- The image tag is fixed (`3.6.1`); test a new tag before you set it.
