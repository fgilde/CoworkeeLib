using Aspire.Hosting.ApplicationModel;

namespace Aspire.Hosting;

public sealed partial class CoworkeeAppOptions
{
    internal IResourceBuilder<IResourceWithConnectionString>? Database { get; private set; }

    internal IResourceBuilder<IResourceWithConnectionString>? Redis { get; private set; }

    internal IResourceBuilder<IResourceWithConnectionString>? Search { get; private set; }

    internal EndpointReference? Smtp { get; private set; }

    internal Action<IResourceBuilder<PostgresServerResource>>? Postgres { get; private set; }

    internal string DatabaseProvider { get; private set; } = Coworkee.Contracts.Configuration.DatabaseProviders.Postgres;

    internal Action<IResourceBuilder<SqlServerServerResource>>? SqlServerServer { get; private set; }

    internal string? SqlitePath { get; private set; }

    internal Action<IResourceBuilder<RedisResource>>? RedisServer { get; private set; }

    internal Action<IResourceBuilder<MailPitContainerResource>>? MailPit { get; private set; }

    internal Action<IResourceBuilder<ElasticsearchResource>>? Elasticsearch { get; private set; }

    internal Action<IResourceBuilder<OpenSearchResource>>? OpenSearchServer { get; private set; }

    internal Action<IResourceBuilder<MeilisearchResource>>? MeilisearchServer { get; private set; }

    internal Action<IResourceBuilder<KeycloakResource>>? KeycloakServer { get; private set; }

    internal IResourceBuilder<IResourceWithConnectionString>? PdfRenderer { get; private set; }

    internal Action<IResourceBuilder<GotenbergResource>>? Gotenberg { get; private set; }

    internal Action<IResourceBuilder<RabbitMQServerResource>>? RabbitMqServer { get; private set; }

