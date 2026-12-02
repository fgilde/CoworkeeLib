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

    internal Action<IResourceBuilder<KeycloakResource>>? KeycloakServer { get; private set; }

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

    /// <summary>Elasticsearch instead of the Elasticsearch container; it is not awaited.</summary>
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

    /// <summary>The SMTP endpoint that becomes the default mail server instead of Mailpit.</summary>
    public CoworkeeAppOptions UseMail(EndpointReference smtp) => Set(() => Smtp = smtp);

    public CoworkeeAppOptions ConfigurePostgres(Action<IResourceBuilder<PostgresServerResource>> configure) => Set(() => Postgres += configure);

    public CoworkeeAppOptions ConfigureRedis(Action<IResourceBuilder<RedisResource>> configure) => Set(() => RedisServer += configure);

    public CoworkeeAppOptions ConfigureMail(Action<IResourceBuilder<MailPitContainerResource>> configure) => Set(() => MailPit += configure);

    public CoworkeeAppOptions ConfigureSearch(Action<IResourceBuilder<ElasticsearchResource>> configure) => Set(() => Elasticsearch += configure);

    public CoworkeeAppOptions ConfigureKeycloak(Action<IResourceBuilder<KeycloakResource>> configure) => Set(() => KeycloakServer += configure);

    /// <summary>Switches off the wiring of modules, e.g. <c>Without(CoworkeeModules.Search)</c>: services that use them do not get that infrastructure.</summary>
    public CoworkeeAppOptions Without(params string[] modules) => Set(() => Disabled.UnionWith(modules));

    private CoworkeeAppOptions Set(Action set)
    {
        set();
        return this;
    }
}
