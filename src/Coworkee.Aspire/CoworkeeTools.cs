namespace Aspire.Hosting;

/// <summary>The tools of the app host by name, for <see cref="CoworkeeAppOptions.DeployTool"/> and <c>Coworkee:Deploy:Tools:{tool}</c>.</summary>
public static class CoworkeeTools
{
    public const string Keycloak = "keycloak";
    public const string Mailpit = "mailpit";
    public const string LibreTranslate = "libretranslate";
    public const string Grafana = "grafana";
    public const string SigNoz = "signoz";
    public const string WebDataStudio = "webdatastudio";
    public const string Ollama = "ollama";
    public const string AspireUI = "aspireui";
    public const string Kibana = "kibana";
    public const string OpenWebUI = "openwebui";

    /// <summary>n8n of <see cref="CoworkeeAppOptions.UseN8n"/>; the browser reaches it through <c>n8n-signin</c>.</summary>
    public const string N8n = "n8n";

    /// <summary>Midway of <see cref="CoworkeeAppOptions.UseMidway"/>, the debugging proxy; it signs the browser in at the auth server itself.</summary>
    public const string Midway = "midway";

    /// <summary>Uptime Kuma of <see cref="CoworkeeAppOptions.UseUptimeKuma"/>, uptime monitoring and the status page; the browser reaches it through <c>uptimekuma-signin</c>.</summary>
    public const string UptimeKuma = "uptimekuma";

    /// <summary>Stirling-PDF of <see cref="CoworkeeAppOptions.UseStirlingPdf"/>, the PDF tools of the users; the browser reaches it through <c>stirlingpdf-signin</c>.</summary>
    public const string StirlingPdf = "stirlingpdf";

    /// <summary>Redis Commander of <see cref="CoworkeeAppOptions.UseRedisCommander"/>; the browser reaches it through <c>rediscommander-signin</c>.</summary>
    public const string RedisCommander = "rediscommander";

    /// <summary>RedisInsight of <see cref="CoworkeeAppOptions.UseRedisInsight"/>; the browser reaches it through <c>redisinsight-signin</c>.</summary>
    public const string RedisInsight = "redisinsight";

    /// <summary>The management UI of the broker of <see cref="CoworkeeAppOptions.UseRabbitMq"/> (the broker itself is deployed anyway), with the single sign-on of the auth server.</summary>
    public const string RabbitMq = "rabbitmq";

    /// <summary>The web interface of Grafana's Prometheus (Prometheus itself goes along with Grafana anyway); through <c>prometheus-signin</c>.</summary>
    public const string Prometheus = "prometheus";

    /// <summary>The workflow designer, a project of the app (<c>MyApp.ElsaStudio</c>) that <see cref="CoworkeeApp.AddProjects"/> adds.</summary>
    public const string ElsaStudio = "elsastudio";

    public static readonly IReadOnlyList<string> All = [Keycloak, Mailpit, LibreTranslate, Grafana, SigNoz, WebDataStudio, Ollama, AspireUI, Kibana, OpenWebUI, ElsaStudio, RedisCommander, RedisInsight, RabbitMq, Prometheus, N8n, Midway, UptimeKuma, StirlingPdf];

    /// <summary>The name the Services page shows for a tool, its sign-in proxy or another resource of the app host (<c>Coworkee:Services:{name}:Title</c>); null for the app's own projects.</summary>
    internal static string? Title(string resource) => (resource.EndsWith("-signin", StringComparison.Ordinal) ? resource[..^"-signin".Length] : resource) switch
    {
        Keycloak => "Keycloak",
        Mailpit or "mail" => "Mailpit",
        LibreTranslate => "LibreTranslate",
        Grafana => "Grafana",
        SigNoz => "SigNoz",
        WebDataStudio => "WebDataStudio",
        Ollama => "Ollama",
        AspireUI => "AspireUI",
        Kibana => "Kibana",
        CoworkeeApp.OpenSearchDashboardsName or "opensearch-dashboards-server" => "OpenSearch Dashboards",
        "elasticsearch" => "Elasticsearch",
        "opensearch" => "OpenSearch",
        "meilisearch" => "Meilisearch",
        OpenWebUI => "Open WebUI",
        RedisCommander => "Redis Commander",
        RedisInsight => "RedisInsight",
        RabbitMq => "RabbitMQ",
        Prometheus => "Prometheus",
        N8n => "n8n",
        Midway => "Midway",
        UptimeKuma => "Uptime Kuma",
        StirlingPdf => "PDF tools",
        // the Hangfire dashboard and the parts of Grafana's stack
        "jobs" => "Hangfire",
        "loki" => "Loki",
        "tempo" => "Tempo",
        "otel-collector" => "OpenTelemetry Collector",
        "postgres-exporter" => "postgres_exporter",
        _ => null,
    };

    /// <summary>The loopback port Docker Compose binds a tool's web interface to, next to the services' 8080 and up.</summary>
    internal static int ComposePort(string tool) => tool switch
    {
        Keycloak => 8090,
        Grafana => 8091,
        WebDataStudio => 8092,
        AspireUI => 8093,
        Mailpit or "mail" => 8094,
        Kibana => 8096,
        OpenWebUI => 8097,
        // SigNoz itself, or its sign-in proxy in front when the app has an auth server
        SigNoz or "signoz-signin" => 8098,
        // the tools without a single sign-on of their own publish their sign-in proxy only; RabbitMQ signs in itself
        "rediscommander-signin" => 8099,
        "redisinsight-signin" => 8100,
        RabbitMq => 8101,
        "prometheus-signin" => 8102,
        // n8n behind its sign-in proxy, or itself without the auth server
        N8n or "n8n-signin" => 8103,
        // Midway's UI with its own sign-in; its listeners stay inside
        Midway => 8104,
        // LiveKit's signalling (chat calls) behind the host's TLS proxy; its media ports 7881/tcp and 7882/udp are published as they are
        "livekit" => 8105,
        // Uptime Kuma behind its sign-in proxy, or itself without the auth server
        UptimeKuma or "uptimekuma-signin" => 8106,
        // the Kibana of OpenSearch, behind its sign-in proxy
        CoworkeeApp.OpenSearchDashboardsName => 8107,
        // Stirling-PDF behind its sign-in proxy; without the auth server it is not deployed
        StirlingPdf or "stirlingpdf-signin" => 8108,
        _ => 8095,
    };
}
