# Coworkee.Widgets.Server

The API side of Coworkee widgets: it serves the widgets app and its loader to any site, the manifest, a preview page per widget and one public
boot call with the theme and the texts.

```csharp
// the API's module: [DependsOn(typeof(CoworkeeWidgetsServerModule))]
context.Services.AddCoworkeeWidgetsHost(WidgetCatalog.Register); // the same registration the widgets app uses
```

```html
<!-- any page -->
<script src="https://api.example/widgets/cw.js" data-key="pk_..." data-culture="de" data-theme="auto"></script>
<cw-order-list page-size="5"></cw-order-list>
```

- `GET /widgets/cw.js`: the loader; `data-key`, `data-culture`, `data-theme` and `data-api` (default: the script's origin) configure it.
- `GET /widgets/manifest.json`: the widgets with their attributes, events and CSS parts.
- `GET /widgets/frame?tag=&attrs=&key=&theme=&culture=&hostile=1&events=`: a preview page with one widget; only the app's own pages
  (`PublicUrl`, `AppOrigins`) may frame it, and it posts its height and the widget's events to them only.
- `GET /widgets/login?origin=&key=&silent=0|1&culture=`: the popup sign-in behind `cw.login()` (code + PKCE with the public client `ClientId`).
  It signs in only for sites the widget origins allow, asks each user once per site ("{site} wants to use {app} as {user}"), and posts the
  token to the opener at that site only. `cw.logout()` drops it; the token stays in the page's memory.
- `GET /api/v1/widgets/origins/check?origin=` (anonymous): may the site sign in. `GET`/`PUT /api/v1/widgets/consents?origin=`: the signed-in
  user's own consent for a site (his client value; no global value counts, so nobody consents for others).
- `GET /api/v1/widgets`: base address, manifest and the OData sets with their entity type names. `GET /api/v1/widgets/boot`: theme and texts.
  `GET /api/v1/widgets/captcha`: the widget captcha's provider and public site key, or nothing.
- `.AllowWidgetAnonymous(captcha: true)` on an app's endpoint opens it to anonymous widgets: CORS after the settings below, rate limits per visitor
  and per site, 403 for refused sites and addresses, and with `captcha` the token of the captcha chosen as *Captcha on web components* in the header
  `X-Captcha-Token`. Callers with a key or token skip the site and address checks; their key's own rules apply.
- `Coworkee:Widgets:Anonymous`: `PermitLimit` (60 per minute and visitor) and `OriginPermitLimit` (600 per minute and site). Stored rate limit rules
  win over `Coworkee:RateLimiting:Policies:widgets`/`widgetsOrigin`, which win over these values.
- Section `Coworkee:Widgets`: `PublicUrl`, `BasePath` (`/widgets`, the widgets app's `StaticWebAssetBasePath`), `AppOrigins` (the web app's
  origins: they count as the app's own), `ClientId` (`widgets`), `AppName` (on the login page). The Aspire app host writes them with
  `app.WithWidgets(api)`.
- Global settings (group *Web components*): `Widgets.Origins` (sites that may embed the widgets and sign in, one per line),
  `Widgets.OnlyListedOrigins` (anonymous widgets only on those sites, the sites of publishable keys and the app's own) and `Widgets.AllowedIpRanges`
  (networks anonymous widgets answer). CORS follows them and the origins of active publishable keys at once, without a restart.

Part of [Coworkee](https://framework.coworkee.de/), a modular application framework for .NET 10, Blazor and Aspire.

```bash
dotnet add package Coworkee.Widgets.Server
```
