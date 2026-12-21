using Aspire.Hosting;
using Aspire.Hosting.ApplicationModel;
using Coworkee.Contracts.Pdf;
using Microsoft.Extensions.DependencyInjection;

namespace Coworkee.Aspire.Tests;

/// <summary>UseStirlingPdf: Stirling-PDF without login, analytics and update check, behind a sign-in proxy for the users with PdfTools.Use, and the deployments.</summary>
public sealed class StirlingPdfTests
{
    private static async Task StartAsync(IDistributedApplicationBuilder builder)
    {
        foreach (var resource in builder.Resources.OfType<IResourceWithEndpoints>())
        {
            RedisToolsTests.Allocated(resource);
        }

        builder.Configuration["DcpPublisher:CliPath"] = "dcp";
        builder.Configuration["DcpPublisher:DashboardPath"] = "dashboard";
        var host = builder.Build();
        await builder.Eventing.PublishAsync(new BeforeStartEvent(host.Services, host.Services.GetRequiredService<DistributedApplicationModel>()), TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task Stirling_comes_only_when_asked_pinned_without_volume_login_analytics_and_update_check()
    {
        var builder = DistributedApplication.CreateBuilder();
        builder.AddCoworkeeApp("demo", o => o.UseStirlingPdf().WithoutStirlingPdf()).AddProjects();
        builder.Resources.ShouldNotContain(r => r.Name == CoworkeeTools.StirlingPdf);

        builder = DistributedApplication.CreateBuilder();
        var app = builder.AddCoworkeeApp("demo", o => o.UseStirlingPdf(s => s.WithEnvironment("MINE", "1"))).AddProjects();
        var stirling = app.StirlingPdf!.Resource;
        stirling.Name.ShouldBe(CoworkeeTools.StirlingPdf);
        var image = stirling.Annotations.OfType<ContainerImageAnnotation>().Single();
        (image.Image, image.Tag, image.Registry).ShouldBe((CoworkeeApp.StirlingPdfImage, CoworkeeApp.StirlingPdfTag, "docker.io"));
        image.Tag.ShouldNotContain("latest");
        stirling.Annotations.OfType<EndpointAnnotation>().Single().TargetPort.ShouldBe(8080);
        stirling.Annotations.OfType<ContainerMountAnnotation>().ShouldBeEmpty();
        var env = await RedisToolsTests.Environment(stirling);
        env["MINE"].ShouldBe("1");
        env["SECURITY_ENABLELOGIN"].ShouldBe("false");
        env["SYSTEM_ENABLEANALYTICS"].ShouldBe("false");
        env["SYSTEM_ENABLEPOSTHOG"].ShouldBe("false");
        env["SYSTEM_ENABLESCARF"].ShouldBe("false");
        env["SYSTEM_SHOWUPDATE"].ShouldBe("false");
        env["SYSTEM_ENABLEFEEDBACK"].ShouldBe("false");
        env["SYSTEM_SHOWSETTINGSWHENNOLOGIN"].ShouldBe("false");
        // users of every organisation reach it: no server-side loading of addresses, no shared automations, no ingestion
        env["SYSTEM_ENABLEURLTOPDF"].ShouldBe("false");
        env["ENDPOINTS_TOREMOVE"].ShouldBe("url-to-pdf");
        env["ENDPOINTS_GROUPSTOREMOVE"].ShouldBe("Automation");
        env["SYSTEM_HTML_URLSECURITY_LEVEL"].ShouldBe("MAX");
        env["SECURITY_VALIDATION_ALLOWAIA"].ShouldBe("false");
        env["DOCPARSE_ENABLED"].ShouldBe("false");
        // the proxy's session cookie of an administrator is 7 KB; Stirling's default header limit (8 KB for the request) answered 431
        env["SERVER_MAX_HTTP_REQUEST_HEADER_SIZE"].ShouldBe("64KB");
        CoworkeeTools.All.ShouldContain(CoworkeeTools.StirlingPdf);
        CoworkeeTools.Title("stirlingpdf-signin").ShouldBe("PDF tools");
    }

    [Fact]
    public async Task Stirling_writes_the_page_that_takes_a_pdf_of_the_app_before_its_own_start()
    {
        var builder = DistributedApplication.CreateBuilder();
        var stirling = builder.AddCoworkeeApp("demo", o => o.UseStirlingPdf()).AddProjects().StirlingPdf!.Resource;

        stirling.Entrypoint.ShouldBe("tini");
        var args = (await stirling.GetArgumentValuesAsync(DistributedApplicationOperation.Publish)).ToList();
        args[0].ShouldBe("--");
        args[^1].ShouldEndWith($"base64 -d > /customFiles/static/{CoworkeeApp.StirlingPdfOpenPage} && exec /scripts/init.sh");
        // Docker Compose reads $ as its own variable: the command takes the page with printenv
        args[^1].ShouldNotContain("$");
        var page = System.Text.Encoding.UTF8.GetString(Convert.FromBase64String((await RedisToolsTests.Environment(stirling))["COWORKEE_PDF_OPEN"]!));
        page.ShouldStartWith("<!DOCTYPE html>");
        page.ShouldContain("e.source !== opener");
        page.ShouldContain("landing-file-input");
    }

    [Fact]
    public async Task Users_with_the_permission_sign_in_through_its_proxy_and_the_services_learn_its_address()
    {
        var builder = DistributedApplication.CreateBuilder();
        var app = builder.AddCoworkeeApp("demo", o => o.UseStirlingPdf()).AddProjects();
        await StartAsync(builder);

        var proxy = app.StirlingPdfSignIn!.Resource;
        proxy.Name.ShouldBe("stirlingpdf-signin");
        var proxyEnv = await RedisToolsTests.Environment(proxy);
        // the shared stores Stirling lets everybody write answer 404 at the proxy
        proxyEnv["OAUTH2_PROXY_UPSTREAMS"].ShouldBe("{stirlingpdf.bindings.http.url}"
            + ",file:///nonexistent/#/api/v1/policies,file:///nonexistent/#/api/v1/policies/"
            + ",file:///nonexistent/#/api/v1/sources,file:///nonexistent/#/api/v1/sources/"
            + ",file:///nonexistent/#/api/v1/processing-folders,file:///nonexistent/#/api/v1/processing-folders/");
        proxyEnv["OAUTH2_PROXY_CLIENT_ID"].ShouldBe("demo-stirlingpdf");
        proxyEnv.ShouldNotContainKey("OAUTH2_PROXY_SKIP_AUTH_ROUTES");

        // not the administrators of the system organisation: every user with the permission
        var auth = await RedisToolsTests.Environment(app.AuthServer!.Resource);
        var client = auth.Single(e => e.Value == "demo-stirlingpdf").Key.Replace("__ClientId", "", StringComparison.Ordinal);
        auth[$"{client}__SystemAdministratorsOnly"].ShouldBe("false");
        auth[$"{client}__Permission"].ShouldBe(PdfToolsPermissions.Use);
        // the auth server and the api define the permission, the web app's navigation leads there: all of them know the proxy, not Stirling itself
        foreach (var service in new IResourceWithEnvironment[] { app.AuthServer!.Resource, app.Web!.Resource })
        {
            var env = await RedisToolsTests.Environment(service);
            env.Keys.ShouldContain("Coworkee__Services__stirlingpdf-signin__Url");
            env.Keys.ShouldNotContain("Coworkee__Services__stirlingpdf__Url");
        }

        // the other tools' proxies stay for the administrators
        builder = DistributedApplication.CreateBuilder();
        app = builder.AddCoworkeeApp("demo", o => o.UseStirlingPdf().UseUptimeKuma()).AddProjects();
        await StartAsync(builder);
        auth = await RedisToolsTests.Environment(app.AuthServer!.Resource);
        client = auth.Single(e => e.Value == "demo-uptimekuma").Key.Replace("__ClientId", "", StringComparison.Ordinal);
        auth[$"{client}__SystemAdministratorsOnly"].ShouldBe("true");
        auth.ShouldNotContainKey($"{client}__Permission");
    }

    [Fact]
    public async Task On_docker_compose_the_proxy_gets_its_loopback_port_and_stirling_stays_inside()
    {
        var output = Directory.CreateTempSubdirectory("coworkee-publish").FullName;
        var builder = DistributedApplication.CreateBuilder(["--operation", "publish", "--step", "publish", "--output-path", output, $"--{CoworkeeApp.DeployTargetSetting}=compose"]);
        var app = builder.AddCoworkeeApp("demo", o => o.UseStirlingPdf());
        app.AddMigrations<FakeProjects.Migrations>();
        app.AddAuthServer<FakeProjects.Auth>();
        app.AddApi<FakeProjects.Api>();
        app.AddWeb<FakeProjects.Web>();
        using (var host = builder.Build())
        {
            await host.RunAsync(TestContext.Current.CancellationToken).WaitAsync(TimeSpan.FromMinutes(2), TestContext.Current.CancellationToken);
        }

        var compose = await File.ReadAllTextAsync(Path.Combine(output, "docker-compose.yaml"), TestContext.Current.CancellationToken);
        compose.ShouldContain($"docker.io/{CoworkeeApp.StirlingPdfImage}:{CoworkeeApp.StirlingPdfTag}");
        compose.ShouldContain("127.0.0.1:8108:4180");
        compose.ShouldContain("SECURITY_ENABLELOGIN: \"false\"");
        compose.ShouldContain("Coworkee__Services__stirlingpdf-signin__Url");
    }

    [Fact]
    public async Task On_azure_stirling_gets_two_gigabytes_and_no_public_address()
    {
        var output = Directory.CreateTempSubdirectory("coworkee-publish").FullName;
        var builder = DistributedApplication.CreateBuilder(["--operation", "publish", "--step", "publish", "--output-path", output, $"--{CoworkeeApp.DeployTargetSetting}=azure"]);
        var app = builder.AddCoworkeeApp("demo", o => o.UseStirlingPdf());
        app.AddMigrations<FakeProjects.Migrations>();
        app.AddAuthServer<FakeProjects.Auth>();
        app.AddApi<FakeProjects.Api>();
        app.AddWeb<FakeProjects.Web>();
        using (var host = builder.Build())
        {
            await host.RunAsync(TestContext.Current.CancellationToken).WaitAsync(TimeSpan.FromMinutes(2), TestContext.Current.CancellationToken);
        }

        var stirling = await File.ReadAllTextAsync(Directory.EnumerateFiles(output, "stirlingpdf.bicep", SearchOption.AllDirectories).Single(), TestContext.Current.CancellationToken);
        stirling.ShouldContain("external: false");
        stirling.ShouldContain("memory: '2Gi'");
        stirling.ShouldNotContain("volumeMounts");
        var written = string.Join('\n', Directory.EnumerateFiles(output, "*", SearchOption.AllDirectories).Select(File.ReadAllText));
        written.ShouldContain("Coworkee__Services__stirlingpdf-signin__Url");
    }

    [Fact]
    public async Task Without_the_auth_server_a_deployment_leaves_stirling_out()
    {
        var output = Directory.CreateTempSubdirectory("coworkee-publish").FullName;
        var builder = DistributedApplication.CreateBuilder(["--operation", "publish", "--step", "publish", "--output-path", output, $"--{CoworkeeApp.DeployTargetSetting}=compose"]);
        var app = builder.AddCoworkeeApp("demo", o => o.UseStirlingPdf());
        app.AddMigrations<FakeProjects.Migrations>();
        using (var host = builder.Build())
        {
            await host.RunAsync(TestContext.Current.CancellationToken).WaitAsync(TimeSpan.FromMinutes(2), TestContext.Current.CancellationToken);
        }

        app.StirlingPdfSignIn.ShouldBeNull();
        (await File.ReadAllTextAsync(Path.Combine(output, "docker-compose.yaml"), TestContext.Current.CancellationToken)).ShouldNotContain("stirling");
    }

    [Fact]
    public void Stirling_can_be_left_out_of_a_deployment()
    {
        var builder = DistributedApplication.CreateBuilder(["--operation", "publish", "--step", "publish", "--output-path", Directory.CreateTempSubdirectory("coworkee-publish").FullName,
            $"--{CoworkeeApp.DeployTargetSetting}=compose", $"--{CoworkeeApp.DeployToolsSetting}:{CoworkeeTools.StirlingPdf}=false"]);
        var app = builder.AddCoworkeeApp("demo", o => o.UseStirlingPdf());

        app.StirlingPdf.ShouldBeNull();
    }
}
