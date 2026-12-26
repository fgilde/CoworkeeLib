# Authentication and Keycloak

Three hosts are involved in signing a user in:

```mermaid
sequenceDiagram
    participant B as Browser
    participant W as Web (BFF)
    participant A as Auth server
    participant K as Keycloak
    participant API as API
    B->>W: /bff/login
    W->>A: OpenID Connect, PKCE
    A-->>K: optional external login
    K-->>A: verified email
    A-->>W: code, tokens
    W-->>B: session cookie
    B->>W: /api/... with cookie
    W->>API: bearer token
```

| Host | Package | Job |
|---|---|---|
| Auth | `Coworkee.AuthServer` | OpenIddict server, sign-in, registration, password reset, two factor, account page, [sign-in providers](sign-in-providers.md) |
| Web | `Coworkee.Bff` | keeps tokens on the server, gives the browser a cookie, forwards `/api`, `/odata`, `/openapi`, the API docs (`/api-docs`, `/swagger`, `/scalar`, `/redoc`), `/mcp` and the prefixes of `Coworkee:Bff:ForwardedPrefixes` (`AddWeb` adds `/hubs` and `/admin/jobs`) |
| API | `Coworkee.AspNetCore` | validates bearer tokens (`AddCoworkeeApiAuthentication`) |

The browser never sees an access token. The sign-in and its tokens are kept in a session store on the server (Redis when a `redis` connection string is set, otherwise memory), and the cookie only holds a session key.

Requests from the client carry the `X-CSRF: 1` header, which `ApiClientBase` adds. The web host refuses a write (POST, PUT, PATCH, DELETE) that uses the session but lacks this header with `400`, on every route it forwards to the API (`/api`, `/odata`, `/openapi`, the API docs). If you write a client of your own that sends the session cookie, it has to send the header with its writes too.

These requests don't need the header:

- Requests with their own [API key](api-keys.md) (`X-Api-Key`, or `Authorization: Bearer cwk_…`). The web host forwards them without the session's token, so they act as that key alone.
- Requests to the paths of `Coworkee:Bff:CsrfExemptPaths` (unsubscribe links).
- Requests to the prefixes of `Coworkee:Bff:ForwardedPrefixes` (`/hubs`, `/admin/jobs`), whose clients cannot send the header. There, the cookie's `SameSite=Strict` keeps other sites out.

## Clients and scopes

The auth server creates its OpenID Connect clients from the configuration when it starts. With the [app host](../hosting/aspire.md) you don't have to set any of this. Without it, the configuration looks like this:

```json
"Coworkee": {
  "Auth": {
    "ApiScopes": { "myapp_api": "myapp_api" },
    "Clients": [{
      "ClientId": "myapp-web",
      "DisplayName": "MyApp",
      "Scopes": [ "myapp_api" ],
      "RedirectUris": [ "https://localhost:7300/signin-oidc" ],
      "PostLogoutRedirectUris": [ "https://localhost:7300/signout-callback-oidc" ]
    }]
  }
}
```

A client can have these keys as well:

