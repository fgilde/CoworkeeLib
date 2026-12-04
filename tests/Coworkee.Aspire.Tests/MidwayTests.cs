using Aspire.Hosting;
using Aspire.Hosting.ApplicationModel;
using Microsoft.Extensions.DependencyInjection;
using Nextended.Aspire.Hosting.Midway;

namespace Coworkee.Aspire.Tests;

/// <summary>UseMidway: Midway behind its sign-in proxy, its listeners, the addresses the services get, and a deployment that keeps the listeners inside.</summary>
public sealed class MidwayTests
{
    private static async Task StartAsync(IDistributedApplicationBuilder builder)
    {
        foreach (var resource in builder.Resources.OfType<IResourceWithEndpoints>())
        {
            RedisToolsTests.Allocated(resource);
        }

        // the subscribers of the event want the orchestrator's options, which nothing here starts
        builder.Configuration["DcpPublisher:CliPath"] = "dcp";
        builder.Configuration["DcpPublisher:DashboardPath"] = "dashboard";
        var host = builder.Build();
        await builder.Eventing.PublishAsync(new BeforeStartEvent(host.Services, host.Services.GetRequiredService<DistributedApplicationModel>()), TestContext.Current.CancellationToken);
    }

    [Fact]
    public void Midway_comes_only_when_asked_with_a_decrypting_forward_proxy_a_capture_listener_and_a_volume_of_the_app()
    {
        var builder = DistributedApplication.CreateBuilder();
        builder.AddCoworkeeApp("demo", o => o.UseMidway().WithoutMidway()).AddProjects();
        builder.Resources.OfType<MidwayResource>().ShouldBeEmpty();

        builder = DistributedApplication.CreateBuilder();
        var app = builder.AddCoworkeeApp("demo", o => o.UseMidway(m => m.WithMaxExchanges(100))).AddProjects();
        var midway = app.Midway!.Resource;
        midway.Name.ShouldBe(CoworkeeTools.Midway);
        midway.Routes.Single(r => r.Name == MidwayResource.OutboundRouteName).ShouldSatisfyAllConditions(r => r.Mode.ShouldBe("forward"), r => r.DecryptHttps.ShouldBeTrue());
        midway.Routes.Single(r => r.Name == CoworkeeApp.MidwayCaptureListener).Mode.ShouldBe("capture");
        // not Nextended's volume named after the resource only, which every app on the machine would share
        var volume = midway.Annotations.OfType<ContainerMountAnnotation>().Single(m => m.Target == "/data");
        volume.Type.ShouldBe(ContainerMountType.Volume);
        volume.Source.ShouldNotBe("midway-data-midway");
        volume.Source.ShouldNotBeNullOrEmpty();
        midway.Annotations.OfType<EnvironmentCallbackAnnotation>().ShouldNotBeEmpty();
    }

    [Fact]
    public void An_ephemeral_run_keeps_no_volume()
    {
        var builder = DistributedApplication.CreateBuilder([$"--{CoworkeeAppExtensions.EphemeralSetting}=true"]);
        var app = builder.AddCoworkeeApp("demo", o => o.UseMidway()).AddProjects();

        app.Midway!.Resource.Annotations.OfType<ContainerMountAnnotation>().ShouldBeEmpty();
    }

    [Fact]
    public async Task Midway_signs_in_through_its_proxy_and_the_services_get_its_api_forward_proxy_and_capture_listener()
    {
        var builder = DistributedApplication.CreateBuilder();
        var app = builder.AddCoworkeeApp("demo", o => o.UseMidway()).AddProjects();
        await StartAsync(builder);

        var proxy = builder.Resources.Single(r => r.Name == "midway-signin");
        var proxyEnv = await RedisToolsTests.Environment((IResourceWithEnvironment)proxy);
        proxyEnv["OAUTH2_PROXY_UPSTREAMS"].ShouldBe("{midway.bindings.http.url}");
        proxyEnv["OAUTH2_PROXY_CLIENT_ID"].ShouldBe("demo-midway");
        var auth = await RedisToolsTests.Environment(app.AuthServer!.Resource);
        var client = auth.Single(e => e.Value == "demo-midway").Key.Replace("__ClientId", "", StringComparison.Ordinal);
        auth[$"{client}__SystemAdministratorsOnly"].ShouldBe("true");

        foreach (var service in app.Apis.Select(a => a.Resource).Append(app.Web!.Resource))
        {
            var env = await RedisToolsTests.Environment(service);
            env["Coworkee__Midway__Url"].ShouldBe("{midway.bindings.http.url}");
            env["Coworkee__Midway__ProxyUrl"].ShouldBe("{midway.bindings.outbound.url}");
            env["Coworkee__Midway__CaptureUrl"].ShouldBe("{midway.bindings.capture.url}");
        }

        // the services page lists the proxy, not Midway itself
        (await RedisToolsTests.Environment(app.Apis[0].Resource)).Keys.ShouldNotContain("Coworkee__Services__midway__Url");
    }

