using Aspire.Hosting.ApplicationModel;
using Aspire.Hosting.Redis;
using Nextended.Aspire.Hosting.Grafana;
using Nextended.Aspire.Hosting.Midway;
using Nextended.Aspire.Hosting.N8n.Resources;
using Nextended.Aspire.Hosting.SigNoz;
using Nextended.Aspire.Hosting.WebDataStudio;

namespace Aspire.Hosting;

public sealed partial class CoworkeeAppOptions
{
    /// <summary>
    /// The app's administrator while developing; Grafana, WebDataStudio and AspireUI take the same sign-in. Without it they get the user <c>admin</c> and a generated password
    /// (a parameter in the dashboard). A deployment takes the parameters <c>{app}-admin-email</c> and <c>-admin-password</c> instead.
    /// </summary>
    public CoworkeeLogin? Administrator { get; set; }

    internal Action<IResourceBuilder<GrafanaResource>>? GrafanaServer { get; private set; }

    internal Action<IResourceBuilder<WebDataStudioResource>>? WebDataStudioServer { get; private set; }

    /// <summary>Grafana with Prometheus, Loki, Tempo and an OpenTelemetry collector: the services' metrics, logs and traces, the app database and ready dashboards. With Keycloak it offers single sign-on; deployed unless <see cref="CoworkeeTools.Grafana"/> is switched off.</summary>
    public CoworkeeAppOptions UseGrafana(Action<IResourceBuilder<GrafanaResource>>? configure = null) =>
        Set(() => GrafanaServer = (GrafanaServer ?? (_ => { })) + configure);

    public CoworkeeAppOptions WithoutGrafana() => Set(() => GrafanaServer = null);

    internal Action<IResourceBuilder<SigNozResource>>? SigNozServer { get; private set; }

    /// <summary>
    /// SigNoz with ClickHouse and its collector: traces, metrics and logs of every service in one UI, with dashboards and alert rules for the services provisioned on
    /// every start. Opt-in (ClickHouse needs 1–2 GB of memory), next to Grafana or instead of it. With the auth server administrators of the system organisation sign in
    /// through oauth2-proxy (SigNoz's own single sign-on is part of its licensed edition); deployed unless <see cref="CoworkeeTools.SigNoz"/> is switched off.
    /// </summary>
    public CoworkeeAppOptions UseSigNoz(Action<IResourceBuilder<SigNozResource>>? configure = null) =>
        Set(() => SigNozServer = (SigNozServer ?? (_ => { })) + configure);

    public CoworkeeAppOptions WithoutSigNoz() => Set(() => SigNozServer = null);

    /// <summary>WebDataStudio, a database studio in the browser, connected to the app database. With Keycloak it offers single sign-on; deployed unless <see cref="CoworkeeTools.WebDataStudio"/> is switched off.</summary>
    public CoworkeeAppOptions UseWebDataStudio(Action<IResourceBuilder<WebDataStudioResource>>? configure = null) =>
        Set(() => WebDataStudioServer = (WebDataStudioServer ?? (_ => { })) + configure);

    public CoworkeeAppOptions WithoutWebDataStudio() => Set(() => WebDataStudioServer = null);

    internal Action<IResourceBuilder<ContainerResource>>? KibanaServer { get; private set; }

    /// <summary>
    /// Kibana next to the Elasticsearch container of the search module (not with <see cref="UseSearch"/>). Behind oauth2-proxy the browser signs in at the app's auth server
    /// (with Keycloak when it is on); only administrators of the system organisation get in. Deployed unless <see cref="CoworkeeTools.Kibana"/> is switched off.
    /// </summary>
    public CoworkeeAppOptions UseKibana(Action<IResourceBuilder<ContainerResource>>? configure = null) =>
        Set(() => KibanaServer = (KibanaServer ?? (_ => { })) + configure);

    public CoworkeeAppOptions WithoutKibana() => Set(() => KibanaServer = null);

    internal Action<IResourceBuilder<RedisCommanderResource>>? RedisCommanderServer { get; private set; }

    /// <summary>
    /// Redis Commander next to the Redis container (not with <see cref="UseRedis"/> or <see cref="WithoutRedis"/>). With the auth server the browser signs in there
    /// through oauth2-proxy (<c>rediscommander-signin</c>), administrators of the system organisation only; without it a deployment leaves it out. Deployed unless
    /// <see cref="CoworkeeTools.RedisCommander"/> is switched off.
    /// </summary>
    public CoworkeeAppOptions UseRedisCommander(Action<IResourceBuilder<RedisCommanderResource>>? configure = null) =>
        Set(() => RedisCommanderServer = (RedisCommanderServer ?? (_ => { })) + configure);

    public CoworkeeAppOptions WithoutRedisCommander() => Set(() => RedisCommanderServer = null);

    internal Action<IResourceBuilder<RedisInsightResource>>? RedisInsightServer { get; private set; }

    /// <summary>
    /// RedisInsight next to the Redis container, like <see cref="UseRedisCommander"/>: behind the sign-in proxy <c>redisinsight-signin</c> of the auth server, without it
    /// left out of a deployment. Deployed unless <see cref="CoworkeeTools.RedisInsight"/> is switched off.
    /// </summary>
    public CoworkeeAppOptions UseRedisInsight(Action<IResourceBuilder<RedisInsightResource>>? configure = null) =>
        Set(() => RedisInsightServer = (RedisInsightServer ?? (_ => { })) + configure);

    public CoworkeeAppOptions WithoutRedisInsight() => Set(() => RedisInsightServer = null);

    internal Action<IResourceBuilder<N8nResource>>? N8nServer { get; private set; }

    internal List<(string Path, string[] Events)> N8nWebhooks { get; } = [];

