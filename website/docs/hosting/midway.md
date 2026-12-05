# Midway

[Midway](https://fgilde.github.io/Midway/) is a debugging proxy like Fiddler: its UI shows every request it passes on, with headers and bodies, and its rules pause, change, mock, delay or fail them. `options.UseMidway()` runs it next to the app. While an administrator switches the setting on, the outgoing calls of the services (webhook deliveries, external APIs) go through it, and its capture listener is a target for webhook tests.

## Turning it on

```csharp
var app = builder.AddCoworkeeApp("myapp", options => options.UseMidway());
```

`coworkee new --midway`, `coworkee add midway` (and `coworkee remove midway`), the option `"midway": true` of a spec and the card *Midway* in the Studio do the same. `UseMidway(midway => ...)` takes everything [Nextended.Aspire.Hosting.Midway](https://fgilde.github.io/Nextended/projects/aspire-midway) offers, rules for example:

```csharp
options.UseMidway(midway => midway
    .WithLatency("POST https://api.partner.example/**", TimeSpan.FromSeconds(2))
    .WithMaxExchanges(20_000));
```

What the app host starts:

| Resource | |
|---|---|
| `midway` | Midway (image `ghcr.io/fgilde/midway:v0.1.5`, `CoworkeeApp.MidwayImageTag`) with its UI and API, a forward proxy (listener `outbound`, HTTPS decrypted) and a capture listener (`capture`, answers every request with `200 {"ok":true}`, also on the UI's port under `/capture/capture/...`). Its data directory (rules, settings and the certificate authority HTTPS is decrypted with) lives in the volume of the app, so the CA stays the same |

## Sign-in

Midway signs the browser in at the app's auth server itself (OpenID Connect, like Grafana and WebDataStudio): only administrators of the system tenant get in, as Midway's admins (the client `{app}-midway` is `SystemAdministratorsOnly`; `MIDWAY_OIDC_ADMINS=admin`, everybody else is refused with `MIDWAY_OIDC_DEFAULT_ROLE=none`, and `MIDWAY_REQUIRE_AUTH` keeps Midway from starting without it). The sign-in guards the UI and its API only. The capture path `/capture/capture/...` on the same address stays open, so other systems can send their webhooks there, and so does the certificate authority (`/api/ca.crt`). See [Tools sign in at the auth server](aspire.md#tools-sign-in-at-the-auth-server).

![Opening Midway starts at the sign-in page of the app (the auth server), dark](../assets/screenshots/tools-signin-dark.webp){ .shot loading=lazy }

## Outgoing calls through Midway

The services get Midway's addresses from the app host (`Coworkee:Midway`):

| Key | |
|---|---|
| `Url` | Midway's UI and API as the services reach it; the certificate authority comes from `{Url}/api/ca.crt` |
| `ProxyUrl` | the forward proxy |
| `CaptureUrl` | the capture listener on the UI's port (`{Url}/capture/capture`) |
| `RouteOutgoingRequests` | the default of the setting below (`false`) |

With them, the tab *System* of the settings page (*Administration > System > Site Settings* in a generated app, `/cw/admin/settings`) shows the group **Midway** with the setting **Route outgoing requests through Midway** (`Midway.RouteOutgoingRequests`, global, off by default). Without them (no Midway in the app host, or a deployment without it) the setting does not exist and nothing goes through Midway.

Switched on, the clients of `IHttpClientFactory` in every service send their calls through Midway's forward proxy: webhook deliveries, calls to external APIs, everything the app's code sends with a client from the factory. It applies at runtime, without a restart: every service reads the setting every few seconds (at once on the instance that saved it, through Redis on the others). Calls inside the system go out directly: loopback, host names without a dot (`demo-api`), `*.internal`, `*.local` and Midway itself. Clients made with `new HttpClient()` are not affected; `MidwayRouting.Attach(handler)` gives such a handler the same switch.

Saving the setting is audited like every setting, and the settings page of every administrator shows the new value at once. The service logs a warning when calls start going through Midway and when they go out directly again.

!!! warning "Midway records everything"
    Midway keeps headers and bodies of every call it passes on: tokens, API keys, personal data. Whoever switches the setting on is responsible for that; switch it off again after debugging. Recorded exchanges live in Midway's memory only (*Clear recording* in the dashboard or the UI empties it).

**Precedence**: a value an administrator saved wins. Without one, `Coworkee:Midway:RouteOutgoingRequests` (configuration, or `services.Configure<CoworkeeMidwayOptions>(o => o.RouteOutgoingRequests = true)` in code) is the default, which *Reset* goes back to. When it is `true` but the app host wired no Midway, the service logs a warning at start and sends everything directly.

![The group Midway on the tab System of the settings page (Forest)](../assets/screenshots/midway-setting-light.webp){ .shot loading=lazy }

### HTTPS

Midway decrypts HTTPS: it answers the TLS handshake with a certificate of its own certificate authority, so it can record the request and pass it on. Nothing trusts that CA machine-wide. When the setting is switched on, each service downloads the CA from `{Url}/api/ca.crt` and pins it; a proxied client then accepts a certificate that fails the normal check only when its only fault is the unknown chain, Midway routes at that moment and the chain ends in exactly that CA. A wrong host name and every other error stay refused, and a client with a certificate check of its own keeps it (it runs first). When the CA cannot be downloaded, HTTPS calls through Midway fail until the setting is switched on again (the service logs why).

![A webhook delivery through the forward proxy, HTTPS decrypted: TLS 1.3, SNI example.com, the signed headers](../assets/screenshots/midway-outbound-dark.webp){ .shot loading=lazy }

### Webhooks

Webhook deliveries keep their network protection while they go through Midway: the delivery's destination is checked as always (public addresses only, unless private networks are allowed), and only then the connection goes to exactly Midway's forward proxy. See [Testing with Midway](../modules/webhooks.md#testing-with-midway) for the capture listener.

![The capture listener recorded a products.updated delivery with its JSON body](../assets/screenshots/midway-capture-dark.webp){ .shot loading=lazy }

## Deployment

Midway goes along when the app has an auth server (`--without midway` leaves it out); without one a deployment leaves it out, and the setting does not exist there.

| Target | |
|---|---|
| Azure Container Apps | the UI is the container app's external ingress (`https://midway.<environment domain>`, listed on the *Services* page), with its sign-in; webhooks of other systems go to `https://midway.<environment domain>/capture/capture/...`. The forward proxy and the capture listener's own port are `additionalPortMappings` of plain TCP (an HTTP ingress does not pass `CONNECT` on), internal only: `http://midway:9000` and `http://midway:9001` inside the environment. One replica, the data directory on Azure Files |
| Docker Compose | `midway` listens with its UI on `127.0.0.1:8104` for the reverse proxy in front, its listeners on the compose network only. Data in `<app>-midway-data` |

## Limits

- Only clients of `IHttpClientFactory` go through Midway (and handlers given to `MidwayRouting.Attach`); a library with its own `HttpClient` calls out directly.
- The capture path takes requests from anybody who knows Midway's address; what arrives there is recorded like every exchange. Its answer is always the listener's fixed one.
- The image tag is fixed (`v0.1.5`); `UseMidway(m => m.WithImageTag("..."))` takes another.
