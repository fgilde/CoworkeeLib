using Aspire.Hosting.ApplicationModel;

namespace Aspire.Hosting;

/// <summary>An OpenSearch node; its connection string is <c>http://host:port</c>, what Coworkee.Search.OpenSearch reads as <c>ConnectionStrings:opensearch</c>.</summary>
public sealed class OpenSearchResource(string name) : ContainerResource(name), IResourceWithConnectionString
{
    public const string EndpointName = "http";

    /// <summary>The name services get its address under: <c>ConnectionStrings:opensearch</c>.</summary>
    public const string ConnectionStringName = "opensearch";

    public EndpointReference Endpoint => new(this, EndpointName);

    public ReferenceExpression ConnectionStringExpression =>
        ReferenceExpression.Create($"{Endpoint.Property(EndpointProperty.Scheme)}://{Endpoint.Property(EndpointProperty.HostAndPort)}");
}

/// <summary>A Meilisearch server; its connection string is <c>Endpoint=http://host:port;MasterKey=...</c>, what Coworkee.Search.Meilisearch reads as <c>ConnectionStrings:meilisearch</c>.</summary>
public sealed class MeilisearchResource(string name, ParameterResource masterKey) : ContainerResource(name), IResourceWithConnectionString
{
    public const string EndpointName = "http";

    /// <summary>The name services get its address under: <c>ConnectionStrings:meilisearch</c>.</summary>
    public const string ConnectionStringName = "meilisearch";

    public ParameterResource MasterKeyParameter { get; } = masterKey;

    public EndpointReference Endpoint => new(this, EndpointName);

    public ReferenceExpression ConnectionStringExpression =>
        ReferenceExpression.Create($"Endpoint={Endpoint.Property(EndpointProperty.Scheme)}://{Endpoint.Property(EndpointProperty.HostAndPort)};MasterKey={MasterKeyParameter}");
}

public static class SearchEngineResourceExtensions
{
    public const string OpenSearchRegistry = "public.ecr.aws";
    public const string OpenSearchImage = "opensearchproject/opensearch";

    /// <summary>OpenSearch Dashboards (<see cref="OpenSearchDashboardsImage"/>) takes the same version.</summary>
    public const string OpenSearchTag = "3.10.0";

    public const string OpenSearchDashboardsImage = "opensearchproject/opensearch-dashboards";

    public const string MeilisearchImage = "getmeili/meilisearch";
    public const string MeilisearchTag = "v1.29";

    /// <summary>
    /// A single OpenSearch node on http 9200 (internal), from the public ECR gallery (no Docker Hub pull limit). Its security plugin is off: the plugin needs
    /// TLS certificates between nodes and its demo configuration brings users with known passwords; the node is reachable inside the container network only.
    /// A heap of 512 MB like the Elasticsearch container.
    /// </summary>
    public static IResourceBuilder<OpenSearchResource> AddOpenSearch(this IDistributedApplicationBuilder builder, string name = "opensearch") =>
        builder.AddResource(new OpenSearchResource(name))
            .WithImage(OpenSearchImage, OpenSearchTag)
            .WithImageRegistry(OpenSearchRegistry)
            .WithHttpEndpoint(targetPort: 9200, name: OpenSearchResource.EndpointName)
            .WithEnvironment("discovery.type", "single-node")
            .WithEnvironment("DISABLE_SECURITY_PLUGIN", "true")
            .WithEnvironment("DISABLE_INSTALL_DEMO_CONFIG", "true")
            .WithEnvironment("OPENSEARCH_JAVA_OPTS", "-Xms512m -Xmx512m")
            .WithEnvironment("cluster.routing.allocation.disk.threshold_enabled", "false")
            .WithHttpHealthCheck("/_cluster/health");

    /// <summary>
    /// Meilisearch on http 7700 with a master key. While running it serves its own web interface (the mini-dashboard, it asks for the key) at its address;
    /// a deployment runs it in production mode, without that interface.
    /// </summary>
    public static IResourceBuilder<MeilisearchResource> AddMeilisearch(this IDistributedApplicationBuilder builder, IResourceBuilder<ParameterResource> masterKey, string name = "meilisearch")
    {
        var meilisearch = builder.AddResource(new MeilisearchResource(name, masterKey.Resource))
            .WithImage(MeilisearchImage, MeilisearchTag)
            .WithImageRegistry("docker.io")
            .WithHttpEndpoint(targetPort: 7700, name: MeilisearchResource.EndpointName)
            .WithEnvironment("MEILI_MASTER_KEY", masterKey)
            .WithEnvironment("MEILI_NO_ANALYTICS", "true")
            .WithEnvironment("MEILI_ENV", builder.ExecutionContext.IsRunMode ? "development" : "production")
            .WithHttpHealthCheck("/health");
        return builder.ExecutionContext.IsRunMode ? meilisearch.WithUrlForEndpoint(MeilisearchResource.EndpointName, u => u.DisplayText = "Meilisearch UI") : meilisearch;
    }

    public static IResourceBuilder<OpenSearchResource> WithDataVolume(this IResourceBuilder<OpenSearchResource> builder, string? name = null) =>
        builder.WithVolume(name ?? VolumeNameGenerator.Generate(builder, "data"), "/usr/share/opensearch/data");

    public static IResourceBuilder<MeilisearchResource> WithDataVolume(this IResourceBuilder<MeilisearchResource> builder, string? name = null) =>
        builder.WithVolume(name ?? VolumeNameGenerator.Generate(builder, "data"), "/meili_data");
}
