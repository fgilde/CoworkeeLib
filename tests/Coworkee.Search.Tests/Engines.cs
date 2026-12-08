using Coworkee.Core.Modularity;
using Coworkee.Search.Elasticsearch;
using Coworkee.Search.Meilisearch;
using Coworkee.Search.OpenSearch;
using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

[assembly: AssemblyFixture(typeof(Coworkee.Search.Tests.ElasticFixture))]
[assembly: AssemblyFixture(typeof(Coworkee.Search.Tests.OpenSearchFixture))]
[assembly: AssemblyFixture(typeof(Coworkee.Search.Tests.MeilisearchFixture))]

namespace Coworkee.Search.Tests;

/// <summary>One container of an engine for the whole run; <see cref="Connect"/> gives a client as a new process would get it.</summary>
public abstract class EngineFixture(IContainer container) : IAsyncLifetime
{
    private readonly List<ServiceProvider> _services = [];

    public ISearchIndex Index { get; private set; } = null!;

    public async ValueTask InitializeAsync()
    {
        await container.StartAsync();
        Index = Connect();
    }

    public ISearchIndex Connect()
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(Configuration(container)).Build();
        var services = new ServiceCollection();
        Module.ConfigureServices(new ModuleServiceContext(services, configuration));
        var provider = services.BuildServiceProvider();
        _services.Add(provider);
        return provider.GetRequiredService<ISearchIndex>();
    }

    protected abstract CoworkeeModule Module { get; }

    protected abstract Dictionary<string, string?> Configuration(IContainer container);

    public async ValueTask DisposeAsync()
    {
        foreach (var services in _services)
        {
            await services.DisposeAsync();
        }

        await container.DisposeAsync();
    }
}

public sealed class ElasticFixture() : EngineFixture(new ContainerBuilder("docker.elastic.co/elasticsearch/elasticsearch:9.1.4")
    .WithName($"search-elasticsearch-{Guid.NewGuid():N}")
    .WithEnvironment("discovery.type", "single-node")
    .WithEnvironment("xpack.security.enabled", "false")
    .WithEnvironment("ES_JAVA_OPTS", "-Xms512m -Xmx512m -XX:TieredStopAtLevel=1")
    .WithEnvironment("cluster.routing.allocation.disk.threshold_enabled", "false")
    .WithPortBinding(9200, true)
    .WithWaitStrategy(Wait.ForUnixContainer().UntilHttpRequestIsSucceeded(r => r.ForPort(9200).ForPath("/_cluster/health")))
    .Build())
{
    protected override CoworkeeModule Module => new CoworkeeElasticsearchModule();

    protected override Dictionary<string, string?> Configuration(IContainer container) =>
        new() { ["ConnectionStrings:elasticsearch"] = $"http://{container.Hostname}:{container.GetMappedPublicPort(9200)}" };
}

/// <summary>OpenSearch with its security plugin (user admin, plain http), like a cluster of your own: the client signs in with the user info of the address. The app host runs it without the plugin.</summary>
public sealed class OpenSearchFixture() : EngineFixture(new ContainerBuilder("public.ecr.aws/opensearchproject/opensearch:3.10.0")
    .WithName($"search-opensearch-{Guid.NewGuid():N}")
    .WithEnvironment("discovery.type", "single-node")
    .WithEnvironment("OPENSEARCH_JAVA_OPTS", "-Xms512m -Xmx512m")
    .WithEnvironment("OPENSEARCH_INITIAL_ADMIN_PASSWORD", Password)
    .WithEnvironment("plugins.security.ssl.http.enabled", "false")
    .WithEnvironment("cluster.routing.allocation.disk.threshold_enabled", "false")
    .WithPortBinding(9200, true)
    .WithWaitStrategy(Wait.ForUnixContainer().UntilHttpRequestIsSucceeded(r => r.ForPort(9200).ForPath("/_cluster/health").WithBasicAuthentication("admin", Password)))
    .Build())
{
    private const string Password = "Search-Tests-2026!";

    protected override CoworkeeModule Module => new CoworkeeOpenSearchModule();

    protected override Dictionary<string, string?> Configuration(IContainer container) =>
        new() { ["ConnectionStrings:opensearch"] = $"http://admin:{Uri.EscapeDataString(Password)}@{container.Hostname}:{container.GetMappedPublicPort(9200)}" };
}

