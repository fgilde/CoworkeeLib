using Aspire.Hosting;
using Aspire.Hosting.ApplicationModel;
using Coworkee.Contracts.Configuration;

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
    public async Task A_button_label_reaches_the_auth_server()
    {
        var builder = DistributedApplication.CreateBuilder(["--Parameters:google-client-id=id", "--Parameters:google-client-secret=secret"]);
        var app = builder.AddCoworkeeApp("demo", o => o.UseSignInProvider(Coworkee.Contracts.Configuration.ExternalProviderType.Google, "google", p => p.ButtonLabel = "Sign in with your company account"));
        app.AddMigrations<FakeProjects.Migrations>();
        var auth = app.AddAuthServer<FakeProjects.Auth>();
        var api = app.AddApi<FakeProjects.Api>();

        (await Environment(auth.Resource))[Google + "ButtonLabel"].ShouldBe("Sign in with your company account");
        (await Environment(api.Resource)).Keys.ShouldNotContain(k => k.EndsWith("ButtonLabel", StringComparison.Ordinal));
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
    public async Task A_provider_with_a_parameter_missing_stays_out_in_run_mode()
    {
        var builder = DistributedApplication.CreateBuilder(["--Parameters:google-client-id=id"]);
        var app = builder.AddCoworkeeApp("demo", o => o.UseGoogleSignIn());
        app.AddMigrations<FakeProjects.Migrations>();
        var auth = app.AddAuthServer<FakeProjects.Auth>();

        (await Environment(auth.Resource)).Keys.ShouldNotContain(k => k.Contains("__google__"));
        builder.Resources.OfType<ParameterResource>().ShouldNotContain(p => p.Name.StartsWith("google"));
    }

    [Fact]
    public void A_scheme_is_lower_case_and_replaces_its_provider_and_bad_ones_throw()
    {
        var options = new CoworkeeAppOptions().UseGoogleSignIn("Google").UseGoogleSignIn("google");
        options.SignInProviders.Select(p => p.Scheme).ShouldBe(["google"]);
        foreach (var bad in new[] { "my_google", "1google", "g", "password", "keycloak", "go ogle" })
        {
            Should.Throw<ArgumentException>(() => new CoworkeeAppOptions().UseGoogleSignIn(bad));
        }

        Should.Throw<ArgumentException>(() => new CoworkeeAppOptions().UseSignInProvider(ExternalProviderType.Keycloak));
        Should.Throw<ArgumentException>(() => new CoworkeeAppOptions().UseSignInProvider(ExternalProviderType.OpenIdConnect));
    }

    [Fact]
    public async Task Apple_Auth0_and_the_names_are_wired_at_the_auth_server_only_when_publishing()
    {
        var output = Directory.CreateTempSubdirectory("coworkee-publish");
        try
        {
            var builder = DistributedApplication.CreateBuilder(["--operation", "publish", "--step", "publish", "--output-path", output.FullName]);
            var app = builder.AddCoworkeeApp("demo", o => o.UseAppleSignIn().UseAuth0SignIn(domain: "x.auth0.com")
                .UseAuth0SignIn("auth0b").UseSignInProvider(ExternalProviderType.Discord, configure: p => (p.DisplayName, p.TrustEmail) = ("Disc", true)));
            app.AddMigrations<FakeProjects.Migrations>();
            var auth = app.AddAuthServer<FakeProjects.Auth>();
            var api = app.AddApi<FakeProjects.Api>();

            var settings = await Environment(auth.Resource);
            const string P = "Coworkee__Auth__External__Providers__";
            settings[P + "apple__TeamId"].ShouldBe("{apple-team-id.value}");
            settings[P + "apple__KeyId"].ShouldBe("{apple-key-id.value}");
            settings[P + "apple__PrivateKey"].ShouldBe("{apple-private-key.value}");
            settings.Keys.ShouldNotContain(P + "apple__ClientSecret");
            settings[P + "auth0__Domain"].ShouldBe("x.auth0.com");
            settings[P + "auth0b__Domain"].ShouldBe("{auth0b-domain.value}");
            settings[P + "discord__DisplayName"].ShouldBe("Disc");
            settings[P + "discord__TrustEmail"].ShouldBe("true");
            (await Environment(api.Resource)).Keys.ShouldNotContain(k => k.Contains("__External__Providers__") && !k.Contains("keycloak"));
        }
        finally
        {
            output.Delete(recursive: true);
        }
    }

    [Fact]
    public void Publishing_asks_for_the_parameters()
    {
        var output = Directory.CreateTempSubdirectory("coworkee-publish");
        try
        {
            var builder = DistributedApplication.CreateBuilder(["--operation", "publish", "--step", "publish", "--output-path", output.FullName]);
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
        finally
        {
            output.Delete(recursive: true);
        }
    }

    // an empty value leaves the provider off: a deployment of an app with many providers must not insist on (or prompt for) every one of them
    [Theory]
    [InlineData("compose")]
    [InlineData("k8s")]
    public async Task Publishing_declares_the_parameters_optional_for_every_target(string target)
    {
        var output = Directory.CreateTempSubdirectory("coworkee-publish");
        try
        {
            var builder = DistributedApplication.CreateBuilder(["--operation", "publish", "--step", "publish", "--output-path", output.FullName, $"--{CoworkeeApp.DeployTargetSetting}={target}"]);
            var app = builder.AddCoworkeeApp("demo", o => o.UseGoogleSignIn().UseAppleSignIn().UseEntraIdSignIn().UseAuth0SignIn());
            app.AddMigrations<FakeProjects.Migrations>();
            app.AddAuthServer<FakeProjects.Auth>();

            var providers = builder.Resources.OfType<ParameterResource>().Where(p => p.Name.Split('-')[0] is "google" or "apple" or "entraid" or "auth0").ToList();
            providers.Count.ShouldBe(12);
            providers.ShouldAllBe(p => !p.Required);
            providers.Where(p => p.Secret).Select(p => p.Name).Order().ShouldBe(["apple-private-key", "auth0-client-secret", "entraid-client-secret", "google-client-secret"]);

            // the publish runs through without a value for any of them (a required one would wait for input)
            using var host = builder.Build();
            await host.RunAsync(TestContext.Current.CancellationToken).WaitAsync(TimeSpan.FromMinutes(2), TestContext.Current.CancellationToken);
            Directory.EnumerateFiles(output.FullName, "*", SearchOption.AllDirectories).ShouldNotBeEmpty();
        }
        finally
        {
            output.Delete(recursive: true);
        }
    }

    // Azure Container Apps refuses a secret without a value: a provider is part of the deployment only with all its values
    [Fact]
    public void An_azure_deployment_takes_only_the_providers_with_all_their_values()
    {
        var output = Directory.CreateTempSubdirectory("coworkee-publish");
        try
        {
            var builder = DistributedApplication.CreateBuilder(["--operation", "publish", "--step", "publish", "--output-path", output.FullName, $"--{CoworkeeApp.DeployTargetSetting}=azure",
                "--Parameters:google-client-id=client-4711", "--Parameters:google-client-secret=not-a-real-secret-4711", "--Parameters:entraid-client-id=client-4711"]);
            var app = builder.AddCoworkeeApp("demo", o => o.UseGoogleSignIn().UseAppleSignIn().UseEntraIdSignIn());
            app.AddMigrations<FakeProjects.Migrations>();
            app.AddAuthServer<FakeProjects.Auth>();

            builder.Resources.OfType<ParameterResource>().Select(p => p.Name).Where(n => n.Split('-')[0] is "google" or "apple" or "entraid").Order()
                .ShouldBe(["google-client-id", "google-client-secret"]);
        }
        finally
        {
            output.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task Entra_id_takes_the_tenant_from_code_or_a_parameter()
    {
        var builder = DistributedApplication.CreateBuilder(["--Parameters:entraid-client-id=a", "--Parameters:entraid-client-secret=s", "--Parameters:other-client-id=b", "--Parameters:other-client-secret=s", "--Parameters:other-tenant-id=t"]);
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