    [Fact]
    public async Task On_azure_the_ui_is_reached_through_the_sign_in_proxy_only_and_the_listeners_are_internal_tcp_ports()
    {
        var output = await PublishFolderAsync("azure", o => o.UseMidway());

        var midway = Bicep(output, "midway");
        midway.ShouldMatch(@"ingress: \{\s+external: false\s+targetPort: 8080\s+transport: 'http'\s+additionalPortMappings: \[\s+\{\s+external: false\s+targetPort: 9000\s+\}\s+\{\s+external: false\s+targetPort: 9001");
        midway.ShouldContain("value: 'true'"); // DecryptHttps
        // the CA has to stay the same across revisions: a volume, one replica
        midway.ShouldContain("mountPath: '/data'");
        midway.ShouldContain("maxReplicas: 1");
        Bicep(output, "midway-signin").ShouldMatch("external: true");
        var api = Bicep(output, "demo-api");
        api.ShouldContain("value: 'http://midway:9000'");
        api.ShouldContain("value: 'http://midway:9001'");
        api.ShouldContain("name: 'Coworkee__Midway__Url'");
        api.ShouldContain("Coworkee__Services__midway-signin__Url");
    }

    [Fact]
    public async Task With_docker_compose_only_the_sign_in_proxy_gets_a_port()
    {
        var output = await PublishFolderAsync("compose", o => o.UseMidway());
        var compose = await File.ReadAllTextAsync(Path.Combine(output, "docker-compose.yaml"), TestContext.Current.CancellationToken);

        var midway = Service(compose, "midway");
        midway.ShouldNotContain("ports:");
        midway.ShouldContain("source: \"demo-midway-data\"");
        compose.ShouldContain("127.0.0.1:8104:4180");
        Service(compose, "demo-api").ShouldContain("Coworkee__Midway__ProxyUrl: \"http://midway:9000\"");
        Service(compose, "demo-api").ShouldContain("Coworkee__Midway__CaptureUrl: \"http://midway:9001\"");
    }

    [Fact]
    public async Task Kubernetes_takes_midway_and_its_addresses_along()
    {
        var output = await PublishFolderAsync("k8s", o => o.UseMidway());
        var written = string.Join('\n', Directory.EnumerateFiles(output, "*", SearchOption.AllDirectories).Select(File.ReadAllText));

        written.ShouldContain("ghcr.io/fgilde/midway");
        written.ShouldContain("Coworkee__Midway__ProxyUrl");
        written.ShouldContain("midway-signin");
    }

    [Fact]
    public async Task Without_the_auth_server_a_deployment_leaves_midway_out_and_the_services_know_nothing_of_it()
    {
        var output = await PublishFolderAsync("compose", o => o.UseMidway(), authServer: false);
        var compose = await File.ReadAllTextAsync(Path.Combine(output, "docker-compose.yaml"), TestContext.Current.CancellationToken);

        compose.ShouldNotContain("fgilde/midway");
        compose.ShouldNotContain("Coworkee__Midway");
    }

    [Fact]
    public async Task Midway_can_be_left_out_of_a_deployment()
    {
        var output = await PublishFolderAsync("compose", o => o.UseMidway(), args: $"--{CoworkeeApp.DeployToolsSetting}:midway=false");
        var compose = await File.ReadAllTextAsync(Path.Combine(output, "docker-compose.yaml"), TestContext.Current.CancellationToken);

        compose.ShouldNotContain("midway");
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

    private static async Task<string> PublishFolderAsync(string target, Action<CoworkeeAppOptions> configure, bool authServer = true, params string[] args)
    {
        var output = Directory.CreateTempSubdirectory("coworkee-publish").FullName;
        var builder = DistributedApplication.CreateBuilder(["--operation", "publish", "--step", "publish", "--output-path", output, $"--{CoworkeeApp.DeployTargetSetting}={target}", .. args]);
        var app = builder.AddCoworkeeApp("demo", configure);
        app.AddMigrations<FakeProjects.Migrations>();
        if (authServer)
        {
            app.AddAuthServer<FakeProjects.Auth>();
            app.AddApi<FakeProjects.Api>();
        }
        else
        {
            app.AddWorker<FakeProjects.Api>("worker");
        }

        using var host = builder.Build();
        await host.RunAsync(TestContext.Current.CancellationToken).WaitAsync(TimeSpan.FromMinutes(2), TestContext.Current.CancellationToken);
        return output;
    }
}
