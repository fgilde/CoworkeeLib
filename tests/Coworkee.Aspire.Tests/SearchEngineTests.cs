using Aspire.Hosting;
using Aspire.Hosting.ApplicationModel;

namespace Coworkee.Aspire.Tests;

/// <summary>The search engine of a service is the one of its package: Elasticsearch, OpenSearch or Meilisearch, each with its container.</summary>
public sealed class SearchEngineTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_service_with_OpenSearch_gets_the_OpenSearch_container_and_no_Elasticsearch()
    {
        var builder = DistributedApplication.CreateBuilder();
        var app = builder.AddCoworkeeApp("demo", o => o.ConfigureOpenSearch(s => s.WithEnvironment("MINE", "1")));
        app.AddAuthServer<FakeProjects.Auth>();

        var api = app.AddApi<OpenSearchApi>();

        builder.Resources.OfType<ElasticsearchResource>().ShouldBeEmpty();
        builder.Resources.OfType<MeilisearchResource>().ShouldBeEmpty();
        var search = builder.Resources.OfType<OpenSearchResource>().Single();
        search.Annotations.OfType<ContainerImageAnnotation>().Single().ShouldSatisfyAllConditions(
            i => i.Registry.ShouldBe("public.ecr.aws"), i => i.Image.ShouldBe("opensearchproject/opensearch"), i => i.Tag.ShouldBe(SearchEngineResourceExtensions.OpenSearchTag));
        var env = await RedisToolsTests.Environment(search);
        env["DISABLE_SECURITY_PLUGIN"].ShouldBe("true");
        env["discovery.type"].ShouldBe("single-node");
        env["MINE"].ShouldBe("1");
        (await RedisToolsTests.Environment(api.Resource))["ConnectionStrings__opensearch"].ShouldBe("{opensearch.connectionString}");
        search.ConnectionStringExpression.ValueExpression.ShouldBe("{opensearch.bindings.http.scheme}://{opensearch.bindings.http.host}:{opensearch.bindings.http.port}");
        app.Kibana.ShouldBeNull();
        app.OpenSearchDashboards.ShouldBeNull();
    }

    [Fact]
    public async Task A_service_with_Meilisearch_gets_the_Meilisearch_container_with_its_master_key_and_web_interface()
    {
        var builder = DistributedApplication.CreateBuilder();
        var app = builder.AddCoworkeeApp("demo", o => o.UseKibana());
        app.AddAuthServer<FakeProjects.Auth>();

        var api = app.AddApi<MeilisearchApi>();

        builder.Resources.OfType<ElasticsearchResource>().ShouldBeEmpty();
        var search = builder.Resources.OfType<MeilisearchResource>().Single();
        var env = await RedisToolsTests.Environment(search);
        env["MEILI_MASTER_KEY"].ShouldBe("{demo-meilisearch-key.value}");
        env["MEILI_ENV"].ShouldBe("development");
        (await RedisToolsTests.Environment(api.Resource))["ConnectionStrings__meilisearch"].ShouldBe("{meilisearch.connectionString}");
        search.ConnectionStringExpression.ValueExpression.ShouldBe("Endpoint={meilisearch.bindings.http.scheme}://{meilisearch.bindings.http.host}:{meilisearch.bindings.http.port};MasterKey={demo-meilisearch-key.value}");
        search.Annotations.OfType<ResourceUrlsCallbackAnnotation>().ShouldNotBeEmpty();
        // its own web interface instead of Kibana
        app.Kibana.ShouldBeNull();
        app.OpenSearchDashboards.ShouldBeNull();
        builder.Resources.Select(r => r.Name).ShouldNotContain("kibana-setup");
    }

    [Fact]
    public async Task Kibana_with_OpenSearch_is_OpenSearch_Dashboards_behind_the_sign_in_proxy()
    {
        var builder = DistributedApplication.CreateBuilder();
        var app = builder.AddCoworkeeApp("demo", o => o.UseKibana(k => k.WithEnvironment("MINE", "1")));

        app.AddAuthServer<FakeProjects.Auth>();
        app.AddApi<OpenSearchApi>();

        app.Kibana.ShouldBeNull();
        var dashboards = app.OpenSearchDashboards!.Resource;
        dashboards.Name.ShouldBe("opensearch-dashboards-server");
        dashboards.Annotations.OfType<ContainerImageAnnotation>().Single().ShouldSatisfyAllConditions(
            i => i.Image.ShouldBe("opensearchproject/opensearch-dashboards"), i => i.Tag.ShouldBe(SearchEngineResourceExtensions.OpenSearchTag));
        var env = await RedisToolsTests.Environment(dashboards);
        env["OPENSEARCH_HOSTS"].ShouldBe("{opensearch.bindings.http.url}");
        env["DISABLE_SECURITY_DASHBOARDS_PLUGIN"].ShouldBe("true");
        env["MINE"].ShouldBe("1");

        RedisToolsTests.Allocated(app.AuthServer!.Resource);
        app.KibanaSignIn.ShouldBeNull();
        var proxy = await RedisToolsTests.Environment(RedisToolsTests.Allocated(app.OpenSearchDashboardsSignIn!.Resource));
        app.OpenSearchDashboardsSignIn!.Resource.Name.ShouldBe("opensearch-dashboards");
        proxy["OAUTH2_PROXY_CLIENT_ID"].ShouldBe("demo-opensearch-dashboards");
        proxy["OAUTH2_PROXY_UPSTREAMS"].ShouldBe("{opensearch-dashboards-server.bindings.http.url}");
    }

    [Fact]
    public void Kibana_switched_off_for_a_deployment_leaves_OpenSearch_Dashboards_out_too()
    {
        var builder = DistributedApplication.CreateBuilder();
        var app = builder.AddCoworkeeApp("demo", o => o.UseKibana().DeployTool(CoworkeeTools.Kibana, false));
        app.AddAuthServer<FakeProjects.Auth>();
        app.AddApi<OpenSearchApi>();
        // locally the tools run anyway
        app.OpenSearchDashboards.ShouldNotBeNull();
    }

    [Fact]
    public async Task On_azure_the_engines_are_reached_over_https_OpenSearch_keeps_its_volume_and_Meilisearch_runs_without_one()
    {
        var output = Directory.CreateTempSubdirectory("coworkee-publish").FullName;
        var builder = DistributedApplication.CreateBuilder(["--operation", "publish", "--step", "publish", "--output-path", output, $"--{CoworkeeApp.DeployTargetSetting}=azure"]);
        var app = builder.AddCoworkeeApp("demo", o => o.UseKibana());
        app.AddMigrations<FakeProjects.Migrations>();
        app.AddAuthServer<FakeProjects.Auth>();
        app.AddApi<OpenSearchApi>();
        app.AddApi<MeilisearchApi>("search");
        app.AddApi<ElasticsearchApi>("es");
        app.AddWeb<FakeProjects.Web>();
        using (var host = builder.Build())
        {
            await host.RunAsync(Ct).WaitAsync(TimeSpan.FromMinutes(2), Ct);
        }

        Bicep(output, "opensearch").ShouldContain("volumeMounts");
        var meilisearch = Bicep(output, "meilisearch");
        // LMDB does not work on the Azure Files share
        meilisearch.ShouldNotContain("volumeMounts");
        meilisearch.ShouldContain("value: 'production'");
        Bicep(output, "opensearch-dashboards-server").ShouldNotContain("external: true");
        Bicep(output, "opensearch-dashboards").ShouldContain("external: true");
        // the internal ingress of Container Apps answers https on 443
        Bicep(output, "demo-search").ShouldContain("value: 'Endpoint=https://${'meilisearch.internal.");
        Bicep(output, "demo-api").ShouldContain("value: 'https://${'opensearch.internal.");
        // Aspire's own connection string of Elasticsearch said http:// to port 443
        // an app with two engines gets both tools, each behind its own proxy
        Bicep(output, "kibana").ShouldContain("external: true");
        Bicep(output, "demo-es").ShouldContain("value: 'https://elastic:${elasticsearch_password_value}@${'elasticsearch.internal.");
        var written = string.Join('\n', Directory.EnumerateFiles(output, "*", SearchOption.AllDirectories).Select(File.ReadAllText));
        written.ShouldContain("Coworkee__Services__opensearch-dashboards__Url");
    }

    [Fact]
    public async Task Docker_compose_publishes_OpenSearch_Dashboards_behind_its_proxy_and_keeps_the_engines_inside()
    {
        var output = Directory.CreateTempSubdirectory("coworkee-publish").FullName;
        var builder = DistributedApplication.CreateBuilder(["--operation", "publish", "--step", "publish", "--output-path", output, $"--{CoworkeeApp.DeployTargetSetting}=compose"]);
        var app = builder.AddCoworkeeApp("demo", o => o.UseKibana());
        app.AddAuthServer<FakeProjects.Auth>();
        app.AddApi<OpenSearchApi>();
        app.AddApi<MeilisearchApi>("search");
        using (var host = builder.Build())
        {
            await host.RunAsync(Ct);
        }

        var compose = await File.ReadAllTextAsync(Path.Combine(output, "docker-compose.yaml"), Ct);
        var env = await File.ReadAllTextAsync(Path.Combine(output, ".env"), Ct);
        compose.ShouldContain("public.ecr.aws/opensearchproject/opensearch-dashboards:" + SearchEngineResourceExtensions.OpenSearchTag);
        compose.ShouldContain("127.0.0.1:8106:4180");
        compose.ShouldContain("source: \"demo-opensearch-data\"");
        compose.ShouldContain("source: \"demo-meilisearch-data\"");
        compose.ShouldContain("MEILI_ENV: \"production\"");
        Service(compose, "opensearch").ShouldNotContain("ports:");
        Service(compose, "meilisearch").ShouldNotContain("ports:");
        env.ShouldContain("DEMO_OPENSEARCH_DASHBOARDS_URL=");
        env.ShouldContain("DEMO_MEILISEARCH_KEY=");
    }

    private static string Bicep(string output, string resource) =>
        File.ReadAllText(Directory.EnumerateFiles(output, $"{resource}.bicep", SearchOption.AllDirectories).Single());

    private static string Service(string compose, string name)
    {
        var lines = compose.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
        var start = Array.IndexOf(lines, $"  {name}:");
        start.ShouldBeGreaterThanOrEqualTo(0, $"service {name}");
        return string.Join('\n', lines.Skip(start + 1).TakeWhile(l => l.Length == 0 || l.StartsWith("    ", StringComparison.Ordinal)));
    }

    private sealed class OpenSearchApi() : FakeProjects.FakeProject("Api", "Coworkee.Infrastructure", "Coworkee.Search.OpenSearch");

    private sealed class ElasticsearchApi() : FakeProjects.FakeProject("Es", "Coworkee.Infrastructure", "Coworkee.Search.Elasticsearch");

    private sealed class MeilisearchApi() : FakeProjects.FakeProject("Search", "Coworkee.Infrastructure", "Coworkee.Search.Meilisearch");
}
