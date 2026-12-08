using System.Text;
using Aspire.Hosting;
using Aspire.Hosting.ApplicationModel;
using Microsoft.Extensions.DependencyInjection;

namespace Coworkee.Aspire.Tests;

/// <summary>UseUptimeKuma: Kuma with its setup script, a monitor for every service and tool, the sign-in proxy with the public status page, and the deployments.</summary>
public sealed class UptimeKumaTests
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

    // the monitors as the setup script reads them: name, address, accepted status codes
    internal static List<(string Name, string? Url, string? Accept)> Monitors(IReadOnlyDictionary<string, string?> env)
    {
        var monitors = new List<(string, string?, string?)>();
        for (var i = 0; env.TryGetValue($"COWORKEE_KUMA_MONITOR_{i}_NAME", out var name); i++)
        {
            monitors.Add((name!, env[$"COWORKEE_KUMA_MONITOR_{i}_URL"], env[$"COWORKEE_KUMA_MONITOR_{i}_ACCEPT"]));
        }

        return monitors;
    }

    [Fact]
    public void Uptime_kuma_comes_only_when_asked_with_its_setup_script_and_a_volume_of_the_app()
    {
        var builder = DistributedApplication.CreateBuilder();
        builder.AddCoworkeeApp("demo", o => o.UseUptimeKuma().WithoutUptimeKuma()).AddProjects();
        builder.Resources.ShouldNotContain(r => r.Name == CoworkeeTools.UptimeKuma);

        builder = DistributedApplication.CreateBuilder();
        var app = builder.AddCoworkeeApp("demo", o => o.UseUptimeKuma(k => k.WithEnvironment("MINE", "1"))).AddProjects();
        var kuma = app.UptimeKuma!.Resource;
        kuma.Name.ShouldBe(CoworkeeTools.UptimeKuma);
        var image = kuma.Annotations.OfType<ContainerImageAnnotation>().Single();
        (image.Image, image.Tag).ShouldBe((CoworkeeApp.UptimeKumaImage, CoworkeeApp.UptimeKumaTag));
        kuma.Annotations.OfType<EndpointAnnotation>().Single().TargetPort.ShouldBe(3001);
        var volume = kuma.Annotations.OfType<ContainerMountAnnotation>().Single();
        (volume.Source, volume.Target, volume.Type).ShouldBe(("demo-uptimekuma-data", "/app/data", ContainerMountType.Volume));
        CoworkeeTools.All.ShouldContain(CoworkeeTools.UptimeKuma);
        CoworkeeTools.Title("uptimekuma-signin").ShouldBe("Uptime Kuma");
        app.UptimeKumaStatusPath.ShouldBe("/status/demo");
    }

    [Fact]
    public void An_ephemeral_run_keeps_no_volume()
    {
        var builder = DistributedApplication.CreateBuilder([$"--{CoworkeeAppExtensions.EphemeralSetting}=true"]);
        var app = builder.AddCoworkeeApp("demo", o => o.UseUptimeKuma()).AddProjects();

        app.UptimeKuma!.Resource.Annotations.OfType<ContainerMountAnnotation>().ShouldBeEmpty();
    }

    [Fact]
    public async Task Kuma_runs_its_setup_script_in_its_own_process_with_the_administrator_and_the_status_page_of_the_app()
    {
        var builder = DistributedApplication.CreateBuilder();
        var app = builder.AddCoworkeeApp("demo", o =>
        {
            o.Administrator = new("admin@demo.test", "Secret123!");
            o.DisplayName = "Demo Shop";
            o.UseUptimeKuma(k => k.WithEnvironment("MINE", "1"));
        }).AddProjects();
        await StartAsync(builder);

        var kuma = app.UptimeKuma!.Resource;
        var args = await kuma.GetArgumentValuesAsync(DistributedApplicationOperation.Publish);
        args.ShouldBe(["node", "-e", "eval(Buffer.from(process.env.COWORKEE_KUMA_SETUP,'base64').toString())"]);
        var env = await RedisToolsTests.Environment(kuma);
        env["MINE"].ShouldBe("1");
        env["UPTIME_KUMA_DB_TYPE"].ShouldBe("sqlite");
        var script = Encoding.UTF8.GetString(Convert.FromBase64String(env["COWORKEE_KUMA_SETUP"]!));
        script.ShouldContain("require(\"./server/server.js\")");
        script.ShouldContain("socket.io-client");
        env["COWORKEE_KUMA_USER"].ShouldBe("admin@demo.test");
        env["COWORKEE_KUMA_PASSWORD"].ShouldBe("{demo-admin-password.value}");
        env["COWORKEE_KUMA_STATUS_SLUG"].ShouldBe("demo");
        env["COWORKEE_KUMA_STATUS_TITLE"].ShouldBe("Demo Shop");
        env["COWORKEE_KUMA_STATUS_DESCRIPTION"].ShouldBe("The services of Demo Shop");
    }

    [Fact]
    public async Task Kuma_signs_in_through_its_proxy_with_its_own_login_off_and_the_status_page_passes_without_sign_in()
    {
        var builder = DistributedApplication.CreateBuilder();
        var app = builder.AddCoworkeeApp("demo", o => o.UseUptimeKuma()).AddProjects();
        await StartAsync(builder);

        var proxy = app.UptimeKumaSignIn!.Resource;
        proxy.Name.ShouldBe("uptimekuma-signin");
        var proxyEnv = await RedisToolsTests.Environment(proxy);
        proxyEnv["OAUTH2_PROXY_UPSTREAMS"].ShouldBe("{uptimekuma.bindings.http.url}");
        proxyEnv["OAUTH2_PROXY_CLIENT_ID"].ShouldBe("demo-uptimekuma");
        var skipped = proxyEnv["OAUTH2_PROXY_SKIP_AUTH_ROUTES"]!.Split(',');
        skipped.ShouldContain("^/status/");
        skipped.ShouldContain("^/api/status-page/");
        // the socket.io API changes everything: never without sign-in while Kuma's own login is off
        skipped.ShouldNotContain(s => s.Contains("socket.io", StringComparison.Ordinal) || s == "^/api/");

        var env = await RedisToolsTests.Callbacks(builder, app.UptimeKuma!.Resource);
        env["COWORKEE_KUMA_DISABLE_AUTH"].ShouldBe("true");
        // links of Kuma (notifications) name the proxy's address
        env["COWORKEE_KUMA_PRIMARY_URL"].ShouldBe("http://localhost:8180");

        var auth = await RedisToolsTests.Environment(app.AuthServer!.Resource);
        var client = auth.Single(e => e.Value == "demo-uptimekuma").Key.Replace("__ClientId", "", StringComparison.Ordinal);
        auth[$"{client}__SystemAdministratorsOnly"].ShouldBe("true");
        // the services page lists the proxy, not Kuma itself
        var web = await RedisToolsTests.Environment(app.Web!.Resource);
        web.Keys.ShouldContain("Coworkee__Services__uptimekuma-signin__Url");
        web.Keys.ShouldNotContain("Coworkee__Services__uptimekuma__Url");
    }

    [Fact]
    public async Task Without_the_auth_server_kuma_keeps_its_own_login()
    {
        var builder = DistributedApplication.CreateBuilder();
        var app = builder.AddCoworkeeApp("demo", o => o.UseUptimeKuma());
        app.AddMigrations<FakeProjects.Migrations>();
        await StartAsync(builder);

        app.UptimeKumaSignIn.ShouldBeNull();
        var env = await RedisToolsTests.Callbacks(builder, app.UptimeKuma!.Resource);
        env.ShouldNotContainKey("COWORKEE_KUMA_DISABLE_AUTH");
        env["COWORKEE_KUMA_PRIMARY_URL"].ShouldBe("http://localhost:8180");
    }

    [Fact]
    public async Task Every_service_gets_a_health_monitor_and_every_tool_one_at_its_address()
    {
        var builder = DistributedApplication.CreateBuilder();
        var app = builder.AddCoworkeeApp("demo", o => o.UseUptimeKuma().UseN8n()).AddProjects();
        await StartAsync(builder);

        var monitors = Monitors(await RedisToolsTests.Environment(app.UptimeKuma!.Resource));
        // the services by their http endpoint (the development certificate is not needed inside), their health check
        monitors.ShouldContain(("demo-api", "{demo-api.bindings.http.url}/health", "200-299"));
        monitors.ShouldContain(("demo-auth", "{demo-auth.bindings.http.url}/health", "200-299"));
        monitors.ShouldContain(("demo-web", "{demo-web.bindings.http.url}/health", "200-299"));
        // a tool behind its sign-in proxy: the proxy, as on the Services page; any answer below 500 counts
        monitors.ShouldContain(("n8n", "{n8n-signin.bindings.http.url}", "200-499"));
        monitors.ShouldNotContain(m => m.Url == "{n8n.bindings.http.url}");
        // not the migrations (they finish), not Kuma itself
        monitors.ShouldNotContain(m => m.Name.Contains("migrations", StringComparison.Ordinal) || m.Name == "Uptime Kuma");
        monitors.Select(m => m.Name).ShouldBeUnique();
    }

    [Fact]
    public async Task On_docker_compose_the_proxy_gets_its_loopback_port_and_kuma_its_volume()
    {
        var output = Directory.CreateTempSubdirectory("coworkee-publish").FullName;
        var builder = DistributedApplication.CreateBuilder(["--operation", "publish", "--step", "publish", "--output-path", output, $"--{CoworkeeApp.DeployTargetSetting}=compose"]);
        var app = builder.AddCoworkeeApp("demo", o => o.UseUptimeKuma());
        app.AddMigrations<FakeProjects.Migrations>();
        app.AddAuthServer<FakeProjects.Auth>();
        app.AddApi<FakeProjects.Api>();
        app.AddWeb<FakeProjects.Web>();
        using (var host = builder.Build())
        {
            await host.RunAsync(TestContext.Current.CancellationToken).WaitAsync(TimeSpan.FromMinutes(2), TestContext.Current.CancellationToken);
        }

        var compose = await File.ReadAllTextAsync(Path.Combine(output, "docker-compose.yaml"), TestContext.Current.CancellationToken);
        compose.ShouldContain($"docker.io/{CoworkeeApp.UptimeKumaImage}:{CoworkeeApp.UptimeKumaTag}");
        compose.ShouldContain("127.0.0.1:8106:4180");
        compose.ShouldContain("source: \"demo-uptimekuma-data\"");
        compose.ShouldContain("COWORKEE_KUMA_USER: \"${DEMO_ADMIN_EMAIL}\"");
        compose.ShouldContain("COWORKEE_KUMA_PASSWORD: \"${DEMO_ADMIN_PASSWORD}\"");
        compose.ShouldContain("COWORKEE_KUMA_PRIMARY_URL: \"${DEMO_UPTIMEKUMA_SIGNIN_URL}\"");
        compose.ShouldContain("COWORKEE_KUMA_MONITOR_0_URL: \"http://demo-auth:8080/health\"");
        compose.ShouldContain("Coworkee__Services__uptimekuma-signin__Url");
    }

    [Fact]
    public async Task On_azure_kuma_keeps_its_sqlite_in_the_container_and_monitors_the_internal_addresses()
    {
        var output = Directory.CreateTempSubdirectory("coworkee-publish").FullName;
        var builder = DistributedApplication.CreateBuilder(["--operation", "publish", "--step", "publish", "--output-path", output, $"--{CoworkeeApp.DeployTargetSetting}=azure"]);
        // every tool with a web interface: Kuma refers to each of them
        var app = builder.AddCoworkeeApp("demo", o => o.UseUptimeKuma().UseGrafana().UseSigNoz().UseN8n().UseMidway().UseWebDataStudio().UseRedisCommander().UseRedisInsight().UseRabbitMq());
        app.AddMigrations<FakeProjects.Migrations>();
        app.AddAuthServer<FakeProjects.Auth>();
        app.AddApi<FakeProjects.Api>();
        app.AddWeb<FakeProjects.Web>();
        using (var host = builder.Build())
        {
            await host.RunAsync(TestContext.Current.CancellationToken).WaitAsync(TimeSpan.FromMinutes(2), TestContext.Current.CancellationToken);
        }

        var kuma = await File.ReadAllTextAsync(Directory.EnumerateFiles(output, "uptimekuma.bicep", SearchOption.AllDirectories).Single(), TestContext.Current.CancellationToken);
        // SQLite in WAL mode on Azure Files over SMB: no volume
        kuma.ShouldNotContain("volumeMounts");
        kuma.ShouldContain("external: false");
        // the services' public addresses (Container Apps' certificates), the tools' too
        kuma.ShouldContain("value: '${'https://demo-api.${aca_outputs_azure_container_apps_environment_default_domain}'}/health'");
        kuma.ShouldContain("value: 'https://grafana.${aca_outputs_azure_container_apps_environment_default_domain}'");
        kuma.ShouldContain("COWORKEE_KUMA_DISABLE_AUTH");
        kuma.ShouldContain("maxReplicas: 1");
        var written = string.Join('\n', Directory.EnumerateFiles(output, "*", SearchOption.AllDirectories).Select(File.ReadAllText));
        written.ShouldContain("Coworkee__Services__uptimekuma-signin__Url");
    }

    [Fact]
    public async Task Kuma_can_be_left_out_of_a_deployment()
    {
        var output = Directory.CreateTempSubdirectory("coworkee-publish").FullName;
        var builder = DistributedApplication.CreateBuilder(["--operation", "publish", "--step", "publish", "--output-path", output, $"--{CoworkeeApp.DeployTargetSetting}=compose",
            $"--{CoworkeeApp.DeployToolsSetting}:{CoworkeeTools.UptimeKuma}=false"]);
        var app = builder.AddCoworkeeApp("demo", o => o.UseUptimeKuma());

        app.UptimeKuma.ShouldBeNull();
    }
}
