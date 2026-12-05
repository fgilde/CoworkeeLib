using Aspire.Hosting;
using Aspire.Hosting.ApplicationModel;
using Microsoft.Extensions.DependencyInjection;
using Nextended.Aspire.Hosting.Midway;

namespace Coworkee.Aspire.Tests;

/// <summary>UseMidway: Midway with its own sign-in at the auth server, its listeners, the addresses the services get, and a deployment that keeps the listeners inside.</summary>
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
    public async Task Midway_signs_in_at_the_auth_server_itself_and_the_services_get_its_api_forward_proxy_and_capture_path()
    {
        var builder = DistributedApplication.CreateBuilder();
        var app = builder.AddCoworkeeApp("demo", o => o.UseMidway()).AddProjects();
        await StartAsync(builder);

        builder.Resources.ShouldNotContain(r => r.Name == "midway-signin");
        var midway = await RedisToolsTests.Environment(app.Midway!.Resource);
        midway["MIDWAY_OIDC_CLIENT_ID"].ShouldBe("demo-midway");
        midway["MIDWAY_OIDC_ADMINS"].ShouldBe("admin");
        midway["MIDWAY_OIDC_DEFAULT_ROLE"].ShouldBe("none");
        midway["MIDWAY_REQUIRE_AUTH"].ShouldBe("true");
        midway.Keys.ShouldContain("MIDWAY_OIDC_CLIENT_SECRET");
        app.Midway.Resource.Annotations.OfType<ContainerImageAnnotation>().Single().Tag.ShouldBe(CoworkeeApp.MidwayImageTag);
        var auth = await RedisToolsTests.Environment(app.AuthServer!.Resource);
        var client = auth.Single(e => e.Value == "demo-midway").Key.Replace("__ClientId", "", StringComparison.Ordinal);
        auth[$"{client}__SystemAdministratorsOnly"].ShouldBe("true");

        foreach (var service in app.Apis.Select(a => a.Resource).Append(app.Web!.Resource))
        {
            var env = await RedisToolsTests.Environment(service);
            env["Coworkee__Midway__Url"].ShouldBe("{midway.bindings.http.url}");
            env["Coworkee__Midway__ProxyUrl"].ShouldBe("{midway.bindings.outbound.url}");
            env["Coworkee__Midway__CaptureUrl"].ShouldBe("{midway.bindings.http.url}/capture/capture");
        }
    }

    [Fact]
    public async Task On_azure_the_ui_and_the_capture_path_are_public_and_the_listeners_internal_tcp_ports()
    {
        var output = await PublishFolderAsync("azure", o => o.UseMidway());

        var midway = Bicep(output, "midway");
        midway.ShouldMatch(@"ingress: \{\s+external: true\s+targetPort: 8080\s+transport: 'http'\s+additionalPortMappings: \[\s+\{\s+external: false\s+targetPort: 9000\s+\}\s+\{\s+external: false\s+targetPort: 9001");
        midway.ShouldContain("value: 'true'"); // DecryptHttps
        midway.ShouldContain("ASPNETCORE_FORWARDEDHEADERS_ENABLED");
        midway.ShouldContain("MIDWAY_OIDC_CLIENT_ID");
        midway.ShouldContain($"midway:{CoworkeeApp.MidwayImageTag}");
        // the CA has to stay the same across revisions: a volume, one replica
        midway.ShouldContain("mountPath: '/data'");
        midway.ShouldContain("maxReplicas: 1");
        Directory.EnumerateFiles(output, "midway-signin.bicep", SearchOption.AllDirectories).ShouldBeEmpty();
        var api = Bicep(output, "demo-api");
        api.ShouldContain("value: 'http://midway:9000'");
        api.ShouldContain("/capture/capture");
        api.ShouldContain("name: 'Coworkee__Midway__Url'");
    }

    [Fact]
    public async Task With_docker_compose_midway_gets_the_port_of_its_ui()
    {
        var output = await PublishFolderAsync("compose", o => o.UseMidway());
        var compose = await File.ReadAllTextAsync(Path.Combine(output, "docker-compose.yaml"), TestContext.Current.CancellationToken);

        var midway = Service(compose, "midway");
        midway.ShouldContain("source: \"demo-midway-data\"");
        midway.ShouldContain("127.0.0.1:8104:8080");
        compose.ShouldNotContain("midway-signin");
        Service(compose, "demo-api").ShouldContain("Coworkee__Midway__ProxyUrl: \"http://midway:9000\"");
        Service(compose, "demo-api").ShouldContain("Coworkee__Midway__CaptureUrl: \"http://midway:8080/capture/capture\"");
    }

    [Fact]
    public async Task Kubernetes_takes_midway_and_its_addresses_along()
    {
        var output = await PublishFolderAsync("k8s", o => o.UseMidway());
        var written = string.Join('\n', Directory.EnumerateFiles(output, "*", SearchOption.AllDirectories).Select(File.ReadAllText));

        written.ShouldContain("ghcr.io/fgilde/midway");
        written.ShouldContain("Coworkee__Midway__ProxyUrl");
        written.ShouldContain("MIDWAY_OIDC_CLIENT_ID");
        written.ShouldNotContain("midway-signin");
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
