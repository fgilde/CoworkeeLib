# Uptime Kuma

[Uptime Kuma](https://uptime.kuma.pet/) (MIT) watches whether the services of the app answer and shows it on a public status page. `options.UseUptimeKuma()` runs it next to the app. On every start it is set up automatically: the app's administrator, a monitor for every service and tool, and the status page.

## Turning it on

```csharp
var app = builder.AddCoworkeeApp("myapp", options => options.UseUptimeKuma());
```

`coworkee new --uptime-kuma`, `coworkee add uptimeKuma` (and `coworkee remove uptimeKuma`), the option `"uptimeKuma": true` of a spec and the card *Uptime Kuma* in the Studio do the same. `UseUptimeKuma(kuma => ...)` lets you change the container, for example another image tag or a volume on Azure:

```csharp
options.UseUptimeKuma(kuma => kuma.WithImageTag("2.5.13"));
```

What the app host starts:

| Resource | |
|---|---|
| `uptimekuma` | Uptime Kuma (image `louislam/uptime-kuma:2.5.13-slim`, `CoworkeeApp.UptimeKumaImage`/`UptimeKumaTag`) with SQLite in the volume `<app>-uptimekuma-data` (none with `--Coworkee:EphemeralInfrastructure=true`) |
| `uptimekuma-signin` | oauth2-proxy in front of it, with the auth server only (see [Sign-in](#sign-in)) |

## What is set up

Uptime Kuma has no REST API for its setup; its web UI talks to it over socket.io. The app host therefore replaces the container's command with a short script (`node -e`, the script itself is passed base64 encoded in the variable `COWORKEE_KUMA_SETUP`). The script starts Kuma in the same process and then uses that socket.io API as the browser does. It runs on every start and changes only what differs:

| | |
|---|---|
| Administrator | Kuma's one user is the app's administrator (`options.Administrator`, in a deployment `<app>-admin-email` and `<app>-admin-password`). When the password or email changes, the next start applies it again, like Grafana's |
| Monitors | an HTTP monitor for every entry of the *Services* page: the services (`<app>-api`, `<app>-auth`, `<app>-web`, ...) at their health check `/health` (2xx counts as up), the tools (Keycloak, Grafana, the sign-in proxies of n8n, Redis Commander, ...) at their address, where any answer below 500 counts (a sign-in page or a redirect means the tool runs). Every minute, one retry before a monitor goes down. Kuma reaches them over the container network, not at the browser's addresses |
| Status page | `/status/<app>` with the title of the app and the group **Services** that lists the monitors |
| Settings | behind the sign-in proxy Kuma's own login is switched off (*Settings > Security > Disable Auth*); the primary base URL (links in notifications) is the address of Kuma or its proxy |

The monitors created by the setup have the description *Provisioned by Coworkee*. When a service is gone (a tool switched off), its monitor is removed on the next start; when an address changes, the monitor is replaced (its history starts again).

Monitors you add yourself, other groups of the status page and its texts, logo and colors stay as you set them; only the group **Services** follows the app. You set up notifications (mail, Slack, Teams, Telegram, webhooks and many more) in Kuma under *Settings > Notifications* and assign them to the monitors.

![The status page of the app: the services and tools with their uptime, open without sign-in (light)](../assets/screenshots/uptime-kuma-status-light.webp){ .shot loading=lazy }

## Sign-in

Uptime Kuma has no single sign-on. With the auth server, oauth2-proxy (`uptimekuma-signin`) signs the browser in there: only administrators of the system tenant get in (the client `{app}-uptimekuma` is `SystemAdministratorsOnly`), and Kuma behind the proxy has its own login switched off, so every administrator works as its one user. See [Tools sign in at the auth server](aspire.md#tools-sign-in-at-the-auth-server).

The proxy lets these paths through without sign-in, so everybody can open the status page: `/status/...`, `/api/status-page/...` (the data of the page), `/api/badge/...` (badges for a README), and the page's assets (`/assets/`, `/upload/`, icons, `manifest.json`, `/api/entry-page`). Kuma's socket.io API, everything the dashboard does, always needs the sign-in.

Without the auth server Kuma keeps its own login, with the app's administrator.

![The dashboard of Uptime Kuma behind the sign-in: every service of the app with its heartbeats (dark)](../assets/screenshots/uptime-kuma-dashboard-dark.webp){ .shot loading=lazy }

## Deployment

Uptime Kuma is deployed with every target (`--without uptimekuma` leaves it out). The monitors point at the addresses of the deployment.

| Target | |
|---|---|
| Docker Compose | `uptimekuma-signin` listens on `127.0.0.1:8106` for the reverse proxy in front (`<app>-uptimekuma-signin-url`), Kuma itself without an auth server (`<app>-uptimekuma-url`). Data in `<app>-uptimekuma-data`. The monitors use the names of the compose network (`http://<app>-api:8080/health`) |
| Azure Container Apps | the proxy is the external ingress (`https://uptimekuma-signin.<environment domain>`, listed on the *Services* page), Kuma internal, one replica. The monitors use the apps' addresses in the environment. **No volume**: Kuma writes its SQLite in WAL mode, which needs shared memory that a file share over SMB does not offer (the same reason SigNoz's ClickHouse has none). The setup builds everything again on each start, but the uptime history, incidents and what you changed by hand are lost after a restart or a new revision |
| Kubernetes | the container with a persistent volume for `/app/data`, like the other tools |

To keep the history on Azure, mount an NFS share (Azure Files premium, an environment in a virtual network) at `/app/data` in `UseUptimeKuma(kuma => ...)`; SMB shares are not safe for it.

## Limits

- One user: Kuma has no users with roles. Every administrator who signs in through the proxy works as that user.
- The setup knows the services of the app host. Monitors of external systems (a payment provider, the mail server) are added in Kuma; they stay.
- The image tag is fixed (`2.5.13-slim`, without the embedded MariaDB and Chromium); the setup uses Kuma's socket.io API, which a major version may change, so test a new tag before you set it.
