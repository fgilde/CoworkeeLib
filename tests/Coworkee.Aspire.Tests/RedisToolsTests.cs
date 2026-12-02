using Aspire.Hosting;
using Aspire.Hosting.ApplicationModel;
using Aspire.Hosting.Redis;
using Microsoft.Extensions.DependencyInjection;

namespace Coworkee.Aspire.Tests;

/// <summary>UseRedisCommander and UseRedisInsight: Aspire's Redis tools next to the Redis container, behind the sign-in proxy of the auth server.</summary>
public sealed class RedisToolsTests
{
    [Fact]
    public void The_redis_tools_come_only_when_asked_and_only_with_the_redis_container()
    {
        var builder = DistributedApplication.CreateBuilder();
        builder.AddCoworkeeApp("demo", o => o.UseRedisCommander().UseRedisInsight().WithoutRedisCommander().WithoutRedisInsight()).AddProjects();
        builder.Resources.OfType<RedisCommanderResource>().ShouldBeEmpty();
        builder.Resources.OfType<RedisInsightResource>().ShouldBeEmpty();

        builder = DistributedApplication.CreateBuilder();
        builder.AddCoworkeeApp("demo", o => o.UseRedisCommander().UseRedisInsight().WithoutRedis()).AddProjects();
        builder.Resources.OfType<RedisResource>().ShouldBeEmpty();
        builder.Resources.OfType<RedisCommanderResource>().ShouldBeEmpty();
        builder.Resources.OfType<RedisInsightResource>().ShouldBeEmpty();
        builder.Resources.Select(r => r.Name).ShouldNotContain("rediscommander-signin");
    }

    [Theory]
    [InlineData("rediscommander")]
    [InlineData("redisinsight")]
    public async Task Each_redis_tool_signs_in_at_the_auth_server_through_its_proxy(string tool)
    {
        var builder = DistributedApplication.CreateBuilder();
        var app = builder.AddCoworkeeApp("demo", o => o.UseRedisCommander(c => c.WithEnvironment("MINE", "1")).UseRedisInsight(i => i.WithEnvironment("MINE", "1")));

        app.AddProjects();
        Allocated(app.AuthServer!.Resource);

        var upstream = builder.Resources.OfType<ContainerResource>().Single(r => r.Name == tool);
        upstream.Annotations.OfType<EndpointAnnotation>().ShouldAllBe(e => !e.IsExternal);
        upstream.Annotations.OfType<ContainerImageAnnotation>().Last().Tag.ShouldNotBe("latest");
        (await Environment(upstream))["MINE"].ShouldBe("1");

        var proxy = builder.Resources.OfType<ContainerResource>().Single(r => r.Name == $"{tool}-signin");
        var env = await Environment(Allocated(proxy));
        env["OAUTH2_PROXY_CLIENT_ID"].ShouldBe($"demo-{tool}");
        env["OAUTH2_PROXY_CLIENT_SECRET"].ShouldBe($"{{demo-{tool}-secret.value}}");
        env["OAUTH2_PROXY_UPSTREAMS"].ShouldBe($"{{{tool}.bindings.http.url}}");
        env["OAUTH2_PROXY_REDIRECT_URL"].ShouldBe("http://localhost:8180/oauth2/callback");
        env["OAUTH2_PROXY_LOGIN_URL"].ShouldBe("https://localhost:8180/connect/authorize");
        env["OAUTH2_PROXY_OIDC_ISSUER_URL"].ShouldBe("https://localhost:8180/");
        env["OAUTH2_PROXY_REDEEM_URL"].ShouldBe("{demo-auth.bindings.https.url}/connect/token");
        env["OAUTH2_PROXY_COOKIE_NAME"].ShouldBe($"_demo_{tool}");
        proxy.Annotations.OfType<WaitAnnotation>().Select(w => w.Resource.Name).ShouldBe([tool, "demo-auth"], ignoreOrder: true);

        var auth = await Environment(app.AuthServer.Resource);
        var client = auth.Single(e => e.Value == $"demo-{tool}").Key.Replace("__ClientId", "", StringComparison.Ordinal);
        auth[$"{client}__SystemAdministratorsOnly"].ShouldBe("true");
        auth[$"{client}__ShowInLauncher"].ShouldBe("false");
        auth[$"{client}__RedirectUris__0"].ShouldBe($"{{{tool}-signin.bindings.http.url}}/oauth2/callback");
    }

    [Fact]
    public void A_redis_container_added_before_the_auth_server_gets_its_tools_signed_in_with_it()
    {
        var builder = DistributedApplication.CreateBuilder();
        var app = builder.AddCoworkeeApp("demo", o => o.UseRedisCommander().UseRedisInsight());

        _ = app.Redis;
        builder.Resources.Select(r => r.Name).ShouldNotContain("rediscommander-signin");
        app.AddProjects();

        builder.Resources.Select(r => r.Name).ShouldContain("rediscommander-signin");
        builder.Resources.Select(r => r.Name).ShouldContain("redisinsight-signin");
    }

    [Fact]
    public void Without_an_auth_server_the_tools_have_no_proxy_and_a_deployment_leaves_them_out()
    {
        var builder = DistributedApplication.CreateBuilder(["--operation", "publish"]);
        var app = builder.AddCoworkeeApp("demo", o => o.UseRedisCommander().UseRedisInsight());

        _ = app.Redis;

        builder.Resources.Select(r => r.Name).ShouldNotContain("rediscommander-signin");
        foreach (var tool in builder.Resources.Where(r => r is RedisCommanderResource or RedisInsightResource))
        {
            // Aspire's own publish rule for them: nothing on a public ingress without the sign-in
            tool.Annotations.OfType<ManifestPublishingCallbackAnnotation>().ShouldContain(ManifestPublishingCallbackAnnotation.Ignore);
        }
    }