    internal HashSet<string> Disabled { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>True after <see cref="UseAntivirus(Action{IResourceBuilder{ClamAvResource}}?)"/> or <see cref="UseAntivirus(IResourceBuilder{IResourceWithConnectionString})"/>.</summary>
    public bool Antivirus { get; private set; }

    internal IResourceBuilder<IResourceWithConnectionString>? AntivirusServer { get; private set; }

    internal Action<IResourceBuilder<ClamAvResource>>? ClamAv { get; private set; }

    /// <summary>The app database instead of the Postgres container, e.g. <c>builder.AddConnectionString("myapp")</c> in production; it is not awaited.</summary>
    public CoworkeeAppOptions UseDatabase(IResourceBuilder<IResourceWithConnectionString> database) => Set(() => Database = database);

    /// <summary>SQL Server instead of Postgres: a SQL Server container, or the database of <see cref="UseDatabase"/>. The migrations of the app must be made for SQL Server.</summary>
    public CoworkeeAppOptions UseSqlServer(Action<IResourceBuilder<SqlServerServerResource>>? configure = null) =>
        Set(() => (DatabaseProvider, SqlServerServer) = (Coworkee.Contracts.Configuration.DatabaseProviders.SqlServer, SqlServerServer + configure));

    /// <summary>A SQLite file instead of a database container (default .data/&lt;name&gt;.db next to src), for development and single machine installs.</summary>
    public CoworkeeAppOptions UseSqlite(string? path = null) =>
        Set(() => (DatabaseProvider, SqlitePath) = (Coworkee.Contracts.Configuration.DatabaseProviders.Sqlite, path));

    /// <summary>Redis for the SignalR backplane instead of the Redis container; it is not awaited.</summary>
    public CoworkeeAppOptions UseRedis(IResourceBuilder<IResourceWithConnectionString> redis) => Set(() => Redis = redis);

    /// <summary>No Redis container: the SignalR backplane, presence, cache invalidation and sign-in sessions stay in each process (one instance per service).</summary>
    public CoworkeeAppOptions WithoutRedis() => Without(Coworkee.Aspire.Modules.CoworkeeModules.Realtime);

    /// <summary>
    /// A search server of your own instead of the search container, e.g. <c>builder.AddConnectionString("search")</c>; it is not awaited. Services get it under the
    /// connection string name of their engine: <c>elasticsearch</c>, <c>opensearch</c> (both an address, user info for basic auth) or <c>meilisearch</c>
    /// (an address or <c>Endpoint=...;MasterKey=...</c>).
    /// </summary>
    public CoworkeeAppOptions UseSearch(IResourceBuilder<IResourceWithConnectionString> search) => Set(() => Search = search);

    /// <summary>
    /// The virus scan of uploads: a ClamAV container (<see cref="ClamAvResourceExtensions.AddClamAv"/>), locally and in a deployment, whose address every
    /// service with Coworkee.Storage (api, auth server, workers) gets as <c>ConnectionStrings:antivirus</c>. Without it nothing is scanned.
    /// </summary>
    public CoworkeeAppOptions UseAntivirus(Action<IResourceBuilder<ClamAvResource>>? configure = null) => Set(() => (Antivirus, ClamAv) = (true, ClamAv + configure));

    /// <summary>A clamd of your own instead of the container, e.g. <c>builder.AddConnectionString("antivirus")</c> with <c>tcp://host:3310</c>; it is not awaited.</summary>
    public CoworkeeAppOptions UseAntivirus(IResourceBuilder<IResourceWithConnectionString> clamd) => Set(() => (Antivirus, AntivirusServer) = (true, clamd));

    /// <summary>
    /// The RabbitMQ container <c>rabbitmq</c> with its management plugin; every service with Coworkee.EventBus.RabbitMq gets its connection string and waits for it.
    /// With the auth server the management UI signs in there (RabbitMQ's OAuth 2 single sign-on, administrators of the system organisation only) and is published
    /// like a tool; without it the UI keeps the broker's own login (user guest, the parameter <c>rabbitmq-password</c>) and a deployment publishes no way to it.
    /// The UI is deployed unless <see cref="CoworkeeTools.RabbitMq"/> is switched off.
    /// </summary>
    public CoworkeeAppOptions UseRabbitMq(Action<IResourceBuilder<RabbitMQServerResource>>? configure = null) =>
        Set(() => RabbitMqServer = (RabbitMqServer ?? (_ => { })) + configure);

    /// <summary>True after <see cref="UseChatCalls"/>.</summary>
    public bool ChatCalls { get; private set; }

    internal Action<IResourceBuilder<ContainerResource>>? LiveKit { get; private set; }

    /// <summary>
    /// Audio and video calls in the chat over the open-source LiveKit server, hosted by the app: every service with Coworkee.Chat gets
    /// <c>Coworkee:Chat:Calls</c>. Locally the container <c>livekit</c> (<c>livekit-server --dev</c>, media on the fixed ports 7881/tcp and 7882/udp);
    /// <c>coworkee deploy azure</c> an Azure Container Instance <c>livekit</c> (public IP, UDP, TLS by Caddy), Docker Compose the container with a key
    /// and secret of its own. With the parameters <c>&lt;name&gt;-chat-calls-url</c>, <c>-key</c> and <c>-secret</c> the app uses that LiveKit server instead.
    /// </summary>
    public CoworkeeAppOptions UseChatCalls(Action<IResourceBuilder<ContainerResource>>? configure = null) => Set(() => (ChatCalls, LiveKit) = (true, LiveKit + configure));

    /// <summary>The SMTP endpoint that becomes the default mail server instead of Mailpit.</summary>
    public CoworkeeAppOptions UseMail(EndpointReference smtp) => Set(() => Smtp = smtp);

    public CoworkeeAppOptions ConfigurePostgres(Action<IResourceBuilder<PostgresServerResource>> configure) => Set(() => Postgres += configure);

    public CoworkeeAppOptions ConfigureRedis(Action<IResourceBuilder<RedisResource>> configure) => Set(() => RedisServer += configure);

    public CoworkeeAppOptions ConfigureMail(Action<IResourceBuilder<MailPitContainerResource>> configure) => Set(() => MailPit += configure);

    /// <summary>Changes the Elasticsearch container (Coworkee.Search.Elasticsearch).</summary>
    public CoworkeeAppOptions ConfigureSearch(Action<IResourceBuilder<ElasticsearchResource>> configure) => Set(() => Elasticsearch += configure);

    /// <summary>Changes the OpenSearch container (Coworkee.Search.OpenSearch), e.g. its image or heap.</summary>
    public CoworkeeAppOptions ConfigureOpenSearch(Action<IResourceBuilder<OpenSearchResource>> configure) => Set(() => OpenSearchServer += configure);

    /// <summary>Changes the Meilisearch container (Coworkee.Search.Meilisearch).</summary>
    public CoworkeeAppOptions ConfigureMeilisearch(Action<IResourceBuilder<MeilisearchResource>> configure) => Set(() => MeilisearchServer += configure);

    public CoworkeeAppOptions ConfigureKeycloak(Action<IResourceBuilder<KeycloakResource>> configure) => Set(() => KeycloakServer += configure);

    /// <summary>
    /// Gotenberg instead of the container the services with Coworkee.Pdf get, e.g. <c>builder.AddConnectionString("gotenberg")</c> with <c>http://host:3000</c>; it is not awaited.
    /// Without either the app host adds the Gotenberg container (<see cref="GotenbergResourceExtensions.AddGotenberg"/>) with the first service that has the Pdf module.
    /// </summary>
    public CoworkeeAppOptions UseGotenberg(IResourceBuilder<IResourceWithConnectionString> gotenberg) => Set(() => PdfRenderer = gotenberg);

    /// <summary>Changes the Gotenberg container of the Pdf module, e.g. its image tag or more Chromium arguments.</summary>
    public CoworkeeAppOptions ConfigureGotenberg(Action<IResourceBuilder<GotenbergResource>> configure) => Set(() => Gotenberg += configure);

    /// <summary>Switches off the wiring of modules, e.g. <c>Without(CoworkeeModules.Search)</c>: services that use them do not get that infrastructure.</summary>
    public CoworkeeAppOptions Without(params string[] modules) => Set(() => Disabled.UnionWith(modules));

    private CoworkeeAppOptions Set(Action set)
    {
        set();
        return this;
    }
}
