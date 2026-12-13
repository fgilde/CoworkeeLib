using Aspire.Hosting;
using Aspire.Hosting.ApplicationModel;

namespace Coworkee.Aspire.Tests;

/// <summary>UseGoogleSignIn and the other sign-in providers: their credentials are parameters of the auth server, never of the api.</summary>
public sealed class SignInProviderTests
{
    private const string Google = "Coworkee__Auth__External__Providers__google__";

    [Fact]
    public async Task A_provider_with_its_parameters_reaches_the_auth_server_as_parameters()
    {
        var builder = DistributedApplication.CreateBuilder(["--Parameters:google-client-id=id", "--Parameters:google-client-secret=secret"]);
        var app = builder.AddCoworkeeApp("demo", o => o.UseGoogleSignIn());
        app.AddMigrations<FakeProjects.Migrations>();
        var auth = app.AddAuthServer<FakeProjects.Auth>();
        var api = app.AddApi<FakeProjects.Api>();

        var settings = await Environment(auth.Resource);
        settings[Google + "Type"].ShouldBe("Google");
        settings[Google + "ClientSecret"].ShouldBe("{google-client-secret.value}");
        builder.Resources.OfType<ParameterResource>().Single(p => p.Name == "google-client-secret").Secret.ShouldBeTrue();
        builder.Resources.OfType<ParameterResource>().Single(p => p.Name == "google-client-id").Secret.ShouldBeFalse();
        (await Environment(api.Resource)).Keys.ShouldNotContain(k => k.Contains("__google__"));
    }

    [Fact]
    public async Task Without_its_parameters_the_provider_stays_out_in_run_mode()
    {
        var builder = DistributedApplication.CreateBuilder();
        var app = builder.AddCoworkeeApp("demo", o => o.UseGoogleSignIn());
        app.AddMigrations<FakeProjects.Migrations>();
        var auth = app.AddAuthServer<FakeProjects.Auth>();

        (await Environment(auth.Resource)).Keys.ShouldNotContain(k => k.Contains("__google__"));
        builder.Resources.OfType<ParameterResource>().ShouldNotContain(p => p.Name.StartsWith("google"));
    }

    [Fact]
    public void Publishing_asks_for_the_parameters()
    {
        var builder = DistributedApplication.CreateBuilder(["--operation", "publish", "--step", "publish", "--output-path", Directory.CreateTempSubdirectory("coworkee-publish").FullName]);
        var app = builder.AddCoworkeeApp("demo", o => o.UseGoogleSignIn().UseAppleSignIn());
        app.AddMigrations<FakeProjects.Migrations>();
        app.AddAuthServer<FakeProjects.Auth>();

        var names = builder.Resources.OfType<ParameterResource>().Select(p => p.Name).ToList();
        names.ShouldContain("google-client-id");
        names.ShouldContain("google-client-secret");
        names.ShouldContain("apple-team-id");
        names.ShouldContain("apple-key-id");
        builder.Resources.OfType<ParameterResource>().Single(p => p.Name == "apple-private-key").Secret.ShouldBeTrue();
    }

    [Fact]
    public async Task Entra_id_takes_the_tenant_from_code_or_a_parameter()
    {
        var builder = DistributedApplication.CreateBuilder(["--Parameters:entraid-client-id=a", "--Parameters:other-client-id=b", "--Parameters:other-tenant-id=t"]);
        var app = builder.AddCoworkeeApp("demo", o => o.UseEntraIdSignIn(tenantId: "contoso.com").UseEntraIdSignIn("other"));
        app.AddMigrations<FakeProjects.Migrations>();
        var auth = app.AddAuthServer<FakeProjects.Auth>();

        var settings = await Environment(auth.Resource);
        settings["Coworkee__Auth__External__Providers__entraid__TenantId"].ShouldBe("contoso.com");
        settings["Coworkee__Auth__External__Providers__other__TenantId"].ShouldBe("{other-tenant-id.value}");
        settings["Coworkee__Auth__External__Providers__other__Type"].ShouldBe("EntraId");
    }

    [Fact]
    public async Task Keycloak_is_typed()
    {
        var builder = DistributedApplication.CreateBuilder();
        var app = builder.AddCoworkeeApp("demo", o => o.UseKeycloak());
        app.AddMigrations<FakeProjects.Migrations>();
        var auth = app.AddAuthServer<FakeProjects.Auth>();

        (await Environment(auth.Resource))["Coworkee__Auth__External__Providers__keycloak__Type"].ShouldBe("Keycloak");
    }

    private static async Task<Dictionary<string, string>> Environment(IResourceWithEnvironment resource) =>
        await resource.GetEnvironmentVariableValuesAsync(DistributedApplicationOperation.Publish);
}