    internal List<string> N8nPermissions { get; } = [];

    /// <summary>
    /// n8n, workflow automation as integration glue to other systems (ERP, mail, chat, AI chains), built by administrators in the browser without a deployment.
    /// It knows the system: the addresses of api, web, auth server and tools as variables (<c>$env.APP_API_URL</c>, ...), a credential with an API key of
    /// the app and, when present, credentials for Ollama and RabbitMQ. Its data lives in a database of its own (on the app's Postgres server, else its own
    /// Postgres; SQLite with a SQLite app). With the auth server, administrators of the system organisation sign in once (oauth2-proxy, then n8n's owner;
    /// n8n's community edition has no single sign-on); webhooks and forms pass without sign-in. Deployed unless <see cref="CoworkeeTools.N8n"/> is switched off.
    /// </summary>
    public CoworkeeAppOptions UseN8n(Action<IResourceBuilder<N8nResource>>? configure = null) =>
        Set(() => N8nServer = (N8nServer ?? (_ => { })) + configure);

    public CoworkeeAppOptions WithoutN8n() => Set(() => N8nServer = null);

    internal Action<IResourceBuilder<MidwayResource>>? MidwayServer { get; private set; }

    /// <summary>
    /// Midway, a debugging proxy like Fiddler: its UI shows every request it passes on, with headers and bodies, and its rules pause, change, mock, delay
    /// and fail them. The services get its forward proxy (<c>Coworkee:Midway</c>): an administrator of the system organisation switches the setting
    /// <c>Midway.RouteOutgoingRequests</c> on to send their outgoing HTTP calls through it (off by default), and its capture listener is a target for webhook
    /// tests. With the auth server administrators of the system organisation sign in there through Midway's own OpenID Connect sign-in; without it a deployment
    /// leaves Midway out. Its data (rules, settings and the certificate authority HTTPS is decrypted with) lives in a volume. Deployed unless
    /// <see cref="CoworkeeTools.Midway"/> is switched off; its listeners stay inside the environment.
    /// </summary>
    public CoworkeeAppOptions UseMidway(Action<IResourceBuilder<MidwayResource>>? configure = null) =>
        Set(() => MidwayServer = (MidwayServer ?? (_ => { })) + configure);

    public CoworkeeAppOptions WithoutMidway() => Set(() => MidwayServer = null);

    internal Action<IResourceBuilder<ContainerResource>>? UptimeKumaServer { get; private set; }

    /// <summary>
    /// Uptime Kuma, uptime monitoring with a public status page, set up on every start without a click: the app's administrator, an HTTP monitor for every
    /// service (its <c>/health</c>) and tool of the Services page, and the status page <c>/status/{app}</c> listing them. With the auth server administrators
    /// of the system organisation sign in through oauth2-proxy (Kuma has no single sign-on, its own login is switched off behind it); the status page passes
    /// without sign-in. Its data (SQLite) lives in a volume, on Azure in the container. Deployed unless <see cref="CoworkeeTools.UptimeKuma"/> is switched off.
    /// </summary>
    public CoworkeeAppOptions UseUptimeKuma(Action<IResourceBuilder<ContainerResource>>? configure = null) =>
        Set(() => UptimeKumaServer = (UptimeKumaServer ?? (_ => { })) + configure);

    public CoworkeeAppOptions WithoutUptimeKuma() => Set(() => UptimeKumaServer = null);

    internal Action<IResourceBuilder<ContainerResource>>? StirlingPdfServer { get; private set; }

    /// <summary>
    /// Stirling-PDF, PDF tools for the users in the browser: merge, split, compress, convert, OCR, sign and more. With the auth server users of every
    /// organisation who hold <c>PdfTools.Use</c> sign in through oauth2-proxy (Stirling's own login, analytics and update check are switched off), and the
    /// navigation shows them the entry PDF tools; without it a deployment leaves Stirling out. Keeps no data. Deployed unless
    /// <see cref="CoworkeeTools.StirlingPdf"/> is switched off. PDF templates keep rendering with Gotenberg.
    /// </summary>
    public CoworkeeAppOptions UseStirlingPdf(Action<IResourceBuilder<ContainerResource>>? configure = null) =>
        Set(() => StirlingPdfServer = (StirlingPdfServer ?? (_ => { })) + configure);

    public CoworkeeAppOptions WithoutStirlingPdf() => Set(() => StirlingPdfServer = null);

    /// <summary>
    /// What n8n may do in the app's API: permission names (<c>"Catalog.Products.Edit"</c>) granted to n8n's service user <c>n8n</c> of the system
    /// organisation, whose API key n8n gets as credential. Without them the key reaches only what every signed-in user may; the migrations keep the grants in
    /// sync (others are removed). Widen it here, not on the admin pages.
    /// </summary>
    public CoworkeeAppOptions WithN8nPermissions(params string[] permissions) => Set(() => N8nPermissions.AddRange(permissions.Where(p => !N8nPermissions.Contains(p))));

    /// <summary>
    /// While the app host runs, the app sends <paramref name="events"/> (webhook event types such as <c>products.created</c>) to n8n's production webhook
    /// <c>/webhook/{path}</c>, signed with the secret n8n reads as <c>$env.APP_WEBHOOK_SECRET</c>: the migrations keep the endpoint in the tenant of
    /// the administrator. Needs the webhooks module and <see cref="UseN8n"/>; a deployment adds its endpoints in the app.
    /// </summary>
    public CoworkeeAppOptions SendWebhooksToN8n(string path, params string[] events)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        if (events.Length == 0)
        {
            throw new ArgumentException("Name at least one event type.", nameof(events));
        }

        return Set(() => N8nWebhooks.Add((path.Trim('/'), events)));
    }
}