/// <summary>Meilisearch with a master key, connected with the connection string of the app host (Endpoint=...;MasterKey=...).</summary>
public sealed class MeilisearchFixture() : EngineFixture(new ContainerBuilder(Image)
    .WithName($"search-meilisearch-{Guid.NewGuid():N}")
    .WithEnvironment("MEILI_MASTER_KEY", MasterKey)
    .WithEnvironment("MEILI_NO_ANALYTICS", "true")
    .WithPortBinding(7700, true)
    .WithWaitStrategy(Wait.ForUnixContainer().UntilHttpRequestIsSucceeded(r => r.ForPort(7700).ForPath("/health")))
    .Build())
{
    public const string Image = "getmeili/meilisearch:v1.29";

    private const string MasterKey = "search-tests-master-key";

    protected override CoworkeeModule Module => new CoworkeeMeilisearchModule();

    protected override Dictionary<string, string?> Configuration(IContainer container) =>
        new() { ["ConnectionStrings:meilisearch"] = $"Endpoint=http://{container.Hostname}:{container.GetMappedPublicPort(7700)};MasterKey={MasterKey}" };
}

public sealed class ElasticsearchIndexTests(ElasticFixture engine) : SearchIndexContract
{
    protected override ISearchIndex Index => engine.Index;
}

public sealed class OpenSearchIndexTests(OpenSearchFixture engine) : SearchIndexContract
{
    protected override ISearchIndex Index => engine.Index;
}

public sealed class MeilisearchIndexTests(MeilisearchFixture engine) : SearchIndexContract
{
    protected override ISearchIndex Index => engine.Index;

    protected override bool FuzzyFilters => false;

    [Fact]
    public async Task Any_id_round_trips_although_Meilisearch_takes_letters_digits_dash_and_underscore_only()
    {
        var alias = await SeedAsync();
        const string id = "files/Quarterly report (2026).pdf";

        (await Index.UpsertAsync(alias, [Doc(id, "Quarterly report", "red", 5, 1, "2026-05-01", true, [])], Ct)).ShouldBeEmpty();
        (await Index.SearchAsync(alias, new SearchQuery { Term = "quarterly", TextFields = ["name"] }, Ct)).Hits.Select(h => h.Id).ShouldBe([id]);

        await Index.DeleteAsync(alias, [id], Ct);
        (await Index.SearchAsync(alias, new SearchQuery { Term = "quarterly", TextFields = ["name"] }, Ct)).Hits.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_document_with_an_unreadable_date_is_refused_like_Elasticsearch_does()
    {
        var alias = await SeedAsync();
        var bad = Doc("bad", "Broken", "red", 1, 1, "2026-01-01", true, []);
        bad.Body["due"] = "next tuesday";

        var errors = await Index.UpsertAsync(alias, [bad, Doc("good", "Fine", "red", 1, 1, "2026-01-01", true, [])], Ct);

        errors.Select(e => e.Id).ShouldBe(["bad"]);
        (await Index.SearchAsync(alias, new SearchQuery { Filters = [new("pages", FilterOperator.LessThanOrEquals, ["1"])] }, Ct)).Hits.Select(h => h.Id).ShouldBe(["good"]);
    }

    [Fact]
    public async Task A_new_process_knows_the_date_fields_from_the_index_settings()
    {
        var alias = await SeedAsync();
        var restarted = engine.Connect();

        var hits = await restarted.SearchAsync(alias, new SearchQuery { Filters = [new("due", FilterOperator.Between, ["2026-02-01", "2026-03-31"])], Sort = [new("due", Descending: true)] }, Ct);

        hits.Hits.Select(h => h.Id).ShouldBe(["c", "b"]);
    }

    [Fact]
    public async Task Hits_return_the_stored_fields_without_the_internal_ones()
    {
        var alias = await SeedAsync();

        var hit = (await Index.SearchAsync(alias, new SearchQuery { Filters = [new("color", FilterOperator.Equals, ["red"])], Include = ["name", "due", "meta.client"] }, Ct)).Hits.Single();

        hit.Fields!.Select(f => f.Key).ShouldBe(["name", "due", "meta.client"], ignoreOrder: true);
        hit.Fields!["due"]!.GetValue<string>().ShouldBe("2026-01-15");
    }
}

/// <summary>The global search over each engine.</summary>
public sealed class ElasticsearchGlobalSearchTests(ElasticFixture engine) : IndexGlobalSearchContract
{
    protected override ISearchIndex Index => engine.Index;
}

public sealed class OpenSearchGlobalSearchTests(OpenSearchFixture engine) : IndexGlobalSearchContract
{
    protected override ISearchIndex Index => engine.Index;
}

public sealed class MeilisearchGlobalSearchTests(MeilisearchFixture engine) : IndexGlobalSearchContract
{
    protected override ISearchIndex Index => engine.Index;
}
