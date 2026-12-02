using Aspire.Hosting.ApplicationModel;
using Aspire.Hosting.Redis;
using Nextended.Aspire.Hosting.Grafana;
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
}
