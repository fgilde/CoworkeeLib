using System.Text.Json.Nodes;
using Aspire.Hosting;
using Aspire.Hosting.ApplicationModel;
using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;
using DotNet.Testcontainers.Volumes;

namespace Coworkee.Aspire.Tests;

/// <summary>
/// The setup script of Uptime Kuma in a real container, started the way the app host starts it: administrator, monitors and status page on the first start,
/// the same again on the next one, removed services, a changed password and Kuma's own login switched on again.
/// </summary>
public sealed class UptimeKumaSetupTests : IAsyncLifetime
{
    private readonly string _id = Guid.NewGuid().ToString("N")[..8];
    private IVolume _data = null!;
    private IReadOnlyList<string> _args = null!;
    private string _script = null!;
    private string _image = null!;

    public async ValueTask InitializeAsync()
    {
        var builder = DistributedApplication.CreateBuilder();
        var app = builder.AddCoworkeeApp("demo", o => o.UseUptimeKuma());
        var kuma = app.UptimeKuma!.Resource;
        _args = await kuma.GetArgumentValuesAsync(DistributedApplicationOperation.Publish);
        _script = (await RedisToolsTests.Environment(kuma))["COWORKEE_KUMA_SETUP"]!;
        var image = kuma.Annotations.OfType<ContainerImageAnnotation>().Single();
        _image = $"{image.Registry}/{image.Image}:{image.Tag}";
        _data = new VolumeBuilder().WithName($"kuma-test-{_id}").Build();
        await _data.CreateAsync(Ct);
    }

    public async ValueTask DisposeAsync() => await _data.DisposeAsync();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // one start of the container with the variables the app host gives it; returns once the setup said it is done (or failed)
    private async Task<(IContainer Kuma, string Log)> StartAsync(string password, bool signInProxy, params (string Name, string Url)[] monitors)
    {
        var container = new ContainerBuilder(_image)
            .WithName($"kuma-test-{_id}-{Guid.NewGuid().ToString("N")[..4]}")
            .WithCommand([.. _args])
            .WithVolumeMount(_data, "/app/data")
            .WithEnvironment("UPTIME_KUMA_DB_TYPE", "sqlite")
            .WithEnvironment("COWORKEE_KUMA_SETUP", _script)
            .WithEnvironment("COWORKEE_KUMA_USER", "admin@demo.test")
            .WithEnvironment("COWORKEE_KUMA_PASSWORD", password)
            .WithEnvironment("COWORKEE_KUMA_STATUS_SLUG", "demo")
            .WithEnvironment("COWORKEE_KUMA_STATUS_TITLE", "Demo")
            .WithEnvironment("COWORKEE_KUMA_STATUS_DESCRIPTION", "The services of Demo")
            .WithEnvironment("COWORKEE_KUMA_PRIMARY_URL", "https://status.demo.test")
            .WithEnvironment(signInProxy ? new Dictionary<string, string> { ["COWORKEE_KUMA_DISABLE_AUTH"] = "true" } : [])
            .WithEnvironment(monitors.SelectMany((m, i) => new[] { ($"COWORKEE_KUMA_MONITOR_{i}_NAME", m.Name), ($"COWORKEE_KUMA_MONITOR_{i}_URL", m.Url) })
                .ToDictionary(v => v.Item1, v => v.Item2))
            .WithPortBinding(3001, true)
            .WithWaitStrategy(Wait.ForUnixContainer().UntilMessageIsLogged(@"\[coworkee\] (setup done|setup of Uptime Kuma failed)"))
            .Build();
        await container.StartAsync(Ct);
        var (stdout, stderr) = await container.GetLogsAsync(ct: Ct);
        return (container, stdout + stderr);
    }

    private static async Task<JsonNode> StatusPageAsync(IContainer kuma)
    {
        using var http = new HttpClient { BaseAddress = new($"http://{kuma.Hostname}:{kuma.GetMappedPublicPort(3001)}/") };
        return JsonNode.Parse(await http.GetStringAsync("api/status-page/demo", Ct))!;
    }

    private static string[] MonitorsOf(JsonNode page, string group) =>
        [.. page["publicGroupList"]!.AsArray().Single(g => g!["name"]!.GetValue<string>() == group)!["monitorList"]!.AsArray().Select(m => m!["name"]!.GetValue<string>())];

    [Fact]
    public async Task The_setup_creates_administrator_monitors_and_status_page_and_keeps_them_in_step_on_every_start()
    {
        const string up = "http://localhost:3001/api/entry-page";

        // the first start: everything is created, Kuma's own login goes off behind the sign-in proxy
        var (kuma, log) = await StartAsync("Secret123!", signInProxy: true, ("demo-api", up), ("demo-web", "http://localhost:1/health"));
        await using (kuma)
        {
            log.ShouldContain("[coworkee] administrator admin@demo.test created");
            log.ShouldContain("[coworkee] monitor demo-api (http://localhost:3001/api/entry-page) added");
            log.ShouldContain("[coworkee] status page /status/demo added");
            log.ShouldContain("\"disableAuth\":true");
            log.ShouldContain("\"primaryBaseURL\":\"https://status.demo.test\"");
            log.ShouldContain("[coworkee] setup done");
            var page = await StatusPageAsync(kuma);
            page["config"]!["title"]!.GetValue<string>().ShouldBe("Demo");
            page["config"]!["description"]!.GetValue<string>().ShouldBe("The services of Demo");
            MonitorsOf(page, CoworkeeApp.UptimeKumaStatusGroup).ShouldBe(["demo-api", "demo-web"]);

            // the page itself is Kuma's web app, served to everyone
            using var http = new HttpClient { BaseAddress = new($"http://{kuma.Hostname}:{kuma.GetMappedPublicPort(3001)}/") };
            (await http.GetAsync("status/demo", Ct)).IsSuccessStatusCode.ShouldBeTrue();
        }

        // the next start with a service gone and Kuma's own login back on: nothing created twice, the gone monitor removed
        (kuma, log) = await StartAsync("Secret123!", signInProxy: false, ("demo-api", up));
        await using (kuma)
        {
            log.ShouldNotContain("created");
            log.ShouldNotContain("monitor demo-api");
            log.ShouldContain("[coworkee] monitor demo-web removed");
            log.ShouldContain("\"disableAuth\":false");
            log.ShouldContain("[coworkee] setup done");
            MonitorsOf(await StatusPageAsync(kuma), CoworkeeApp.UptimeKumaStatusGroup).ShouldBe(["demo-api"]);
        }

        // the administrator's password of the deployment changed: the app's applies again
        (kuma, log) = await StartAsync("Changed456?", signInProxy: false, ("demo-api", up));
        await using (kuma)
        {
            log.ShouldContain("[coworkee] administrator reset to admin@demo.test");
            log.ShouldContain("[coworkee] setup done");
            log.ShouldNotContain("failed");
        }
    }
}
