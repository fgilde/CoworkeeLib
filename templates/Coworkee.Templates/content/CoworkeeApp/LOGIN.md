# Sign in to COWORKEE_APP_TITLE

Start the app with `coworkee run` (or `dotnet run --project src/MyApp.AppHost`), open *myapp-web* from the Aspire dashboard and sign in with one of these users:

| User | Password | Roles |
|---|---|---|
| `admin@myapp.local` | `Cw1!SEED_PASSWORD` | Administrator |

<!--#if (keycloak) -->
The *Keycloak* button on the sign-in page takes the same users with the same passwords (realm `myapp`); the app host brings the realm up to date on every start.

<!--#endif -->
<!--#if (airworks) -->
The AirWorks web desktop *myapp-airworks* signs in the same way (it is a second client of the same sign-in) and works on the same data.

<!--#endif -->
<!--#if (withElsaStudio) -->
The workflow designer *myapp-elsastudio* (Elsa Studio, *Workflow designer* in the app's navigation) signs in the same way; it needs the permission `Workflows.Elsa.Manage`, which administrators have.

<!--#endif -->
<!--#if (registration) -->
Visitors can also create an account on the sign-in page (setting `Account.AllowRegistration`).

<!--#endif -->
<!--#if (grafana || signoz || webDataStudio || aspireUI || (elasticsearch && (kibana || (searchEngine == "meilisearch"))) || withOpenWebUI || (redis && (redisCommander || redisInsight)) || eventBus == "rabbitMq" || n8n || midway || uptimeKuma || stirlingPdf) -->
## Development tools

The administrator signs in with the same email and password to the tools the app host starts next to the app (open them from the Aspire dashboard):

<!--#if (grafana) -->
- *grafana*: dashboards over the metrics, logs and traces of every service and the app database (folder *COWORKEE_APP_TITLE*).
<!--#endif -->
<!--#if (signoz) -->
- *signoz-signin*: SigNoz, with traces, metrics, logs, dashboards and alert rules for every service. It signs in at the auth server of the app through oauth2-proxy: only administrators of the system tenant get in (SigNoz's own single sign-on needs its enterprise license).
<!--#endif -->
<!--#if (webDataStudio) -->
- *webdatastudio*: the app database in the browser.
<!--#endif -->
<!--#if (redis && redisCommander) -->
- *rediscommander-signin*: Redis Commander, the keys and values in Redis. It signs in at the auth server of the app through oauth2-proxy: only administrators of the system tenant get in.
<!--#endif -->
<!--#if (redis && redisInsight) -->
- *redisinsight-signin*: RedisInsight, Redis' own UI with memory analysis and a profiler. It signs in at the auth server of the app through oauth2-proxy: only administrators of the system tenant get in.
<!--#endif -->
<!--#if (eventBus == "rabbitMq") -->
- *rabbitmq*: the management UI of RabbitMQ (its *management* link). It signs in at the auth server of the app with RabbitMQ's own OAuth 2.0 sign-on: only administrators of the system tenant get in.
<!--#endif -->
<!--#if (elasticsearch && (searchEngine == "meilisearch")) -->
- *meilisearch*: Meilisearch's own web interface (its *Meilisearch UI* link) to try searches on the indexes. It asks for the master key: the parameter `myapp-meilisearch-key` in the user secrets of the app host.
<!--#endif -->
<!--#if (elasticsearch && kibana && (searchEngine == "openSearch")) -->
- *opensearch-dashboards*: the search indexes in OpenSearch Dashboards. It signs in at the auth server of the app: only administrators of the system tenant get in (with Keycloak when it is on).
<!--#endif -->
<!--#if (elasticsearch && kibana && (searchEngine == "elasticsearch")) -->
- *kibana*: the search indexes in Kibana. It signs in at the auth server of the app: only administrators of the system tenant get in (with Keycloak when it is on).
<!--#endif -->
<!--#if (withOpenWebUI) -->
- *openwebui*: a chat over the local models of Ollama.
<!--#endif -->
<!--#if (n8n) -->
- *n8n-signin*: n8n, workflow automation for integrations with other systems. It signs in at the auth server of the app through oauth2-proxy (only administrators of the system tenant get in) and then straight on as n8n's owner, the administrator above; n8n has no sign-in per user in its community edition. Its webhooks and forms (`/webhook/...`, `/form/...`) are open to other systems. The workflows read the app's addresses with `$env.APP_API_URL`, `APP_WEB_URL`, ... and call the API with the credential *COWORKEE_APP_TITLE API*: the key of the service user *n8n@service.invalid*, which holds only the permissions of `WithN8nPermissions` in the app host.
<!--#if (withN8nSample) -->
  The workflow *COWORKEE_APP_TITLE: describe new products* gets the webhook `products.created`, checks its signature and writes a description into products created without one (with the local model when the app host runs Ollama).
<!--#endif -->
<!--#endif -->
<!--#if (midway) -->
- *midway*: Midway, a debugging proxy. It signs in at the auth server of the app itself (only administrators of the system tenant get in); its capture path `/capture/capture/...` takes webhooks without sign-in. The setting *Route outgoing requests through Midway* (*Administration > Settings*, tab *System*, off by default) sends the outgoing calls of the services through it, HTTPS decrypted; the webhook dialog offers its capture listener as a test target. Midway records headers and bodies: switch the setting off again after debugging.
<!--#endif -->
<!--#if (uptimeKuma) -->
- *uptimekuma-signin*: Uptime Kuma, uptime monitoring. It signs in at the auth server of the app through oauth2-proxy (only administrators of the system tenant get in); Kuma's own login is switched off behind it. Every start keeps a monitor for each service (its `/health`) and tool, and the status page `/status/myapp`, which everyone may open without signing in. Alerts (mail, chat, webhooks) are set up under *Settings > Notifications*. Its data lives in the volume `myapp-uptimekuma-data`.
<!--#endif -->
<!--#if (stirlingPdf) -->
- *stirlingpdf-signin*: the PDF tools (Stirling-PDF) for the users: merge, split, compress, convert, OCR and sign PDF files. It signs in at the auth server of the app through oauth2-proxy; users of every tenant who hold the permission *PdfTools.Use* get in (the administrator has it, give it to other roles under *Administration > Roles*), and the navigation shows them the entry *PDF tools*. Stirling's own login is switched off behind it; it keeps no data.
<!--#endif -->
<!--#if (aspireUI) -->
- *aspireui*: host and try more apps and stacks next to COWORKEE_APP_TITLE; what you host there also shows up on the admin page *Services* of the app. Its data lives in the volume `myapp-aspireui-data`.
<!--#endif -->

They also offer the sign-in at the auth server of the app: only administrators of the system tenant get in, as administrators of the tool.

<!--#endif -->
The users and passwords come from `src/MyApp.Migrations/DemoUsers.cs` and are seeded on the first start of an empty database, in the Development environment only. A deployment (`coworkee deploy`) starts without users and is set up in the browser with its setup token.
