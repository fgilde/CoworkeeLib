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
| `midway` | Midway (image `ghcr.io/fgilde/midway`) with its UI and API, a forward proxy (listener `outbound`, HTTPS decrypted) and a capture listener (`capture`, answers every request with `200 {"ok":true}`). Its data directory (rules, settings and the certificate authority HTTPS is decrypted with) lives in the volume of the app, so the CA stays the same |
| `midway-signin` | oauth2-proxy in front of the UI, the way in for browsers |

## Sign-in

Midway's UI is reached through its sign-in proxy only, like Kibana, Redis Commander and Prometheus: oauth2-proxy signs the browser in at the app's auth server, and only administrators of the system tenant get in (the client `{app}-midway` is `SystemAdministratorsOnly`, the session is checked again every five minutes). Midway itself runs without a sign-in of its own; its API and listeners are reachable inside the app's network only. See [Tools sign in at the auth server](aspire.md#tools-sign-in-at-the-auth-server).

![Opening Midway starts at the sign-in page of the app (the auth server), dark](../assets/screenshots/tools-signin-dark.webp){ .shot loading=lazy }

## Outgoing calls through Midway

The services get Midway's addresses from the app host (`Coworkee:Midway`):

| Key | |
|---|---|
| `Url` | Midway's UI and API as the services reach it; the certificate authority comes from `{Url}/api/ca.crt` |
| `ProxyUrl` | the forward proxy |
| `CaptureUrl` | the capture listener |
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
| Azure Container Apps | the UI is the container app's ingress, internal only (`https://midway.internal.<environment domain>`); `midway-signin` is the only external address (`Coworkee__Services__midway-signin__Url` lists it on the *Services* page). The forward proxy and the capture listener are `additionalPortMappings` of plain TCP (an HTTP ingress does not pass `CONNECT` on), internal only: `http://midway:9000` and `http://midway:9001` inside the environment. One replica, the data directory on Azure Files |
| Docker Compose | `midway` exposes its ports to the compose network only; `midway-signin` listens on `127.0.0.1:8104` for the reverse proxy in front. Data in `<app>-midway-data` |

## Limits

- Only clients of `IHttpClientFactory` go through Midway (and handlers given to `MidwayRouting.Attach`); a library with its own `HttpClient` calls out directly.
- Midway runs without a sign-in of its own behind its proxy: services inside the app's network can read its API. Keep the network of the app closed.
- The image is `ghcr.io/fgilde/midway:latest`, pulled on every start; pin a tag with `UseMidway(m => m.WithImageTag("..."))` for a deployment that must not change by itself.
