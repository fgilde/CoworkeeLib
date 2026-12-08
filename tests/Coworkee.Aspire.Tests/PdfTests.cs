using Aspire.Hosting;
using Aspire.Hosting.ApplicationModel;

namespace Coworkee.Aspire.Tests;

/// <summary>The Pdf module: the Gotenberg container for the services that render PDFs, a Gotenberg of one's own, and what a deployment makes of it.</summary>
public sealed class PdfTests
{
    [Fact]
    public async Task The_services_with_the_pdf_module_get_the_address_of_the_gotenberg_container_and_the_migrations_do_not()
    {
        var builder = DistributedApplication.CreateBuilder();
        var app = builder.AddCoworkeeApp("demo");

        app.AddMigrations<PdfMigrations>();
        app.AddAuthServer<FakeProjects.Auth>();
        app.AddApi<PdfApi>();
        app.AddWeb<FakeProjects.Web>();

        var gotenberg = builder.Resources.OfType<GotenbergResource>().ShouldHaveSingleItem();
        gotenberg.Name.ShouldBe("gotenberg");
        gotenberg.Annotations.OfType<ContainerImageAnnotation>().Single().ShouldSatisfyAllConditions(
            image => image.Image.ShouldBe("gotenberg/gotenberg"), image => image.Tag.ShouldBe("8.40.0"), image => image.Registry.ShouldBe("docker.io"));
        var endpoint = gotenberg.Annotations.OfType<EndpointAnnotation>().Single();
        (endpoint.Name, endpoint.TargetPort, endpoint.UriScheme, endpoint.IsExternal).ShouldBe(("http", 3000, "http", false));
        // Chromium loads only the files of the request: a template cannot reach internal addresses
        (await Arguments(gotenberg)).ShouldBe(["gotenberg", "--chromium-deny-list=^(?!file:///tmp/).*"]);
        gotenberg.Annotations.OfType<HealthCheckAnnotation>().ShouldNotBeEmpty();

        (await Environment(app.Apis[0].Resource))["ConnectionStrings__gotenberg"].ShouldBe("{gotenberg.connectionString}");
        (await Environment(app.Migrations!.Resource)).Keys.ShouldNotContain("ConnectionStrings__gotenberg");
        (await Environment(app.AuthServer!.Resource)).Keys.ShouldNotContain("ConnectionStrings__gotenberg");
        (await Environment(app.Web!.Resource)).Keys.ShouldNotContain("ConnectionStrings__gotenberg");
        app.Apis[0].Resource.Annotations.OfType<WaitAnnotation>().ShouldNotContain(w => w.Resource == gotenberg);
        ((IResourceWithConnectionString)gotenberg).ConnectionStringExpression.ValueExpression.ShouldBe("{gotenberg.bindings.http.url}");
    }

    [Fact]
    public async Task Without_the_module_there_is_no_container_and_without_wiring_neither()
    {
        var builder = DistributedApplication.CreateBuilder();
        var app = builder.AddCoworkeeApp("demo");
        app.AddMigrations<FakeProjects.Migrations>();
        app.AddAuthServer<FakeProjects.Auth>();
        app.AddApi<FakeProjects.Api>();

        builder.Resources.OfType<GotenbergResource>().ShouldBeEmpty();
        (await Environment(app.Apis[0].Resource)).Keys.ShouldNotContain("ConnectionStrings__gotenberg");

        var switchedOff = DistributedApplication.CreateBuilder();
        var other = switchedOff.AddCoworkeeApp("demo", o => o.Without(Modules.CoworkeeModules.Pdf));
        other.AddAuthServer<FakeProjects.Auth>();
        other.AddApi<PdfApi>();
        switchedOff.Resources.OfType<GotenbergResource>().ShouldBeEmpty();
        (await Environment(other.Apis[0].Resource)).Keys.ShouldNotContain("ConnectionStrings__gotenberg");
    }

    [Fact]
    public async Task A_gotenberg_of_its_own_replaces_the_container_and_configure_reaches_the_container()
    {
        var builder = DistributedApplication.CreateBuilder();
        var own = builder.AddConnectionString("gotenberg");
        var app = builder.AddCoworkeeApp("demo", o => o.UseGotenberg(own));
        app.AddAuthServer<FakeProjects.Auth>();
        app.AddApi<PdfApi>();

        builder.Resources.OfType<GotenbergResource>().ShouldBeEmpty();
        (await Environment(app.Apis[0].Resource))["ConnectionStrings__gotenberg"].ShouldBe("{gotenberg.connectionString}");

        var configured = DistributedApplication.CreateBuilder();
        var second = configured.AddCoworkeeApp("demo", o => o.ConfigureGotenberg(g => g.WithEnvironment("API_TIMEOUT", "60s")));
        second.AddAuthServer<FakeProjects.Auth>();
        second.AddApi<PdfApi>();
        (await Environment(second.Gotenberg.Resource))["API_TIMEOUT"].ShouldBe("60s");
    }

    [Fact]
    public async Task On_azure_gotenberg_gets_two_gigabytes_and_ingress_inside_the_environment()
    {
        var output = Directory.CreateTempSubdirectory("coworkee-publish").FullName;
        var builder = DistributedApplication.CreateBuilder(["--operation", "publish", "--step", "publish", "--output-path", output, $"--{CoworkeeApp.DeployTargetSetting}=azure"]);
        var app = builder.AddCoworkeeApp("demo");
        app.AddMigrations<PdfMigrations>();
        app.AddAuthServer<FakeProjects.Auth>();
        app.AddApi<PdfApi>();
        app.AddWeb<FakeProjects.Web>();

        using (var host = builder.Build())
        {
            await host.RunAsync(TestContext.Current.CancellationToken);
        }

        var bicep = await File.ReadAllTextAsync(Directory.EnumerateFiles(output, "gotenberg*.bicep", SearchOption.AllDirectories).Single(), TestContext.Current.CancellationToken);
        bicep.ShouldContain("memory: '2Gi'");
        bicep.ShouldMatch(@"cpu: 1\s");
        bicep.ShouldMatch(@"ingress: \{\s*external: false\s*targetPort: 3000");
        bicep.ShouldContain("image: 'docker.io/gotenberg/gotenberg:8.40.0'");
        bicep.ShouldContain("'--chromium-deny-list=^(?!file:///tmp/).*'");
        var api = await File.ReadAllTextAsync(Directory.EnumerateFiles(output, "demo-api*.bicep", SearchOption.AllDirectories).Single(), TestContext.Current.CancellationToken);
        api.ShouldMatch(@"name: 'ConnectionStrings__gotenberg'\s*value: 'https://gotenberg.internal.");
    }

    private static async Task<Dictionary<string, string>> Environment(IResourceWithEnvironment resource) =>
        await resource.GetEnvironmentVariableValuesAsync(DistributedApplicationOperation.Publish);

    private static async Task<List<string>> Arguments(IResourceWithArgs resource) =>
        [.. (await resource.GetArgumentValuesAsync(DistributedApplicationOperation.Publish))];

    private sealed class PdfApi() : FakeProjects.FakeProject("Api", "Coworkee.Infrastructure", "Coworkee.Realtime", "Coworkee.Mailing", "Coworkee.Pdf");

    // the migrations project references the Infrastructure project, which brings the Pdf module along
    private sealed class PdfMigrations() : FakeProjects.FakeProject("Migrations", "Coworkee.Infrastructure", "Coworkee.Pdf");
}
