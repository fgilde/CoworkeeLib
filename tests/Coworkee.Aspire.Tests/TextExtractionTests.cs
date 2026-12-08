using System.Diagnostics;
using Aspire.Hosting;
using Aspire.Hosting.ApplicationModel;

namespace Coworkee.Aspire.Tests;

/// <summary>UseTextExtraction: the Apache Tika container, its address and the OCR languages for the services with Coworkee.Extraction, and what a deployment makes of it.</summary>
public sealed class TextExtractionTests
{
    [Fact]
    public async Task The_services_with_extraction_get_the_address_of_the_tika_container_and_the_ocr_languages()
    {
        var builder = DistributedApplication.CreateBuilder();
        var app = builder.AddCoworkeeApp("demo", o => o.UseTextExtraction("eng+deu+fra"));

        app.AddMigrations<ExtractingMigrations>();
        app.AddAuthServer<FakeProjects.Auth>();
        app.AddApi<ExtractingApi>();
        app.AddWeb<FakeProjects.Web>();

        var tika = builder.Resources.OfType<TikaResource>().ShouldHaveSingleItem();
        tika.Name.ShouldBe("tika");
        tika.Annotations.OfType<ContainerImageAnnotation>().Single().ShouldSatisfyAllConditions(
            image => image.Image.ShouldBe("apache/tika"), image => image.Tag.ShouldBe("3.4.0.0-full"));
        var endpoint = tika.Annotations.OfType<EndpointAnnotation>().Single();
        (endpoint.Name, endpoint.TargetPort, endpoint.UriScheme, endpoint.IsExternal).ShouldBe(("http", 9998, "http", false));
        tika.Annotations.OfType<ContainerMountAnnotation>().ShouldBeEmpty(); // it keeps nothing

        var api = await Environment(app.Apis[0].Resource);
        api["ConnectionStrings__tika"].ShouldBe("{tika.connectionString}");
        api["Coworkee__Extraction__OcrLanguages"].ShouldBe("eng+deu+fra");
        (await Environment(app.Migrations!.Resource)).Keys.ShouldNotContain("ConnectionStrings__tika");
        (await Environment(app.AuthServer!.Resource)).Keys.ShouldNotContain("ConnectionStrings__tika"); // no Coworkee.Extraction
        (await Environment(app.Web!.Resource)).Keys.ShouldNotContain("ConnectionStrings__tika");
        app.Apis[0].Resource.Annotations.OfType<WaitAnnotation>().ShouldNotContain(w => w.Resource == tika);
        ((IResourceWithConnectionString)tika).ConnectionStringExpression.ValueExpression.ShouldBe("{tika.bindings.http.url}");
    }

    [Fact]
    public async Task Without_it_there_is_no_container_and_with_a_server_of_its_own_that_one()
    {
        var builder = DistributedApplication.CreateBuilder();
        var app = builder.AddCoworkeeApp("demo");
        app.AddAuthServer<FakeProjects.Auth>();
        app.AddApi<ExtractingApi>();
        builder.Resources.OfType<TikaResource>().ShouldBeEmpty();
        (await Environment(app.Apis[0].Resource)).Keys.ShouldNotContain("ConnectionStrings__tika");

        var own = DistributedApplication.CreateBuilder();
        var tika = own.AddConnectionString("tika");
        var ownApp = own.AddCoworkeeApp("demo", o => o.UseTextExtraction(tika, "deu"));
        ownApp.AddAuthServer<FakeProjects.Auth>();
        ownApp.AddApi<ExtractingApi>();
        own.Resources.OfType<TikaResource>().ShouldBeEmpty();
        var api = await Environment(ownApp.Apis[0].Resource);
        api["ConnectionStrings__tika"].ShouldBe("{tika.connectionString}");
        api["Coworkee__Extraction__OcrLanguages"].ShouldBe("deu");
    }

    [Fact]
    public async Task On_azure_tika_gets_two_gigabytes_and_ingress_inside_the_environment_and_the_bicep_compiles()
    {
        var output = Directory.CreateTempSubdirectory("coworkee-publish").FullName;
        var builder = DistributedApplication.CreateBuilder(["--operation", "publish", "--step", "publish", "--output-path", output, $"--{CoworkeeApp.DeployTargetSetting}=azure"]);
        var app = builder.AddCoworkeeApp("demo", o => o.UseTextExtraction());
        app.AddMigrations<FakeProjects.Migrations>();
        app.AddAuthServer<FakeProjects.Auth>();
        app.AddApi<ExtractingApi>();
        app.AddWeb<FakeProjects.Web>();

        using (var host = builder.Build())
        {
            await host.RunAsync(TestContext.Current.CancellationToken);
        }

        var file = Directory.EnumerateFiles(output, "tika*.bicep", SearchOption.AllDirectories).Single();
        var bicep = await File.ReadAllTextAsync(file, TestContext.Current.CancellationToken);
        bicep.ShouldContain("memory: '2Gi'");
        bicep.ShouldMatch(@"cpu: 1\s");
        bicep.ShouldMatch(@"ingress: \{\s*external: false\s*targetPort: 9998");
        bicep.ShouldContain("image: 'docker.io/apache/tika:3.4.0.0-full'");
        var api = await File.ReadAllTextAsync(Directory.EnumerateFiles(output, "demo-api*.bicep", SearchOption.AllDirectories).Single(), TestContext.Current.CancellationToken);
        api.ShouldMatch(@"name: 'ConnectionStrings__tika'\s*value: 'https://tika\.internal\."); // the url Container Apps give the internal ingress

        // the generated Bicep compiles (the Bicep CLI, offline); skipped where it is not installed
        if (Bicep() is { } bicepCli)
        {
            foreach (var module in Directory.EnumerateFiles(output, "*.bicep", SearchOption.AllDirectories))
            {
                using var build = Process.Start(new ProcessStartInfo(bicepCli, ["build", module, "--stdout"]) { RedirectStandardOutput = true, RedirectStandardError = true })!;
                var compiled = build.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken);
                var errors = build.StandardError.ReadToEndAsync(TestContext.Current.CancellationToken);
                await build.WaitForExitAsync(TestContext.Current.CancellationToken);
                build.ExitCode.ShouldBe(0, $"{module}: {await errors}");
                (await compiled).ShouldStartWith("{");
            }
        }
    }

    // the Bicep CLI that az installs, or one on the path
    private static string? Bicep() =>
        new[] { Path.Combine(System.Environment.GetFolderPath(System.Environment.SpecialFolder.UserProfile), ".azure", "bin") }
            .Concat((System.Environment.GetEnvironmentVariable("PATH") ?? string.Empty).Split(Path.PathSeparator))
            .SelectMany(dir => new[] { Path.Combine(dir, "bicep.exe"), Path.Combine(dir, "bicep") })
            .FirstOrDefault(File.Exists);

    private static async Task<Dictionary<string, string>> Environment(IResourceWithEnvironment resource) =>
        await resource.GetEnvironmentVariableValuesAsync(DistributedApplicationOperation.Publish);

    private sealed class ExtractingApi() : FakeProjects.FakeProject("Api", "Coworkee.Infrastructure", "Coworkee.Storage", "Coworkee.Extraction");

    // the migrations reference every module (the database module depends on them) but never extract
    private sealed class ExtractingMigrations() : FakeProjects.FakeProject("Migrations", "Coworkee.Infrastructure", "Coworkee.Extraction");
}