    [Fact]
    public async Task The_services_know_the_redis_tools_by_their_sign_in_only()
    {
        var builder = DistributedApplication.CreateBuilder();
        var app = builder.AddCoworkeeApp("demo", o => o.UseRedisCommander().UseRedisInsight()).AddProjects();

        var env = await Callbacks(builder, app.Apis[0].Resource);

        env.Keys.ShouldContain("Coworkee__Services__rediscommander-signin__Url");
        env.Keys.ShouldContain("Coworkee__Services__redisinsight-signin__Url");
        env.Keys.ShouldNotContain("Coworkee__Services__rediscommander__Url");
        env.Keys.ShouldNotContain("Coworkee__Services__redisinsight__Url");
        // the Services page shows names, not resource names
        env["Coworkee__Services__rediscommander-signin__Title"].ShouldBe("Redis Commander");
        env["Coworkee__Services__redisinsight-signin__Title"].ShouldBe("RedisInsight");
        env.Keys.ShouldNotContain("Coworkee__Services__demo-api__Title");
    }

    [Fact]
    public async Task The_redis_container_links_its_tools_through_the_sign_in_only()
    {
        var builder = DistributedApplication.CreateBuilder();
        var app = builder.AddCoworkeeApp("demo", o => o.UseRedisCommander().UseRedisInsight()).AddProjects();
        var redis = app.Redis!.Resource;
        foreach (var resource in builder.Resources.OfType<IResourceWithEndpoints>())
        {
            Allocated(resource);
        }

        // Aspire adds its "Manage (Commander)" and "Manage (Insights)" links to the Redis container before the start
        // the subscribers of the event want the orchestrator's options, which nothing here starts
        builder.Configuration["DcpPublisher:CliPath"] = "dcp";
        builder.Configuration["DcpPublisher:DashboardPath"] = "dashboard";
        await using var host = builder.Build();
        await builder.Eventing.PublishAsync(new BeforeStartEvent(host.Services, host.Services.GetRequiredService<DistributedApplicationModel>()), TestContext.Current.CancellationToken);

        var urls = new List<ResourceUrlAnnotation>();
        var context = new ResourceUrlsCallbackContext(builder.ExecutionContext, redis, urls, TestContext.Current.CancellationToken);
        foreach (var callback in redis.Annotations.OfType<ResourceUrlsCallbackAnnotation>())
        {
            await callback.Callback(context);
        }

        urls.ShouldNotContain(u => u.Endpoint != null && (u.Endpoint.Resource.Name == "rediscommander" || u.Endpoint.Resource.Name == "redisinsight"));
    }

    [Fact]
    public async Task Webdatastudio_opens_redis_too_when_both_are_there()
    {
        var builder = DistributedApplication.CreateBuilder();
        var app = builder.AddCoworkeeApp("demo", o => o.UseWebDataStudio()).AddProjects();

        var studio = await Environment(app.WebDataStudio!.Resource);
        studio["WDS_CONN_REDIS"].ShouldStartWith("{redis.bindings.tcp.host}:{redis.bindings.tcp.port},password={redis-password.value}");
        studio["WDS_CONN_REDIS_ENGINE"].ShouldBe("redis");

        builder = DistributedApplication.CreateBuilder();
        app = builder.AddCoworkeeApp("demo", o => o.UseWebDataStudio().WithoutRedis()).AddProjects();
        (await Environment(app.WebDataStudio!.Resource)).Keys.ShouldNotContain("WDS_CONN_REDIS");
    }

    [Fact]
    public async Task Webdatastudio_opens_a_redis_of_the_app_hosts_own()
    {
        var builder = DistributedApplication.CreateBuilder();
        var redis = builder.AddConnectionString("cache");
        var app = builder.AddCoworkeeApp("demo", o => o.UseRedis(redis).UseWebDataStudio().UseRedisCommander()).AddProjects();

        (await Environment(app.WebDataStudio!.Resource))["WDS_CONN_REDIS"].ShouldBe("{cache.connectionString}");
        builder.Resources.OfType<RedisCommanderResource>().ShouldBeEmpty();
    }

    internal static async Task<Dictionary<string, object>> Callbacks(IDistributedApplicationBuilder builder, IResource service)
    {
        var env = new Dictionary<string, object>();
        foreach (var callback in service.Annotations.OfType<EnvironmentCallbackAnnotation>())
        {
            await callback.Callback(new EnvironmentCallbackContext(builder.ExecutionContext, env, TestContext.Current.CancellationToken));
        }

        return env;
    }

    internal static T Allocated<T>(T resource)
        where T : IResourceWithEndpoints
    {
        foreach (var endpoint in resource.Annotations.OfType<EndpointAnnotation>())
        {
            endpoint.AllocatedEndpoint ??= new AllocatedEndpoint(endpoint, "localhost", 8180);
        }

        return resource;
    }

    internal static async Task<Dictionary<string, string?>> Environment(IResourceWithEnvironment resource) =>
        await resource.GetEnvironmentVariableValuesAsync(DistributedApplicationOperation.Publish);
}
