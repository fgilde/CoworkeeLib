# Deployment

The app host that runs the app on your machine also describes its deployment. `coworkee deploy` publishes it for a target: Docker Compose for a single Linux host, Azure Container Apps as Bicep, Kubernetes as a Helm chart.

The tools your app host uses are deployed too (Keycloak, Grafana with Prometheus, SigNoz, WebDataStudio, LibreTranslate, Ollama, Open WebUI, Kibana, AspireUI, Redis Commander, RedisInsight, RabbitMQ's management UI, n8n, Midway, Uptime Kuma, Stirling-PDF, Elsa Studio). A tool that keeps data gets a volume, and one with a web interface gets a public address.

| Target | Command | Status |
|---|---|---|
| Docker Compose | `coworkee deploy compose` | verified: a generated app with Keycloak, Grafana, WebDataStudio and LibreTranslate runs from the published files behind an HTTPS proxy; the seeded administrator signs in with the password and through Keycloak, Grafana shows the app's data, WebDataStudio opens the database, machine translation works. Ollama and AspireUI are published and checked in the files, not started |
| Azure Container Apps | `coworkee deploy azure` (`--apply` deploys, `--github` writes a deploy workflow) | Bicep generated with the tools, every file compiles with `az bicep build`; `--apply` deployed a real app with all tools (services, SQL Server, Keycloak, Grafana, WebDataStudio) to Azure Container Apps |
| Kubernetes | `coworkee deploy k8s` | Helm chart generated with the tools, `helm lint` and `kubeconform -strict` pass; not installed on a cluster |

## What changes in a deployment

Publishing runs the app host in publish mode with the environment `Production`. The app then differs from a local run:

| Local run | Deployment |
|---|---|
| Each service on its https endpoint | the public addresses behind your reverse proxy, as parameters `<app>-auth-url` and `<app>-web-url` (and `<app>-airworks-url`, `<app>-elsastudio-url`) |
| Development certificates for the tokens | two certificates from the parameters `<app>-signing-certificate` and `<app>-encryption-certificate` (PKCS#12 as Base64), the issuer is the public auth address |
| Demo users from `DemoUsers.cs` | one administrator from the parameters `<app>-admin-email` and `<app>-admin-password`, created by the migrations in an empty database (see [The first administrator](#the-first-administrator)) |
| Mailpit | your mail server from the parameters `<app>-smtp-host`, `-smtp-port`, `-smtp-username`, `-smtp-password` and `-smtp-from`; Mailpit only when you ask for it (see [Mail](#mail)) |
| Keycloak, Grafana, SigNoz, WebDataStudio, LibreTranslate, Ollama, Open WebUI, Kibana, AspireUI, Redis Commander, RedisInsight, RabbitMQ management, Prometheus, n8n, Midway, Uptime Kuma, Stirling-PDF | deployed as well, unless you leave one out (see [Tools](#tools)) |
| Files in `.data/blobs` | a volume `<app>-files`, shared by the services (Docker Compose) |
| Volumes named after the app host's folder | `<app>-postgres-data`, `<app>-redis-data`, ...: publishing again from another checkout finds the same data |

What stays the same:

- The migrations run once as their own service before the others start, and retry for a minute while the database server comes up. On Azure and Kubernetes they become a job.
- Every service has `/health` and `/alive`.
- The Data Protection keys of the services with a database are stored in that database. Api, auth server and workers share one key ring under the application name `Coworkee`, even when a library such as Elsa sets a name of its own.
- The web app keeps its sign-in sessions and their key ring in Redis.
- Aspire sets `ASPNETCORE_FORWARDEDHEADERS_ENABLED`, so the services read scheme and host from the proxy.

The migrations also create the first key of that ring, before the services start. If the API and the auth server started together on an empty ring, each would create a key of its own. Neither could read the other's secrets (a captcha or mail password saved in the app) until its ring reloads a day later. When two migration runs happen at once (two replicas), a database lock makes sure that only one key is created.

A service that meets a key it does not know logs an error naming the cause. Either the storage has the key but the service has not loaded it yet (restarting the service reloads the ring), or the storage does not have the key (the services do not share the key storage).

Aspire and Docker Compose start the services only after the migrations completed (`service_completed_successfully`). On Azure `coworkee deploy` starts the migrations job after the container apps, so the order is not enforced there. That is safe: the services cannot store a key before the job has created the table, and the job creates the key right after the migration.

## Tools

Every tool the app host uses goes into the deployment. You leave one out for a single deployment or for good:

```bash
coworkee deploy compose --without grafana --without ollama
```

```csharp
var app = builder.AddCoworkeeApp("shop", options => options.UseGrafana().DeployTool(CoworkeeTools.Grafana, false));
```

`--without` and `--with` set `Coworkee:Deploy:Tools:<tool>`, which takes precedence over `DeployTool`. The tools are `keycloak`, `mailpit`, `libretranslate`, `grafana`, `signoz`, `webdatastudio`, `ollama`, `aspireui`, `kibana`, `openwebui`, `elsastudio` (the workflow designer, a project of the app), `rediscommander`, `redisinsight`, `rabbitmq`, `prometheus`, `n8n`, `midway`, `uptimekuma` and `stirlingpdf`.

`--without rabbitmq` leaves out only the public address of RabbitMQ's management UI and its sign-in; the broker of the event bus is always deployed. `--without prometheus` leaves out Prometheus' sign-in proxy, not Prometheus itself, which Grafana needs. In your own app host code you check `app.Deploys(CoworkeeTools.Ollama)`, as the template does for Ollama and AspireUI.

| Tool | In the deployment |
|---|---|
| Keycloak | the realm of the app with the client of the auth server (the tools sign in at the auth server, not in the realm), and the first administrator as user with the role `Administrator`; the migrations update it on every deployment. Public address `<app>-keycloak-url`, data in `<app>-keycloak-data` (Keycloak's own file database), its console as `admin` with `KEYCLOAK_PASSWORD`. The demo users and the login theme stay local |
| Grafana | with Prometheus, Loki, Tempo and the collector; the app's dashboards and the configuration are built into the images (`<app>-grafana`, ...). The administrator signs in with the password or at the auth server. Public address `<app>-grafana-url`, data in `<app>-grafana-data`, `<app>-prometheus-data` and `<app>-loki-data`; Tempo keeps its traces in the container |
| SigNoz | with its collector and ClickHouse; configuration, dashboards and alert rules are built into the images. Administrators of the system tenant sign in at the auth server through oauth2-proxy (`<app>-signoz-signin-url`), SigNoz itself without an auth server (`<app>-signoz-url`). Data in `<app>-signoz-data` and `<app>-signoz-clickhouse-data`; on Azure ClickHouse gets 1 CPU and 2 GiB and no volume (Azure Files over SMB breaks its inserts, the telemetry is gone after a restart) |
| Open WebUI | with Ollama; the administrator signs in with the password or at the auth server. Public address `<app>-openwebui-url`, data in `<app>-openwebui-data`, key `<app>-openwebui-secret-key` |
| Kibana | behind oauth2-proxy; administrators of the system tenant sign in at the auth server (its public address is the issuer and token endpoint). Public address `<app>-kibana-url`, client secret `<app>-kibana-secret`, cookie secret `<app>-kibana-cookie-secret`, the password of `kibana_system` `<app>-kibana-password` |
| WebDataStudio | connected to the app database; the administrator signs in with the password or at the auth server. Public address `<app>-webdatastudio-url`, data in `<app>-webdatastudio-data` |
| LibreTranslate | the translation service of the app, inside the network only; the models live in `<app>-libretranslate-models`, the first start downloads them |
| Ollama | the model server of the app, inside the network only, models in `<app>-ollama-data`. It needs a host with enough memory |
| AspireUI | with the administrator's sign-in and the auth server's, public address `<app>-aspireui-url`, data in `<app>-aspireui-data`. It drives the host's Docker through `/var/run/docker.sock`, so it is deployed with Docker Compose only (`--with aspireui` forces it, which the Kubernetes publisher refuses) |
| Redis Commander, RedisInsight | with an auth server only, each behind oauth2-proxy (administrators of the system tenant sign in at the auth server). Public addresses `<app>-rediscommander-signin-url` and `<app>-redisinsight-signin-url`; no data of their own (Redis Commander reads the app's Redis, RedisInsight keeps its settings in the container) |
| Prometheus | with Grafana and an auth server: Prometheus' own web interface behind oauth2-proxy, public address `<app>-prometheus-signin-url` |
| n8n | behind oauth2-proxy and n8n's auto-login (administrators of the system tenant sign in at the auth server and work as n8n's owner, the first administrator), public address `<app>-n8n-signin-url`, which also takes webhooks and forms; n8n itself without an auth server (`<app>-n8n-url`). Data in `<app>-n8n-data`, its database on the app's Postgres server (next to SQL Server its own Postgres), parameters `<app>-n8n-encryption-key`, `<app>-n8n-api-key` (the API key it gets) and `<app>-n8n-public-api-key` (the key for n8n's API, with which the api writes the [AI credential](n8n.md#ai-models-in-n8n)). On Azure 1 CPU and 2 GiB. See [n8n](n8n.md#deployment) |
| Midway | with an auth server only, where it signs in itself (administrators of the system tenant); public address `<app>-midway-url`, which also takes webhooks of other systems under `/capture/capture/...`; the forward proxy and the capture listener's own port stay inside the network (on Azure internal TCP ports of the app). Data (rules, settings, the CA) in `<app>-midway-data`, one replica. See [Midway](midway.md#deployment) |
| Uptime Kuma | behind oauth2-proxy (administrators of the system tenant sign in at the auth server, Kuma's own login is off), public address `<app>-uptimekuma-signin-url`; the status page `/status/<app>` is open to everyone. Kuma itself without an auth server (`<app>-uptimekuma-url`). Monitors for every service and tool and the status page are set up on every start. Data in `<app>-uptimekuma-data`; on Azure no volume (SQLite in WAL mode on Azure Files over SMB is not safe), so the uptime history starts again after a restart. See [Uptime Kuma](uptime-kuma.md#deployment) |
| Stirling-PDF | behind oauth2-proxy (users with `PdfTools.Use` sign in at the auth server, Stirling's own login is off), public address `<app>-stirlingpdf-signin-url`; Stirling itself stays inside. Without an auth server it is not deployed. No volume; on Azure 1 CPU and 2 GiB. See [PDF tools](stirling-pdf.md#deployment) |
| RabbitMQ | the broker of `UseRabbitMq()` is always deployed (AMQP inside the network only), data in `<app>-rabbitmq-data`. On Azure it has no volume: Azure Files mounts with mode 0777, where Erlang refuses its cookie and the broker would not start. A restart of the container therefore loses the queues and the messages no service has taken yet (the services declare their queues again when they reconnect). With an auth server its management UI signs in there itself (RabbitMQ's OAuth 2.0 backend, no proxy), public address `<app>-rabbitmq-url`. The auth server's public address must be https: RabbitMQ fetches the keys over https only and checks the certificate against the image's CA bundle |
| LiveKit | the app's own media server for [chat calls](../modules/chat.md#calls) (`UseChatCalls()`). On Docker Compose a container with signalling on `127.0.0.1:8105` behind your proxy (`<app>-livekit-url`, the wss:// address) and the media ports `7881/tcp` and `7882/udp` open on the host; on Azure a container instance of its own with a public IP and a certificate (see [Azure Container Apps](#azure-container-apps)). Key and secret (`<app>-livekit-key`, `<app>-livekit-secret`) are generated; the API gets them, the browser only the short-lived token. Kubernetes gets none: point `<app>-chat-calls-url`, `-key` and `-secret` at a LiveKit server of your own, which works for every target ([another LiveKit server](../modules/chat.md#another-livekit-server)) |
| Mailpit | only with `--with mailpit`, for a test deployment: every mail lands there, its web interface (`<app>-mail-url`) asks for the administrator's email and password |

Each tool with a web interface sits behind your reverse proxy like the services; its public address also shows on the admin page **Services** (`Coworkee:Services`).

## The first administrator

When the database is empty, the migrations create the administrator of `<app>-admin-email` and `<app>-admin-password` with the tenant and the settings of the template, and the realm of a deployed Keycloak gets the same user. `coworkee deploy compose` asks for the email (or takes `--admin-email`, an environment variable `SHOP_ADMIN_EMAIL`, or `admin@<app>.local`), generates the password and prints both at the end of its output, nowhere else. The same email and password sign you in to the app, Keycloak, Grafana, WebDataStudio, Open WebUI, AspireUI and Mailpit.

Leave both values empty and nothing is created: the app shows its setup page, where `<app>-setup-token` lets you set up the tenant and the administrator yourself. A database that is set up stays as it is; a changed password in `.env` applies to Keycloak and the tools, but not to the account in the app.

Every run of the migrations (every `docker compose up`, the Container Apps job after each deployment, the Helm hook) also runs the app's [seed contributors](../fundamentals/persistence.md#seed-contributors). That way data you add to a seed reaches the deployed database. If a contributor fails, the run stops with exit code 1 and the services do not start. Roles and grants you add to `DeploymentSeed` later reach a deployed database only with `options.SyncRolesInDeployments = true`.

## Mail

A deployment sends through your mail server. `coworkee deploy compose` asks for host, port, user, password and sender (or reads `SHOP_SMTP_HOST`, ... from the environment) and writes them into `.env`; what you leave empty you fill in later. They become the defaults of the mail settings, which administrators can change on the mail settings page. `UseMail(endpoint)` in the app host uses another SMTP resource instead, `--with mailpit` uses Mailpit.

## Docker Compose

```bash
coworkee deploy compose
```

This writes `deploy/compose` in the solution (`-o` for another folder):

- `docker-compose.yaml`: Postgres or SQL Server, Redis, the migrations, auth server, api, web app, the tools, and the Aspire dashboard for logs and traces (on a random port of the host and without a public address, so the app's Services page does not show it unless you set `Coworkee:Services:dashboard:Url`).
- `.env`: every parameter. The CLI fills in what it can: random passwords and the setup token, the administrator, the two token certificates, the Web Push key pair (with notifications and `pwa`), the images and the ports. It asks for the mail server at the console. An environment variable of the same name (`SHOP_WEB_URL=...`) is taken over. Values of an earlier run are kept, so a second `coworkee deploy` does not change passwords or certificates.
- the images `<app>-migrations`, `<app>-auth`, `<app>-api`, `<app>-web` (`dotnet publish -t:PublishContainer`) and those of the tools that contain files of the app (`<app>-grafana`, `<app>-prometheus`, ..., `docker build`) in your local Docker; `--no-build` skips that.

At the end the CLI lists every service and tool with its loopback port and public address, and tells you how to sign in.

You set the public addresses in `.env`:

```bash
SHOP_AUTH_URL=https://auth.example.com
SHOP_WEB_URL=https://shop.example.com
SHOP_KEYCLOAK_URL=https://login.example.com
SHOP_GRAFANA_URL=https://grafana.example.com
SHOP_WEBDATASTUDIO_URL=https://data.example.com
```

The services listen on the host's loopback in the order they were added: auth server `127.0.0.1:8080`, api `8081`, web app `8082` (AirWorks `8083`). The tools have fixed ports:

| Tool | Port |
|---|---|
| Keycloak | `8090` |
| Grafana | `8091` |
| WebDataStudio | `8092` |
| AspireUI | `8093` |
| Mailpit | `8094` |
| Kibana | `8096` |
| Open WebUI | `8097` |
| SigNoz | `8098` |
| Redis Commander | `8099` (with an auth server only) |
| RedisInsight | `8100` (with an auth server only) |
| RabbitMQ management | `8101` (with an auth server only) |
| Prometheus | `8102` (with an auth server only) |
| n8n | `8103` |
| Midway | `8104` (with an auth server only) |
| LiveKit | `8105` (with chat calls; its media ports `7881/tcp` and `7882/udp` are published on the host directly and must be open in the firewall) |
| Uptime Kuma | `8106` |
| PDF tools | `8108` (with an auth server only) |

A reverse proxy in front of them terminates HTTPS, for example Caddy, which gets the certificates from Let's Encrypt:

```caddyfile
auth.example.com {
	reverse_proxy 127.0.0.1:8080
}

shop.example.com {
	reverse_proxy 127.0.0.1:8082
}

login.example.com {
	reverse_proxy 127.0.0.1:8090
}

grafana.example.com {
	reverse_proxy 127.0.0.1:8091
}

data.example.com {
	reverse_proxy 127.0.0.1:8092
}

# chat calls: SHOP_LIVEKIT_URL=wss://livekit.example.com
livekit.example.com {
	reverse_proxy 127.0.0.1:8105
}
```

The services use the public address of the auth server too: the web app signs in there, and the api validates tokens against it. So the host must resolve that name and trust its certificate, which is the case with a public certificate.

Copy the folder to the host and load the images there, or build them there with `coworkee deploy compose`. Then start everything on the host:

```bash
docker compose up -d
```

Open the web address and sign in as the administrator `coworkee deploy` printed. If you left the administrator empty, the app shows the setup page instead: enter `SHOP_SETUP_TOKEN` from `.env`, the name of your tenant and the first administrator.

### Trying it on your machine

Docker Desktop is enough. Names under `localtest.me` point to `127.0.0.1`. A Caddy container with its own certificate authority plays the reverse proxy, and the other containers reach it under the same names. Put these two files next to `docker-compose.yaml`:

```caddyfile title="Caddyfile"
app.localtest.me:8443 {
	tls internal
	reverse_proxy shop-web:8080
}

auth.localtest.me:8443 {
	tls internal
	reverse_proxy shop-auth:8080
}

keycloak.localtest.me:8443 {
	tls internal
	reverse_proxy keycloak:8080
}

grafana.localtest.me:8443 {
	tls internal
	reverse_proxy grafana:3000
}

data.localtest.me:8443 {
	tls internal
	reverse_proxy webdatastudio:8080
}
```

```yaml title="compose.proxy.yaml"
services:
  caddy:
    image: caddy:2.10
    ports:
      - "8443:8443"
    volumes:
      - ./Caddyfile:/etc/caddy/Caddyfile:ro
      - caddy-data:/data
    networks:
      aspire:
        aliases: [app.localtest.me, auth.localtest.me, keycloak.localtest.me, grafana.localtest.me, data.localtest.me]
  shop-auth: &trust
    environment:
      SSL_CERT_FILE: /etc/ssl/caddy-root.crt
    volumes:
      - ./caddy-root.crt:/etc/ssl/caddy-root.crt:ro
    depends_on:
      caddy:
        condition: service_started
  shop-api: *trust
  shop-web: *trust
volumes:
  caddy-data: {}
```

```bash
# the addresses as environment variables: coworkee deploy takes them into .env
export SHOP_AUTH_URL=https://auth.localtest.me:8443 SHOP_WEB_URL=https://app.localtest.me:8443 SHOP_KEYCLOAK_URL=https://keycloak.localtest.me:8443 \
  SHOP_GRAFANA_URL=https://grafana.localtest.me:8443 SHOP_WEBDATASTUDIO_URL=https://data.localtest.me:8443
coworkee deploy compose
cd deploy/compose
docker compose -f docker-compose.yaml -f compose.proxy.yaml up -d caddy
docker compose cp caddy:/data/caddy/pki/authorities/local/root.crt caddy-root.crt
docker compose -f docker-compose.yaml -f compose.proxy.yaml up -d
```

The services trust Caddy's own authority through `caddy-root.crt`; the browser warns about it, which is expected here.

Some routers (a Fritz!Box, for example) refuse to resolve names that point to `127.0.0.1`. In that case add the names with `127.0.0.1` to your hosts file, or start the browser with `--host-resolver-rules="MAP *.localtest.me 127.0.0.1"`.

Keycloak, Grafana and WebDataStudio talk to each other over the container network, so only the auth server, api and web app need to trust Caddy.

### Your own identity provider

To sign in through a Keycloak you run elsewhere (or any OpenID Connect provider), deploy without the one of the app host (`--without keycloak`) and add your provider to the auth server and the api, in `docker-compose.yaml` or an override file:

```yaml
  shop-auth:
    environment:
      Coworkee__Auth__External__Mode: Both
      Coworkee__Auth__External__Providers__keycloak__DisplayName: Keycloak
      Coworkee__Auth__External__Providers__keycloak__Authority: https://login.example.com/realms/shop
      Coworkee__Auth__External__Providers__keycloak__ClientId: shop-auth
      Coworkee__Auth__External__Providers__keycloak__ClientSecret: ${KEYCLOAK_CLIENT_SECRET}
  shop-api:
    environment:
      Coworkee__Auth__External__Mode: Both
      Coworkee__Auth__External__Providers__keycloak__DisplayName: Keycloak
```

The client in the realm redirects to `https://auth.example.com/signin-keycloak`. If the auth server reaches the provider at a different address than the browser, set `...__BrowserUrl` to the browser's address (the app host sets it for its own Keycloak).

## Azure Container Apps

```bash
coworkee deploy azure
az bicep build --file deploy/azure/main.bicep
```

This writes `main.bicep` with a Container Apps environment and a registry, and a Bicep file per service. The Postgres and Redis containers become container apps with volumes, the migrations a Container Apps job. For production, use the managed services and pass them to the app (add `Aspire.Hosting.Azure.PostgreSQL` to the app host):

```csharp
var database = builder.AddAzurePostgresFlexibleServer("postgres").RunAsContainer().AddDatabase("myapp");
var app = builder.AddCoworkeeApp("myapp", options => options.UseDatabase(database));
```

Files need a storage that every replica shares: generate the app with `--storage azureBlob`.

You can also deploy with `azd init` and `azd up`. Set the parameters there: the public addresses of the services and tools, the administrator, the mail server, the two certificates and the setup token (`coworkee deploy compose` shows how to generate them). azd builds the images of the tools that contain files of the app from Dockerfiles below `src/<App>.AppHost/observability/.generated/publish`. The migrations job only runs when you start it, so do that after every deployment: `az containerapp job start -n shop-migrations -g <resource group>`.

**Not verified:** this azd path; the Bicep compiles. `coworkee deploy azure --apply` (above) deployed a real app.

With [chat calls](../modules/chat.md#calls) the deployment adds `livekit.bicep`. It contains an Azure Container Instance in the app's resource group with a public IP and the DNS name `livekit-<hash>.<region>.azurecontainer.io`. Two containers run in it:

- LiveKit, with media on `7881/tcp` and `7882/udp` and TURN on `3478/udp` and over TLS on 443
- Caddy in front of the signalling and TURN on 80/443, with a Let's Encrypt certificate

Container Apps cannot run LiveKit: they have no UDP, and TCP from outside only in an environment with a virtual network of its own. The API gets the address from the template's output and key and secret as Container App secrets; the web app's Content-Security-Policy allows the address.

The instance runs all the time (1.5 vCPU, 1.5 GiB). It keeps its certificate on an Azure Files share of a storage account in the same resource group (mounted with the account key). Thanks to LiveKit's TURN server, media also reach networks that let only 443 out. **Not verified:** media over TURN in a real deployment; the Bicep is checked by tests, the LiveKit and Caddy configuration in Docker.

### Deploying from your machine

```bash
az login
coworkee deploy azure --resource-group shop-test --location germanywestcentral --apply
```

This publishes the app host, checks the account the Azure CLI is signed in with, and lets Aspire build, push and deploy into exactly that resource group. The group is created if it is missing; nothing is created at the subscription. Then the CLI runs the migrations job and writes `.coworkee/deployments/<name>.json` with the addresses. They include the Aspire dashboard of the environment (`aspire-dashboard`: `https://aspire-dashboard.ext.<default domain>`) when the published Bicep deploys it; the app's Services page shows it too, see [The Aspire dashboard on the Services page](aspire.md#the-aspire-dashboard-on-the-services-page).

The generated parameters (administrator, passwords, certificates, push keys) are kept in `.coworkee/deployments/<name>.secrets.json`, which is git ignored. The next deployment with the same name uses them again, so the database password and the token certificates stay the same.

The switches:

- `--name` names the deployment (default: the resource group).
- `--subscription` picks another subscription than the Azure CLI's.
- `--yes` skips the question.
- `--admin-email` sets the administrator (default: the signed-in account).

Environment variables named like the `.env` keys of Docker Compose (`SHOP_ADMIN_EMAIL`, `SHOP_ADMIN_PASSWORD`, `SHOP_SMTP_HOST`, ...) are used as long as no value has been kept yet.

**Several accounts and guest tenants.** The Azure CLI can be signed in with several accounts at once. `az login` adds one, and `az login --tenant <id or domain>` signs in to a tenant where your account is a guest. `az account list --all` shows the subscriptions of all of them with `user.name` and `tenantId`.

`--subscription <id>` picks the subscription, and with it the account. Every `az` call of the deployment passes `--subscription`, and the app host also asks the Azure CLI for its tokens with `--subscription`, not only with the tenant. Otherwise `az` would answer with the account of its default subscription, which may not have access to the target. The record keeps subscription, tenant and account.

**Own sign-in per app.** `--own-azure-sign-in` gives the app a sign-in of its own, apart from the global one in `~/.azure`: the CLI sets `AZURE_CONFIG_DIR` to `~/.coworkee/azure/<app folder name>-<hash of the app's path>` for itself and every process it starts (`az`, the app host, Aspire's Azure CLI credential). Sign in there once:

```bash
AZURE_CONFIG_DIR=~/.coworkee/azure/<folder> az login     # the CLI names the folder when it is not signed in
coworkee deploy azure --resource-group shop-test --location germanywestcentral --apply --own-azure-sign-in
```

The record notes `"ownAzureSignIn": true` (never the folder or a token), so the next `coworkee deploy azure --apply --name <name>` uses the same sign-in without the switch; `--own-azure-sign-in false` goes back to the global one. If `AZURE_CONFIG_DIR` is already set in the environment, the deployment uses that folder without noting it. The folder holds tokens and lives in your user profile, never in the repository.

**The credential of the deploy step.** `coworkee deploy` sets `Azure:CredentialSource=AzureCli`. With it Aspire (13.x) uses `AzureCliCredential` for provisioning, the registry login and the push, and not Visual Studio, an interactive browser or `DefaultAzureCredential` (Aspire's default in publish mode is the Azure CLI as well). That credential starts `az account get-access-token` as a child process with the environment of the app host, so `AZURE_CONFIG_DIR` applies there too.

Aspire's own credential asks only for the tenant. When deploying to Azure with `Azure:CredentialSource=AzureCli` and `Azure:SubscriptionId` set, `AddCoworkeeApp` therefore replaces it with one that asks for the subscription (`az account get-access-token --subscription <id>`).

In [Coworkee Studio](../getting-started/studio.md#deploy), **Deploy…** on the overview of an app runs the same command as a wizard. It first checks the Azure CLI sign-in (the global one or, if switched on, the [app's own](../getting-started/studio.md#own-sign-in-per-app)). Then you pick:

- the subscription, from those of every signed-in account (**Sign in with another account** adds one, optionally in a guest tenant)
- the resource group, new or one of yours
- the region, the administrator and the tools

The summary shows that everything goes into that one resource group. **Deploy** runs `coworkee deploy azure --apply --yes` with those values and shows its output live; **Update** on a recorded deployment runs it again with the values of its record.

![The deploy wizard of Coworkee Studio, summary](../assets/screenshots/studio-deploy-light.webp)

### Deploying every branch with GitHub Actions

```bash
coworkee deploy azure --github --location germanywestcentral --branches main develop 'release/*'
```

This writes `.github/workflows/deploy-azure.yml`: every push to one of the branches deploys that branch with `coworkee deploy azure --apply` into a resource group of its own. You get the same workflow with the option `deployWorkflow`, either when you create the app (`coworkee new --deploy-workflow azure`, the spec, the Tooling options in the Studio) or later (`coworkee add deployWorkflow azure deployBranches main,develop`). Its settings:

| Setting | `deploy azure --github` | Option | Default |
|---|---|---|---|
| Resource group prefix | `--resource-group-prefix` | `deployResourceGroupPrefix` | the app's name in lower case |
| Azure region | `--location` | `deployLocation` | `germanywestcentral` |
| Branches (`*` as in GitHub) | `--branches` | `deployBranches` (comma separated) | `main` |
| Delete with the branch | `--teardown-on-delete true` | `deployTeardown` | `false` |

They are kept in `.coworkee/app.json` like every option. `coworkee deploy azure --github` without switches writes the workflow again from them, for example after a `coworkee update`. The Studio shows them in the deploy card under *GitHub deploy workflow…*, where you change them and write the workflow again (shown below).

The first line of the file holds a hash of what coworkee wrote, so coworkee notices when you change the file by hand:

- The CLI refuses to overwrite it unless you pass `--force`.
- The Studio asks whether to overwrite your changes or keep your file.
- `coworkee add` leaves it alone with a warning.
- `coworkee remove deployWorkflow` deletes it only when it is unchanged.

![The GitHub deploy workflow in Coworkee Studio](../assets/screenshots/studio-deploy-workflow-light.webp)

What a run does:

- **Triggers:** a push to a listed branch, and *Run workflow* (`workflow_dispatch`) for the branch you pick; with teardown also the deletion of a branch.
- **One environment per branch:** a GitHub environment named like the branch (GitHub makes it on the first run) and the resource group `<prefix>-<branch>`. The branch is written in lower case, every run of characters other than `a-z`, `0-9` and `-` becomes one `-`, and the name is cut to the 90 characters Azure allows: `feature/Login_Page` becomes `shop-feature-login-page`. The deployment name in `.coworkee/deployments` is the same branch name.
- **Steps:** checkout; .NET from `global.json`; Node.js 22 when the app has the AirWorks client; the `wasm-tools` workload when a project links native WebAssembly (`WasmBuildNative`, `RunAOTCompilation`, the client entities in SQLite); the Coworkee CLI as a dotnet tool in the `CoworkeeVersion` of `Directory.Packages.props` (from nuget.org: a local development feed does not reach the runner); `azure/login` with OIDC; `coworkee deploy azure --resource-group <group> --location <region> --name <branch> --apply --yes`.
- **One run per branch at a time:** a second push waits until the first deployment is through.

#### Values that stay from run to run

The runner starts empty, but a deployment must not get new values every time: Postgres keeps the password of the first run in its volume, and new token certificates would sign everyone out. So the workflow keeps the generated parameters of each environment in its GitHub environment secret `COWORKEE_DEPLOY_SECRETS` (the content of `<name>.secrets.json`). Before the deployment it puts them back where `coworkee deploy` looks for them. Afterwards, even if the run failed, it saves them when they changed (on the first run, or with a newer Coworkee that has new parameters).

Writing a secret needs a token: the repository secret `COWORKEE_SECRETS_TOKEN`. A run without that token and without kept values stops before it deploys anything.

You can choose some values yourself, with GitHub variables and secrets named like the Docker Compose keys. Set them for every environment (repository level) or for one (environment level). `SHOP` is the app's name in upper case:

- for the first administrator the variable `SHOP_ADMIN_EMAIL` and the secret `SHOP_ADMIN_PASSWORD`
- for the mail server the variables `SHOP_SMTP_HOST`, `SHOP_SMTP_PORT`, `SHOP_SMTP_USERNAME`, `SHOP_SMTP_FROM` and the secret `SHOP_SMTP_PASSWORD`

They are used on the first run of an environment; afterwards the kept value takes precedence. Set the administrator's password yourself: a generated one is only in `COWORKEE_DEPLOY_SECRETS`, and GitHub never shows a secret.

!!! warning "Delete with the branch"
    With `deployTeardown` (`--teardown-on-delete true`) deleting a branch deletes its resource group **with everything in it**: the database, the files, the secrets. There is no undo and no backup. The workflow never does it for the default branch and only for branches of the list, but deleting a branch by mistake or merging a pull request with *Delete branch* is enough. Leave it off for every environment whose data matters, and keep the role assignments of the next section narrow so the identity cannot delete more than these groups.

#### One-time setup in Azure and GitHub

coworkee writes the workflow but never touches Azure or GitHub. You set up the identity once:

1. **An app registration** for the workflow: `az ad app create --display-name shop-github-deploy`, then `az ad sp create --id <appId>`. It gets no client secret.
2. **A federated credential per branch environment**, so a run of that branch may sign in as the app registration: issuer `https://token.actions.githubusercontent.com`, audience `api://AzureADTokenExchange`, subject `repo:<owner>/<repo>:environment:<branch>`:

    ```bash
    az ad app federated-credential create --id <appId> --parameters '{"name":"shop-main","issuer":"https://token.actions.githubusercontent.com","subject":"repo:acme/shop:environment:main","audiences":["api://AzureADTokenExchange"]}'
    ```

    An app registration takes at most 20 federated credentials, and the subject names one environment: a pattern like `release/*` needs a credential per branch that matches it (or Entra's flexible federated identity credentials, which match subjects by pattern).
3. **Role assignments, as narrow as possible.** The deployment creates resources in the resource group and gives the container apps' managed identity pull rights on the registry. The identity therefore needs *Contributor* and *Role Based Access Control Administrator*, the latter with the condition that it may assign only the roles Aspire gives: AcrPull and those of the Azure resources your app host adds. Where you assign them decides what the identity can do:
    - **Least privilege (recommended):** create the resource group of each environment yourself (`az group create -n shop-main -l germanywestcentral`) and assign both roles on that group only. The identity can change nothing outside the groups of your environments, and the teardown can delete nothing else. A new branch needs its group, its role assignments and its federated credential first.
    - **Groups made by the workflow:** a resource group that does not exist yet can only be made with rights on the subscription, so both roles are assigned there. Then every branch deploys without preparation, but the identity can change everything in the subscription: give these environments a subscription of their own. Never assign *Owner*.
4. **In GitHub** (Settings, Secrets and variables, Actions): the secrets `AZURE_CLIENT_ID` (the app registration's application id), `AZURE_TENANT_ID` and `AZURE_SUBSCRIPTION_ID`, on the repository or per environment (then each branch can use a different subscription); `COWORKEE_SECRETS_TOKEN`, a fine-grained personal access token for this repository only with the permission *Environments: Read and write*; the administrator and mail values above. Protection rules of an environment (required reviewers for `main`, for example) apply to its deployments.

**Not verified:** the workflow is generated and tested as text; it has not been run against Azure.

### The environment view

The [environment page](../features/blazor-ui.md#environment) shows the API's own variables everywhere. To show every container app and job of the deployment, turn on the Azure source in the app host:

```csharp
var app = builder.AddCoworkeeApp("shop", options => options.EnvironmentView.Azure = true);
```

The published Bicep then gives each API a user-assigned managed identity (`shop-api-identity`) and adds one module `shop-environment-reader` with the role and, per API, a module `shop-api-environment-access` with its assignment. Together they hold:

- a **custom role** *Coworkee environment reader (&lt;subscription id&gt;/&lt;resource group&gt;)* (custom role names are unique in the whole Entra tenant) with exactly four actions, `Microsoft.App/containerApps/read`, `Microsoft.App/containerApps/listSecrets/action`, `Microsoft.App/jobs/read` and `Microsoft.App/jobs/listSecrets/action`. It has no write action, and the resource group is its only assignable scope;
- its assignment to each API's identity on that resource group;
- the resource group's id for the API (`Coworkee:EnvironmentView:ResourceGroupId`).

The API uses the identity to read the container apps and jobs of that group through Azure Resource Manager. It reads their secret values only when an administrator reveals or copies one. Azure stores role definitions under the subscription (the id is `/subscriptions/.../roleDefinitions/<guid>`), but one whose assignable scope is the resource group can be used only inside it. Nothing that already exists is changed.

The account that deploys needs `Microsoft.Authorization/roleDefinitions/write` and `roleAssignments/write` on the resource group, that is *Owner* or *User Access Administrator*. With a *Contributor* the deployment fails, and so it does with an identity that has only *Role Based Access Control Administrator* with the condition of the GitHub Actions setup above. If the role assignment is missing or ARM refuses the request, the page falls back to the API's own variables and tells you to check the role assignment.

If you leave the option off (the default), nothing of this is deployed: the page shows the API's own process and says how to turn the Azure source on. Docker Compose and Kubernetes ignore the option. **Not verified:** a deployment with the option on against Azure; the Bicep compiles and is checked by tests, the ARM calls against recorded answers.

## Kubernetes

```bash
coworkee deploy k8s
helm lint deploy/k8s
helm template deploy/k8s | kubeconform -strict -summary
```

This writes a Helm chart (`Chart.yaml`, `values.yaml`, `templates/`) with a deployment and a service per service. Aspire's Kubernetes publisher is stable since Aspire 17. `coworkee deploy` still repairs two things in its output: setting names with a dot are read with `index`, and the migrations become a Job that Helm runs after each install and upgrade.

Fill in `values.yaml`: the public addresses (`shop_web_url`, `shop_auth_url`, `shop_keycloak_url`, ..., repeated per service), the administrator, the mail server, the secrets (connection strings, passwords, certificates, setup token) and the images, which you push to your registry (`dotnet publish -t:PublishContainer -p:ContainerRegistry=...`, `docker build` for the tools). Your cluster provides ingress and TLS: point the public addresses at the web app, the auth server and the tools.

**Not verified:** the chart passes linting and validation, but it has not run on a cluster. Its volumes are `emptyDir`, so the data of Postgres, Redis and the tools and the files are lost with the pod. Before you rely on it, use managed databases (`UseDatabase`, `UseRedis`) and Azure Blob storage, or change the volumes to persistent volume claims.

## An environment of your own

`Coworkee:Deploy:Target` (`compose`, `azure`, `k8s`) picks the environment; `coworkee deploy` passes it. An app host that adds a compute environment itself before `AddCoworkeeApp` keeps that one, for example `builder.AddDockerComposeEnvironment("compose").WithDashboard(false)`. `aspire publish` works as well once the Aspire CLI matches the app host's Aspire version; `coworkee deploy` runs the app host directly and does not need it.