| Key | Meaning |
|---|---|
| `ClientSecret` | makes it a confidential client |
| `ClientUri`, `LogoUrl`, `Description`, `ShowInLauncher` (default `true`) | its tile in the [app launcher](clients.md#app-launcher) |
| `SystemAdministratorsOnly` | only administrators of the system tenant sign in there, for tools that see every tenant's data |
| `AllowImpersonation` | allows sessions in which someone is signed in as another user ([Log in as](../features/identity.md#log-in-as-another-user)); all other clients answer `access_denied`. `AddWeb` sets it for the web client |

Outside development you have to configure `SigningCertificate` and `EncryptionCertificate`: a PKCS#12 file (`Path`) or its content as Base64 (`Base64`, e.g. from a secret), each with `Password`. All instances use the same ones.

### Auth server options

| `Coworkee:Auth:` | Default | Meaning |
|---|---|---|
| `DisplayName`, `LogoUrl` | `Coworkee` | app name and fallback logo of the account pages ([branding](clients.md#branding-of-the-account-pages)) |
| `Issuer` | the request's address | public base address that tokens name as their issuer; set it behind a proxy or with several instances |
| `DynamicBackchannel` | `false` | only with `Issuer`: the discovery document lists the token, keys and user info endpoints under the address of the request, and sign-in and sign-out under the issuer. That way tools in containers can reach the server under a different name than the browser |
| `AccessTokenLifetime` | 15 minutes | lifetime of access tokens; tokens of an ended impersonation also stay valid this long |
| `MaxImpersonationDuration` | 8 hours | longest *Log in as* session |
| `FrameAncestors` | none | origins of the same site that may frame the account pages (AirWorks windows) |
| `AllowHttp` | `false` | serves the endpoints over plain http (tests, a TLS proxy in front) |
| `DevelopmentCertificates` | `false` | uses the per-machine development certificates outside Development |
| `Design`, `AllowDesignChanges` | | the [sign-in pages](sign-in-pages.md#configuration) |
| `Passkeys` | | the [passkey options](passkeys.md#configuration) |
| `External`, `Login` | | the [sign-in providers](sign-in-providers.md) and the [sign-in rules](registration.md#sign-in-rules) |

## External login with Keycloak

Users can sign in with any OpenID Connect provider, and with Google, Microsoft, Entra ID, Apple, LinkedIn, Auth0, GitHub, Spotify and Discord. [Sign-in providers](sign-in-providers.md) describes every type, the helpers in code, the Aspire methods and the admin page where administrators add providers at runtime. In the configuration, each provider is a section under `Coworkee:Auth:External:Providers`:

```json
"Coworkee": {
  "Auth": {
    "External": {
      "Mode": "Both",
      "AutoProvision": true,
      "Providers": {
        "keycloak": {
          "Type": "Keycloak",
          "DisplayName": "Keycloak",
          "Authority": "https://keycloak.example.com/realms/myapp",
          "ClientId": "myapp-auth",
          "ClientSecret": "..."
        }
      }
    }
  }
}
```

| Setting | Meaning |
|---|---|
| `Type` | `OpenIdConnect` (default), `Keycloak`, `Microsoft`, `EntraId`, `Google`, `Apple`, `LinkedIn`, `Auth0`, `GitHub`, `Spotify`, `Discord`, see [Sign-in providers](sign-in-providers.md#types) |
| `Mode` | `Internal` password only, `External` providers only, `Both` (default); decides the sign-in methods while the setting `Auth.SignInMethods` is unset ([sign-in methods](sign-in-providers.md#sign-in-methods)) |
| `AutoProvision` | create a user on the first external sign-in if no account has that email address |
| `Scopes` | defaults to `openid profile email` |
| `RequireHttpsMetadata` | `false` only for a local Keycloak on http |
| `TrustEmail` | treat the provider's addresses as verified even without `email_verified` (for a provider you run yourself) |
| `BrowserUrl` | the address browsers sign in at when the auth server reaches the provider under a different one (a container address as `Authority`) |
| `ModeOverride` | under `External`: takes precedence over the settings `Auth.SignInMethods` and `Auth.LoginMode`; it lets the operator back in when nobody can sign in ([sign-in methods at runtime](registration.md#sign-in-methods-at-runtime)) |

On sign-in the auth server first looks for the linked external login, then for an account with the same email. If it finds neither, it creates a new account.

Linking by email requires that the provider vouches for the address (`email_verified` for OpenID Connect providers; each type's rule is in the [table of types](sign-in-providers.md#types)) or is configured with `TrustEmail`. Otherwise the sign-in is refused. New users follow the [registration settings](registration.md) and start without roles.

Locally, `options.UseKeycloak()` in the app host starts Keycloak with a realm for the app and configures all of this, including the provider of the type `Keycloak`.

![Keycloak sign-in page for the realm of the app](../assets/screenshots/keycloak.png){ .shot }

## Setup wizard or seed

A new installation needs a tenant and a first administrator. There are two ways to create them.

**Wizard.** The API answers `503 setup_required` until setup is done. Until then the Blazor client shows the setup page, which runs some checks and asks for the tenant, the administrator and the theme.

The setup page shows up whenever the database holds no system that has been set up:

- The database is empty and there is no seed (no `AddCoworkeeIdentitySeed`, or a template app whose demo users are switched off).
- A deployment has no first administrator (`<APP>_ADMIN_EMAIL` and `_ADMIN_PASSWORD` left empty).

Apps generated with demo users are set up by their migrations and never show it.

The page asks for the setup token. This is where you find it:

- **Local run** (`coworkee run`, Visual Studio, Coworkee Studio): the app host gives every service the same token (its own `Coworkee:SetupToken`, otherwise a new one per run). While the system is not set up, it prints `Setup token of <app>: <token> - open https://.../setup?token=...` on its console and writes the same line into the api's log. In the Aspire dashboard it adds a *Setup* link (with the token) to the web resource and the property *Setup token* to the api. Coworkee Studio shows the token with a copy button on the run card of the Create page and under *My apps*.
- **Deployment**: the token is the parameter `<app>-setup-token`. `coworkee deploy` fills it in `.env` (`<APP>_SETUP_TOKEN`) and shows it at the end when no administrator is set.
- **Without either**: the api generates a token at start and writes it to its log (`System is not set up yet. Setup token: ...`). You can also set `Coworkee:SetupToken` yourself.

A setup page that is still open in another tab switches to the app as soon as setup is done: it checks again when the tab gets the focus and when another tab finishes. Once the system is set up, the wizard never shows again (`/setup` goes to `/`).

**Seed.** `AddCoworkeeIdentitySeed` in the migrations service creates everything on the first start, so the wizard never appears. This is how the template does it.

```csharp
public static void Configure(IdentitySeedOptions seed)
{
    seed.TenantName = "MyApp";
    seed.Roles.Add(new SeedRole("Brand Manager", "Maintains brands", [CatalogPermissions.Brands.View, CatalogPermissions.Brands.Edit]));
    seed.Users.Add(new SeedUser("admin@example.com", password, "Ada", "Admin", IsAdmin: true));
    seed.Users.Add(new SeedUser("brands@example.com", password) { Roles = ["Brand Manager"] });
}
```

After the seed, and on every later run, the migrations run the [seed contributors](../fundamentals/persistence.md#seed-contributors) of the app. When a system is set up in the wizard, the api runs the modules' per-tenant contributors right away, in the background after the commit. Contributors of the migrations project and the role reconcile of `SyncRolesInDeployments` follow with the next migrations run.

## Account features

Registration is off by default. The setting `Account.AllowRegistration` turns it on; apps from the template seed it on (`--registration false` leaves it off). [Registration and sign-in rules](registration.md) describes the wizard, activation, allowed addresses, documents and the sign-in rules, and [Sign-in pages and designs](sign-in-pages.md) the layout, theme and media of the account pages.

Users change their password, two-step verification and [passkeys](passkeys.md) on the account page of the auth server, which the user menu links to. The password can also be changed through the API ([changing the own password](clients.md#changing-the-own-password)).

They change their email address in the app under *My profile › Security*. After they enter the current password, the new address gets a confirmation link and the old one a notice. The old address keeps working until the link is opened. If another account already uses the new address, no link is sent, but the answer is the same, so nobody learns which addresses exist.

On a user's page administrators edit everything about the user:

- user name, names, phone, address, language, active, email confirmed, roles, groups and the picture
- the email address itself (at once, either confirmed or with a confirmation mail; the old address gets a notice)
- the password (set one or send a reset link), and an invitation for users without a password
- lockout, reset of the two-step verification and external sign-ins

New users are created in a dialog. They either get an invitation by mail to choose a password, or an initial password.

Administrators also manage further clients and scopes in the app, end sessions at once and set password rules: see [Clients, sessions and password rules](clients.md).

The [security log](../modules/auditing.md#security-log) records every sign-in (also a failed one, with its reason), sign-out and lockout, and every change of password, address, two-step verification, passkeys, keys, roles and permissions. The user page links to the entries of the user.

## Security headers of the web app

`app.UseCoworkeeSecurityHeaders()` (before `UseStaticFiles` and `MapCoworkeeBff`) sends a Content-Security-Policy, `X-Content-Type-Options: nosniff` and `Referrer-Policy: strict-origin-when-cross-origin` with every response of the web host. The policy is made for the Blazor WebAssembly client:

| Directive | Sources | Why |
|---|---|---|
| `script-src` | `'self' 'wasm-unsafe-eval' 'unsafe-eval'` and the file viewer CDNs | WebAssembly, and BlazorJS of MudBlazor.Extensions evaluates script strings |
| `style-src` | `'self' 'unsafe-inline'` and the file viewer CDNs | MudBlazor positions with inline styles |
| `img-src` | `'self' data: blob: https:` | previews, logos and credits from other hosts, the tiles of the map viewer |
| `media-src`, `frame-src`, `object-src` | `'self' data: blob:` | `MudExFileDisplay` shows video and audio, and PDFs and other files in `object` or `iframe` |
| `connect-src` | `'self'` and the file viewer CDNs | the browser talks to this host, which forwards the API and the hubs, and loads viewer modules |
| `frame-ancestors` | `'self'` and `Coworkee:Bff:FrameAncestors` | the AirWorks host may frame the pages |
| `default-src`, `base-uri`, `form-action` | `'self'` | everything else may come from this host only |
| `font-src` | `'self' data:` | fonts served by the app itself |
| `worker-src` | `'self' blob:` | the service worker of the installable app and workers started from blob URLs |

`Coworkee:Bff:SecurityHeaders:FileViewerCdns` holds the file viewer CDNs (`https://cdn.jsdelivr.net`, `https://esm.sh`, `https://unpkg.com`). `MudExFileDisplay` loads the viewers of many types from there the first time it shows one (Word, Excel, PowerPoint, maps, 3D models, HEIC, PSD, Parquet, ...), so every file can be shown without further setup. The price is third-party script. If you don't want any in your app, clear the list; the app then loses the preview of those types (pictures, video, audio, PDF and text keep working):

```csharp
app.UseCoworkeeSecurityHeaders(headers => headers.FileViewerCdns.Clear());
```

The inline `onerror` fallback of `MudExFileDisplay` is not allowed. Its script differs per viewer, so no hash covers it. The only thing missing without it is that fallback message.

In Development `connect-src` also allows `http://localhost:*`, `ws://localhost:*` and `wss://localhost:*` (browser link and hot reload). Responses with their own policy (uploaded files, also when the web host forwards them from the API, and the loading screen logo) keep that policy and get no second one.

Administrators can set entries of the navigation and the app bar to [open another site in the layout](../ui/client.md#how-an-entry-opens). For signed-in users, pages (HTML responses) also allow the origins of these entries in `frame-src`: the scheme, the host in ASCII (punycode) and a port other than the default, and nothing else of the address.

The web host reads the entries from the API's client settings with the visitor's token and keeps them for 30 seconds for everyone. A changed navigation therefore applies to pages loaded after that. A page loaded earlier keeps the old list until it is reloaded (its frame page offers the reload). If you replace the policy, the origins are only added when your policy has a `frame-src` directive.

You add sources to a directive with `Coworkee:Bff:SecurityHeaders:Sources` or in the callback. `ContentSecurityPolicy` replaces the whole policy (you then have to set frame-ancestors yourself), and `ReferrerPolicy` replaces the referrer policy:

```csharp
app.UseCoworkeeSecurityHeaders(headers =>
{
    // the cloud pickers of the Files module
    // added to the configured sources: the app host puts some there (the LiveKit server of chat calls in connect-src)
    headers.Sources.TryAdd("script-src", []);
    headers.Sources["script-src"].AddRange(["https://apis.google.com", "https://js.live.net", "https://www.dropbox.com"]);
    headers.Sources.TryAdd("frame-src", []);
    headers.Sources["frame-src"].AddRange(["https://accounts.google.com", "https://docs.google.com", "https://onedrive.live.com", "https://login.microsoftonline.com", "https://www.dropbox.com"]);
});
```

```json
"Coworkee": { "Bff": { "SecurityHeaders": { "Sources": { "frame-src": [ "https://view.officeapps.live.com" ] } } } }
```

The [head script](../modules/settings.md#head-script) (a tag manager, analytics) runs under this policy. The layout runs inline JavaScript through `eval`, which `'unsafe-eval'` already allows. You only need entries for the hosts the script loads from, sends to and frames (`img-src` already allows every https address). For Google Tag Manager, for example:

```json
"Coworkee": { "Bff": { "SecurityHeaders": { "Sources": {
  "script-src": [ "https://www.googletagmanager.com" ],
  "connect-src": [ "https://*.google-analytics.com", "https://*.analytics.google.com", "https://*.googletagmanager.com" ],
  "frame-src": [ "https://www.googletagmanager.com" ]
} } } }
```

If you set your own `ContentSecurityPolicy` without `'unsafe-eval'`, inline head scripts do not run.

Uploads are streamed through the web host. Its forwarded routes accept bodies of any size, beyond Kestrel's limit of about 30 MB, and the API checks its own limit per endpoint (`Coworkee:Files:MaxFileSize`, the setting `Chat.MaxAttachmentMb`). `Coworkee:Bff:MaxRequestBodySize` (bytes) caps what the web host forwards.
