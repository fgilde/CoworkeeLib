using Aspire.Hosting;
using Aspire.Hosting.ApplicationModel;
using Nextended.Aspire.Hosting.Grafana;
using static Coworkee.Aspire.Tests.RedisToolsTests;

namespace Coworkee.Aspire.Tests;

/// <summary>The web interface of Grafana's Prometheus as a tool behind the sign-in proxy of the auth server.</summary>
public sealed class PrometheusTests
{
    [Fact]
    public async Task Prometheus_signs_in_at_the_auth_server_through_its_proxy()
    {
        var builder = DistributedApplication.CreateBuilder();
        var app = builder.AddCoworkeeApp("demo", o => o.UseGrafana()).AddProjects();
        Allocated(app.AuthServer!.Resource);

        var prometheus = builder.Resources.OfType<PrometheusResource>().Single();
        prometheus.Annotations.OfType<EndpointAnnotation>().ShouldAllBe(e => !e.IsExternal);
        var proxy = builder.Resources.OfType<ContainerResource>().Single(r => r.Name == "prometheus-signin");
        var env = await Environment(Allocated(proxy));
        env["OAUTH2_PROXY_CLIENT_ID"].ShouldBe("demo-prometheus");
        env["OAUTH2_PROXY_UPSTREAMS"].ShouldBe("{prometheus.bindings.http.url}");

        var auth = await Environment(app.AuthServer.Resource);
        var client = auth.Single(e => e.Value == "demo-prometheus").Key.Replace("__ClientId", "", StringComparison.Ordinal);
        auth[$"{client}__SystemAdministratorsOnly"].ShouldBe("true");

        var services = await Callbacks(builder, app.Apis[0].Resource);
        services.Keys.ShouldContain("Coworkee__Services__prometheus-signin__Url");
        services.Keys.ShouldNotContain("Coworkee__Services__prometheus__Url");
        // Grafana itself signs in natively and stays listed by its own name
        services.Keys.ShouldContain("Coworkee__Services__grafana__Url");
        // the collector by its OTLP over HTTP endpoint: a plain GET to its gRPC endpoint fails, the services page showed it unreachable
        ((EndpointReference)services["Coworkee__Services__otel-collector__Url"]).EndpointName.ShouldBe("otlp-http");
    }

    [Fact]
    public void Without_grafana_there_is_no_prometheus()
    {
        var builder = DistributedApplication.CreateBuilder();

        builder.AddCoworkeeApp("demo").AddProjects();

        builder.Resources.Select(r => r.Name).ShouldNotContain("prometheus-signin");
    }

    [Fact]
    public void A_deployment_may_leave_the_prometheus_tool_out_and_keeps_prometheus_for_grafana()
    {
        var builder = DistributedApplication.CreateBuilder(["--operation", "publish", $"--{CoworkeeApp.DeployToolsSetting}:prometheus=false"]);

        builder.AddCoworkeeApp("demo", o => o.UseGrafana()).AddProjects();

        builder.Resources.OfType<PrometheusResource>().ShouldHaveSingleItem();
        builder.Resources.Select(r => r.Name).ShouldNotContain("prometheus-signin");
    }
}
