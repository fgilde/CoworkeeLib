using Aspire.Hosting.ApplicationModel;

namespace Aspire.Hosting;

public sealed partial class CoworkeeApp
{
    /// <summary>oauth2-proxy, the sign-in in front of Kibana and the other tools without a single sign-on of their own.</summary>
    public const string SignInProxyImage = "oauth2-proxy/oauth2-proxy";
    public const string SignInProxyTag = "v7.8.1";

    /// <summary>The image of <see cref="SignInProxyImage"/>, named when Kibana was its only user.</summary>
    public const string KibanaProxyImage = SignInProxyImage;
    public const string KibanaProxyTag = SignInProxyTag;

    private IResourceBuilder<ElasticsearchResource>? _kibanaSearch;
    private IResourceBuilder<ParameterResource>? _kibanaPassword;

    /// <summary>Kibana of <see cref="CoworkeeAppOptions.UseKibana"/>, added with the Elasticsearch container; in a deployment unless <see cref="CoworkeeTools.Kibana"/> is switched off.</summary>
    public IResourceBuilder<ContainerResource>? Kibana { get; private set; }

    /// <summary>OpenSearch Dashboards, what <see cref="CoworkeeAppOptions.UseKibana"/> adds with the OpenSearch container; switched off in a deployment with <see cref="CoworkeeTools.Kibana"/> too.</summary>
    public IResourceBuilder<ContainerResource>? OpenSearchDashboards { get; private set; }

    /// <summary>oauth2-proxy in front of <see cref="Kibana"/>: the browser signs in at the app's auth server, administrators of the system organisation only.</summary>
    public IResourceBuilder<ContainerResource>? KibanaSignIn { get; private set; }

    /// <summary>oauth2-proxy <c>opensearch-dashboards</c> in front of <see cref="OpenSearchDashboards"/>, like <see cref="KibanaSignIn"/>.</summary>
    public IResourceBuilder<ContainerResource>? OpenSearchDashboardsSignIn { get; private set; }

    private void AddKibana(IResourceBuilder<ElasticsearchResource> search, Action<IResourceBuilder<ContainerResource>> configure)
    {
        _kibanaSearch = search;
        _kibanaPassword = GeneratedSecret($"{Name}-kibana-password", 24);
        var elasticsearch = search.GetEndpoint("http");
        // Kibana may not connect as the superuser elastic; the built-in user kibana_system gets its password as soon as Elasticsearch answers
        var setup = Builder.AddContainer("kibana-setup", "curlimages/curl", "8.11.1")
            .WithEntrypoint("sh")
            .WithArgs("-c", """until curl -sf -u "elastic:$ELASTIC_PASSWORD" -H 'Content-Type: application/json' -d "{\"password\":\"$KIBANA_PASSWORD\"}" "$ELASTICSEARCH/_security/user/kibana_system/_password"; do sleep 5; done""")
            .WithEnvironment("ELASTICSEARCH", elasticsearch)
            .WithEnvironment("ELASTIC_PASSWORD", search.Resource.PasswordParameter)
            .WithEnvironment("KIBANA_PASSWORD", _kibanaPassword)
            .WaitFor(search);

        // the version of Kibana has to match the one of Elasticsearch
        var image = search.Resource.Annotations.OfType<ContainerImageAnnotation>().Last();
        Kibana = Builder.AddContainer("kibana-server", "library/kibana", image.Tag!)
            .WithImageRegistry(image.Registry)
            .WithHttpEndpoint(targetPort: 5601, name: "http")
            // only oauth2-proxy is the way in: no link in the dashboard, and a deployment publishes no port of Kibana itself
            .WithUrls(context => context.Urls.Clear())
            .WithEnvironment("ELASTICSEARCH_HOSTS", elasticsearch)
            .WithEnvironment("ELASTICSEARCH_USERNAME", "kibana_system")
            .WithEnvironment("ELASTICSEARCH_PASSWORD", _kibanaPassword)
            .WaitForCompletion(setup);
        configure(Kibana);
        AddKibanaSignIn();
    }

    /// <summary>
    /// With the auth server in place (added before or after the search): Kibana lets everyone in as the user elastic (its anonymous provider, part of the free license,
    /// unlike its own single sign-on) and only oauth2-proxy reaches it, after the auth server let an administrator of the system organisation in.
    /// Without the auth server Kibana keeps its own login (user elastic, the password of Elasticsearch).
    /// </summary>
    private void AddKibanaSignIn()
    {
        if (OpenSearchDashboards is { } dashboards && AuthServer is not null && OpenSearchDashboardsSignIn is null)
        {
            OpenSearchDashboardsSignIn = AddSignInProxy(OpenSearchDashboardsName, "OpenSearch Dashboards", dashboards.GetEndpoint("http"), name: OpenSearchDashboardsName);
        }

        if (Kibana is not { } kibana || AuthServer is null || KibanaSignIn is not null)
        {
            return;
        }

        const string provider = "--xpack.security.authc.providers.anonymous.anonymous1";
        // ponytail: the password of elastic is an argument of the Kibana process; a kibana.yml mounted from a secret if the host's process list must not show it
        kibana.WithArgs("/usr/local/bin/kibana-docker", $"{provider}.order=0", $"{provider}.credentials.username=elastic",
            ReferenceExpression.Create($"{provider}.credentials.password={_kibanaSearch!.Resource.PasswordParameter}"));

        KibanaSignIn = AddSignInProxy(CoworkeeTools.Kibana, "Kibana", kibana.GetEndpoint("http"), name: CoworkeeTools.Kibana);
    }

    /// <summary>The sign-in proxy of <see cref="OpenSearchDashboards"/>, its way in like <c>kibana</c> for Kibana.</summary>
    public const string OpenSearchDashboardsName = "opensearch-dashboards";

    /// <summary>
    /// OpenSearch Dashboards of the same version as OpenSearch, without its security plugin like OpenSearch itself: only the sign-in proxy leads to it when
    /// the app has an auth server; without one it is linked while running and a deployment publishes no way to it.
    /// </summary>
    private void AddOpenSearchDashboards(IResourceBuilder<OpenSearchResource> search, Action<IResourceBuilder<ContainerResource>> configure)
    {
        var image = search.Resource.Annotations.OfType<ContainerImageAnnotation>().Last();
        OpenSearchDashboards = Builder.AddContainer($"{OpenSearchDashboardsName}-server", SearchEngineResourceExtensions.OpenSearchDashboardsImage, image.Tag!)
            .WithImageRegistry(image.Registry)
            .WithHttpEndpoint(targetPort: 5601, name: "http")
            .WithUrlForEndpoint("http", u => u.DisplayText = "OpenSearch Dashboards")
            .WithEnvironment("OPENSEARCH_HOSTS", search.GetEndpoint(OpenSearchResource.EndpointName))
            .WithEnvironment("DISABLE_SECURITY_DASHBOARDS_PLUGIN", "true")
            .WaitFor(search);
        configure(OpenSearchDashboards);
        AddKibanaSignIn();
    }
}
