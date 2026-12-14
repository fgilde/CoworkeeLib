using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using Coworkee.AuthServer.External;
using Coworkee.Contracts.Configuration;
using Coworkee.Contracts.Identity;
using Coworkee.Core.Results;
using Coworkee.Core.Security;
using Coworkee.Identity.Domain;
using Coworkee.Infrastructure.Persistence;
using Coworkee.Settings;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.DependencyInjection;

namespace Coworkee.AuthServer.Tests;

public sealed partial class SignInProviderAdminTests(AuthApp app) : IAsyncLifetime
{
    private SetupResultDto _setup = null!;

    public async ValueTask InitializeAsync() => _setup = await app.SetupAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_new_provider_is_registered_at_once_and_its_secret_never_comes_back()
    {
        var created = (await SendAsync(new CreateSignInProvider(Google() with { ClientSecret = "g-secret" }))).Value;

        created.HasSecret.ShouldBeTrue();
        created.Source.ShouldBe(SignInProviderSource.Ui);
        created.CallbackUrl.ShouldBe("http://localhost/signin-google");
        var stored = await app.InDbAsync(db => db.Set<SignInProvider>().AsNoTracking().SingleAsync(p => p.Scheme == "google", Ct));
        stored.ClientSecret.ShouldNotBeNull().ShouldNotBe("g-secret");
        app.App.Services.GetRequiredService<SettingProtector>().Unprotect(stored.ClientSecret).ShouldBe("g-secret");
        var listed = JsonSerializer.Serialize((await SendAsync(new GetSignInProviders())).Value);
        listed.ShouldContain("\"google\"");
        listed.ShouldNotContain("g-secret");
        listed.ShouldNotContain(stored.ClientSecret);
        var audit = await app.InDbAsync(db => db.Set<Coworkee.Infrastructure.Auditing.AuditEntry>().AsNoTracking()
            .Where(e => e.EntityType.Contains(nameof(SignInProvider))).ToListAsync(Ct));
        audit.ShouldNotBeEmpty();
        JsonSerializer.Serialize(audit).ShouldNotContain("g-secret");
        JsonSerializer.Serialize(audit).ShouldNotContain(stored.ClientSecret);

        using var browser = app.Browser();
        var page = await browser.GetStringAsync("/Account/Login", Ct);
        page.ShouldContain("data-provider=\"google\"");
        using var challenge = await PostExternalAsync(browser, page, "google");
        challenge.StatusCode.ShouldBe(HttpStatusCode.Redirect);
        challenge.Headers.Location!.Host.ShouldBe("accounts.google.com");
        app.Warnings.Messages.ShouldNotContain(m => m.Contains("g-secret"));
    }

    [Fact]
    public async Task An_empty_secret_keeps_the_stored_one_and_another_type_needs_a_new_one()
    {
        var id = (await SendAsync(new CreateSignInProvider(Google() with { ClientSecret = "g-secret" }))).Value.Id;

        var renamed = await SendAsync(new UpdateSignInProvider(id, Google() with { DisplayName = "Google Workspace", ClientSecret = "" }));

        renamed.Value.DisplayName.ShouldBe("Google Workspace");
        renamed.Value.HasSecret.ShouldBeTrue();
        (await SecretAsync("google")).ShouldBe("g-secret");
        (await SendAsync(new UpdateSignInProvider(id, Google() with { Type = ExternalProviderType.Microsoft, ClientSecret = null }))).Error!.Kind.ShouldBe(ErrorKind.Validation);
        (await SecretAsync("google")).ShouldBe("g-secret");
        (await SendAsync(new UpdateSignInProvider(id, Google() with { Type = ExternalProviderType.Microsoft, ClientSecret = "m-secret" }))).Value.Type
            .ShouldBe(ExternalProviderType.Microsoft);
        (await SecretAsync("google")).ShouldBe("m-secret");
    }

    [Fact]
    public async Task A_new_secret_rebuilds_the_options_of_the_scheme()
    {
        var id = (await SendAsync(new CreateSignInProvider(Google() with { ClientSecret = "g-secret" }))).Value.Id;
        var options = app.App.Services.GetRequiredService<Microsoft.Extensions.Options.IOptionsMonitor<OpenIdConnectOptions>>();
        (await app.Browser().GetAsync("/Account/Login", Ct)).EnsureSuccessStatusCode();
        options.Get("google").ClientSecret.ShouldBe("g-secret");

        (await SendAsync(new UpdateSignInProvider(id, Google() with { ClientSecret = "g2-secret" }))).IsSuccess.ShouldBeTrue();
        (await app.Browser().GetAsync("/Account/Login", Ct)).EnsureSuccessStatusCode();

        options.Get("google").ClientSecret.ShouldBe("g2-secret");
    }

    [Fact]
    public async Task A_stored_secret_is_never_sent_to_another_address_or_client()
    {
        var company = Request("company", ExternalProviderType.Keycloak) with { Authority = "https://id.acme.test/realms/demo", ClientId = "demo", ClientSecret = "k-secret" };
        var keycloak = (await SendAsync(new CreateSignInProvider(company))).Value.Id;
        var google = (await SendAsync(new CreateSignInProvider(Google() with { ClientSecret = "g-secret" }))).Value.Id;

        var moved = await SendAsync(new UpdateSignInProvider(keycloak, company with { Authority = "https://evil.test/realms/demo", ClientSecret = null }));
        var otherClient = await SendAsync(new UpdateSignInProvider(google, Google() with { ClientId = "other-id", ClientSecret = "" }));

        moved.Error!.Kind.ShouldBe(ErrorKind.Validation);
        moved.Error.Message.ShouldContain("again");
        otherClient.Error!.Kind.ShouldBe(ErrorKind.Validation);
        (await SecretAsync("company")).ShouldBe("k-secret");
        (await SecretAsync("google")).ShouldBe("g-secret");
        (await SendAsync(new UpdateSignInProvider(keycloak, company with { Authority = "https://id2.acme.test/realms/demo", ClientSecret = "k2-secret" }))).IsSuccess.ShouldBeTrue();
        (await SecretAsync("company")).ShouldBe("k2-secret");
        (await SendAsync(new UpdateSignInProvider(google, Google() with { ClientId = "other-id", ClientSecret = "g2-secret" }))).IsSuccess.ShouldBeTrue();
        (await SecretAsync("google")).ShouldBe("g2-secret");
        (await SendAsync(new UpdateSignInProvider(google, Google() with { ClientId = "other-id", DisplayName = "Google Workspace", ClientSecret = null }))).IsSuccess.ShouldBeTrue();
        (await SecretAsync("google")).ShouldBe("g2-secret");
    }

    [Fact]
    public async Task Code_providers_are_listed_read_only_with_their_label_and_order_overridable()
    {
        var providers = (await SendAsync(new GetSignInProviders())).Value.Providers;
        var keycloak = providers.Single(p => p.Scheme == "keycloak");
        var trusted = providers.Single(p => p.Scheme == "trusted");

        keycloak.Source.ShouldBe(SignInProviderSource.Code);
        trusted.Source.ShouldBe(SignInProviderSource.Code);
        keycloak.HasSecret.ShouldBeFalse();
        keycloak.DisplayName.ShouldBe("Keycloak");
        keycloak.Authority.ShouldBe("http://keycloak.test/realms/demo");
        (await SendAsync(new UpdateSignInProvider(keycloak.Id, Request("keycloak", ExternalProviderType.Keycloak) with { Authority = "https://id.test/realms/demo", ClientId = "x" })))
            .Error!.Code.ShouldBe("sign_in.provider_from_code");

        var labelled = await SendAsync(new SetSignInProviderLabel(keycloak.Id, "Company login"));

        labelled.Value.ButtonLabel.ShouldBe("Company login");
        (await app.Browser().GetStringAsync("/Account/Login", Ct)).ShouldContain("data-provider=\"keycloak\">Company login</button>");
        (await SendAsync(new DeleteSignInProvider(keycloak.Id))).Error!.Code.ShouldBe("sign_in.provider_from_code");
        (await SendAsync(new SetSignInProviderLabel(keycloak.Id, null))).IsSuccess.ShouldBeTrue();
        (await app.Browser().GetStringAsync("/Account/Login", Ct)).ShouldContain("data-provider=\"keycloak\">Sign in with Keycloak</button>");
    }

    [Fact]
    public async Task Reordering_changes_the_order_of_the_buttons()
    {
        var google = (await SendAsync(new CreateSignInProvider(Google() with { ClientSecret = "g-secret" }))).Value;
        var providers = (await SendAsync(new GetSignInProviders())).Value.Providers;
        var keycloak = providers.Single(p => p.Scheme == "keycloak").Id;
        var trusted = providers.Single(p => p.Scheme == "trusted").Id;
        Position(await app.Browser().GetStringAsync("/Account/Login", Ct), "google").ShouldBeGreaterThan(Position(await app.Browser().GetStringAsync("/Account/Login", Ct), "keycloak"));

        (await SendAsync(new ReorderSignInProviders([google.Id, trusted, keycloak]))).IsSuccess.ShouldBeTrue();

        (await SendAsync(new GetSignInProviders())).Value.Providers.Select(p => (p.Scheme, p.Order)).ShouldBe([("google", 0), ("trusted", 1), ("keycloak", 2)]);
        var page = await app.Browser().GetStringAsync("/Account/Login", Ct);
        Position(page, "google").ShouldBeLessThan(Position(page, "trusted"));
        Position(page, "trusted").ShouldBeLessThan(Position(page, "keycloak"));
    }

    [Fact]
    public async Task Code_providers_without_an_order_are_listed_as_the_sign_in_page_shows_them()
    {
        var providers = app.App.Services.GetRequiredService<Microsoft.Extensions.Options.IOptionsMonitor<AuthServerOptions>>().CurrentValue.External.Providers;
        var configured = providers.ToList();
        // configured before the others, written to the table after them
        providers.Clear();
        providers["zeta"] = new() { DisplayName = "Zeta", Authority = "http://zeta.test/realms/demo", ClientId = "id", RequireHttpsMetadata = false };
        configured.ForEach(p => providers[p.Key] = p.Value);
        try
        {
            await SyncAsync();

            var page = await app.Browser().GetStringAsync("/Account/Login", Ct);
            var listed = (await SendAsync(new GetSignInProviders())).Value.Providers.Select(p => p.Scheme).ToList();

            listed.ShouldBe(["zeta", "keycloak", "trusted"]);
            listed.OrderBy(s => Position(page, s)).ShouldBe(listed);
        }
        finally
        {
            providers.Clear();
            configured.ForEach(p => providers[p.Key] = p.Value);
            await SyncAsync();
        }
    }

    [Fact]
    public async Task Schemes_are_lower_case_unique_never_password_and_never_renamed()
    {
        (await SendAsync(new CreateSignInProvider(Google("password")))).Error!.Kind.ShouldBe(ErrorKind.Validation);
        (await SendAsync(new CreateSignInProvider(Google("Google2!")))).Error!.Kind.ShouldBe(ErrorKind.Validation);
        (await SendAsync(new CreateSignInProvider(Google("KEYCLOAK")))).Error!.Code.ShouldBe("sign_in.provider_exists");
        var google = (await SendAsync(new CreateSignInProvider(Google("Google")))).Value;
        google.Scheme.ShouldBe("google");
        (await SendAsync(new CreateSignInProvider(Google()))).Error!.Code.ShouldBe("sign_in.provider_exists");

        (await SendAsync(new UpdateSignInProvider(google.Id, Google("google2")))).Error!.Kind.ShouldBe(ErrorKind.Validation);

        (await SendAsync(new GetSignInProviders())).Value.Providers.ShouldContain(p => p.Scheme == "google");
        (await SendAsync(new GetSignInProviders())).Value.Providers.ShouldNotContain(p => p.Scheme == "google2");
    }

    [Fact]
    public async Task Other_tenants_and_users_without_the_permission_are_refused()
    {
        var (tenantAdmin, tenant) = await CreateTenantAdminAsync();
        (await OidcFlow.SendAsync(app, tenantAdmin, tenant, new GetSignInProviders())).Error!.Code.ShouldBe(Clients.HostAccess.Forbidden.Code);
        (await OidcFlow.SendAsync(app, tenantAdmin, tenant, new CreateSignInProvider(Google()))).Error!.Code.ShouldBe(Clients.HostAccess.Forbidden.Code);
        var bob = (await SendAsync(new Coworkee.Identity.Users.CreateUser(new CreateUserRequest("bob@acme.test", "Passw0rd!x", null, null)))).Value.Id;
        (await OidcFlow.SendAsync(app, bob, _setup.TenantId, new SetSignInProviderLabel(Guid.NewGuid(), "x"))).Error!.Kind.ShouldBe(ErrorKind.Forbidden);
        (await SendAsync(new GetSignInProviders())).IsSuccess.ShouldBeTrue();

        using var anonymous = app.Browser();
        (await anonymous.GetAsync("/api/v1/identity/sign-in-providers", Ct)).StatusCode.ShouldNotBe(HttpStatusCode.OK);
        var browser = new OidcFlow(app);
        await browser.LoginAsync("bob@acme.test", "Passw0rd!x");
        using var refused = await browser.Browser.GetAsync("/api/v1/identity/sign-in-providers", Ct);
        refused.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await refused.Content.ReadAsStringAsync(Ct)).ShouldContain("Settings.Manage");
    }

    [Fact]
    public void An_oauth_type_without_its_package_is_refused()
    {
        var oidc = new[] { ExternalProviderType.OpenIdConnect, ExternalProviderType.Keycloak, ExternalProviderType.Google }
            .Select(type => new ExternalSchemeHandler(type, typeof(OpenIdConnectHandler), typeof(OpenIdConnectOptions))).ToList();
        var validator = new SignInProviderRequestValidator(oidc);

        var result = validator.Validate(Request("github", ExternalProviderType.GitHub) with { ClientId = "id", ClientSecret = "secret" });

        result.IsValid.ShouldBeFalse();
        result.Errors.ShouldContain(e => e.ErrorMessage.Contains("Coworkee.Auth.OAuth"));
        validator.Validate(Google()).IsValid.ShouldBeTrue();
    }

    // the client translates a message like its own texts (ProblemTextHandler): each one is a fixed text with a German entry
    [Fact]
    public void Every_message_of_the_provider_rules_is_a_fixed_text_with_a_German_translation()
    {
        var all = Enum.GetValues<ExternalProviderType>().Select(type => new ExternalSchemeHandler(type, typeof(OpenIdConnectHandler), typeof(OpenIdConnectOptions))).ToList();
        var creating = new SignInProviderRequestValidator(all) { SecretsRequired = true };
        var tooLong = new string('a', 10_001);
        var messages = new List<string>();
        foreach (var type in Enum.GetValues<ExternalProviderType>())
        {
            messages.AddRange(creating.Validate(Request("Bad!", type)).Errors.Select(e => e.ErrorMessage));
            messages.AddRange(creating.Validate(new SignInProviderRequest(tooLong, type, tooLong, tooLong, tooLong, tooLong, tooLong, tooLong, tooLong, tooLong, tooLong, tooLong,
                tooLong, [tooLong, "two words", ""], false)).Errors.Select(e => e.ErrorMessage));
            messages.AddRange(creating.Validate(new SignInProviderRequest("a\nb", type, "a\nb", null, "http://icon.test/a.png", "ftp://id.test", "a\nb", null, null, "not a host!",
                null, null, null, null, false)).Errors.Select(e => e.ErrorMessage));
        }

        messages.AddRange(creating.Validate(Request("bad", (ExternalProviderType)99)).Errors.Select(e => e.ErrorMessage));
        messages.AddRange(new SignInProviderRequestValidator([]).Validate(Google()).Errors.Select(e => e.ErrorMessage));
        messages.AddRange(new CreateSignInProviderValidator(all).Validate(new CreateSignInProvider(null!)).Errors.Select(e => e.ErrorMessage));
        messages.AddRange(new SetSignInProviderLabelValidator().Validate(new SetSignInProviderLabel(Guid.Empty, "a\n" + tooLong)).Errors.Select(e => e.ErrorMessage));
        messages.AddRange(new ReorderSignInProvidersValidator().Validate(new ReorderSignInProviders([Guid.Empty, Guid.Empty])).Errors.Select(e => e.ErrorMessage));
        messages.AddRange(SignInProviderRequestValidator.EnterAgain.Values);

        var german = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(GermanTexts()))!;
        var distinct = messages.Distinct(StringComparer.Ordinal).ToList();
        distinct.ShouldContain("Enter the directory (tenant) ID.");
        distinct.ShouldContain("Enter the private key.");
        distinct.Count.ShouldBeGreaterThan(20);
        distinct.Where(m => !german.ContainsKey(m)).ShouldBeEmpty("add the message to Coworkee.Localization's de.json");
    }

    private static string GermanTexts()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(root.FullName, "Coworkee.slnx")))
        {
            root = root.Parent!;
        }

        return Path.Combine(root.FullName, "src", "Coworkee.Localization", "Localization", "de.json");
    }

    [Fact]
    public async Task A_change_on_another_host_reaches_the_sign_in_page_after_the_cache_drops()
    {
        (await app.Browser().GetStringAsync("/Account/Login", Ct)).ShouldNotContain("data-provider=\"partner\"");
        await using (var scope = app.App.Services.CreateAsyncScope())
        {
            // like another host: a context without this host's interceptors, so nothing drops this host's cache
            var options = new DbContextOptionsBuilder<AuthTestDbContext>();
            options.UseCoworkeeDatabase(app.Provider, app.ConnectionString);
            await using var other = new AuthTestDbContext(options.Options, new ImpersonatedUser(null, null), scope.ServiceProvider.GetServices<IModelContributor>());
            other.Add(new SignInProvider
            {
                Scheme = "partner", Source = SignInProviderSource.Ui, Type = ExternalProviderType.OpenIdConnect, DisplayName = "Partner",
                Authority = "https://partner.test", ClientId = "id", CreatedAt = DateTimeOffset.UtcNow,
            });
            await other.SaveChangesAsync(Ct);
        }

        (await app.Browser().GetStringAsync("/Account/Login", Ct)).ShouldNotContain("data-provider=\"partner\"");
        await app.App.Services.GetRequiredService<HybridCache>().RemoveByTagAsync(ExternalSchemes.CacheTag, Ct);

        (await app.Browser().GetStringAsync("/Account/Login", Ct)).ShouldContain("data-provider=\"partner\"");
    }

    [Fact]
    public async Task Saving_a_selection_without_a_working_method_is_refused()
    {
        var unknown = await SendAsync(new SetManagedSettings(Coworkee.Contracts.Settings.SettingScope.Global, new Dictionary<string, string?> { [AuthSettings.SignInMethods] = "nope" }));
        var none = await SendAsync(new SetManagedSettings(Coworkee.Contracts.Settings.SettingScope.Global, new Dictionary<string, string?> { [AuthSettings.SignInMethods] = "," }));

        unknown.Error!.Kind.ShouldBe(ErrorKind.Validation);
        unknown.Error.Details!.Keys.ShouldBe([AuthSettings.SignInMethods]);
        unknown.Error.Message.ShouldBe("There is no sign-in method nope.");
        none.Error!.Message.ShouldBe("Keep at least one way to sign in.");
        (await app.InDbAsync(db => db.Set<SettingValue>().AnyAsync(v => v.Name == AuthSettings.SignInMethods, Ct))).ShouldBeFalse();
        (await SendAsync(new SetManagedSettings(Coworkee.Contracts.Settings.SettingScope.Global, new Dictionary<string, string?> { [AuthSettings.SignInMethods] = "" }))).IsSuccess.ShouldBeTrue();
        (await SendAsync(new SetManagedSettings(Coworkee.Contracts.Settings.SettingScope.Global, new Dictionary<string, string?> { [AuthSettings.SignInMethods] = "trusted" }))).IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public async Task Deleting_the_last_offered_provider_is_refused()
    {
        var google = (await SendAsync(new CreateSignInProvider(Google() with { ClientSecret = "g-secret" }))).Value.Id;
        (await SendAsync(new SetManagedSettings(Coworkee.Contracts.Settings.SettingScope.Global, new Dictionary<string, string?> { [AuthSettings.SignInMethods] = "google" }))).IsSuccess.ShouldBeTrue();

        var refused = await SendAsync(new DeleteSignInProvider(google));

        refused.Error!.Code.ShouldBe("sign_in.last_method");
        refused.Error.Message.ShouldBe("Keep at least one way to sign in.");
        (await SendAsync(new GetSignInProviders())).Value.Providers.ShouldContain(p => p.Scheme == "google");
        (await SendAsync(new SetManagedSettings(Coworkee.Contracts.Settings.SettingScope.Global, new Dictionary<string, string?> { [AuthSettings.SignInMethods] = "password,google" }))).IsSuccess.ShouldBeTrue();
        (await SendAsync(new DeleteSignInProvider(google))).IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public async Task The_admin_list_reports_the_methods_and_the_forced_password()
    {
        (await MethodsAsync()).ShouldBe("True [keycloak,trusted] False ");
        await app.SetSettingAsync(AuthSettings.LoginMode, "External");
        (await MethodsAsync()).ShouldBe("False [keycloak,trusted] False ");

        await app.SetSettingAsync(AuthSettings.SignInMethods, "gone");

        (await MethodsAsync()).ShouldBe("True [] True ");
    }

    private static SignInProviderRequest Request(string scheme, ExternalProviderType type) =>
        new(scheme, type, null, null, null, null, null, null, null, null, null, null, null, null, false);

    private static SignInProviderRequest Google(string scheme = "google") =>
        Request(scheme, ExternalProviderType.Google) with { DisplayName = "Google", ClientId = "google-id", ClientSecret = "google-secret" };

    private Task<string?> SecretAsync(string scheme) => app.InDbAsync(async db =>
        app.App.Services.GetRequiredService<SettingProtector>().Unprotect(
            (await db.Set<SignInProvider>().AsNoTracking().SingleAsync(p => p.Scheme == scheme, Ct)).ClientSecret));

    private Task<(Guid UserId, Guid TenantId)> CreateTenantAdminAsync() => app.InDbAsync(async db =>
    {
        var tenant = new Tenant { Name = "Other", Identifier = "other" };
        const string email = "admin@other.test";
        var user = new User { TenantId = tenant.Id, UserName = email, NormalizedUserName = email.ToUpperInvariant(), Email = email, NormalizedEmail = email.ToUpperInvariant() };
        var adminRole = await db.Set<Role>().Where(r => r.IsSystem && r.Name == SystemRoles.Admin).Select(r => r.Id).SingleAsync(Ct);
        db.AddRange(tenant, user, new IdentityUserRole<Guid> { UserId = user.Id, RoleId = adminRole });
        await db.SaveChangesAsync(Ct);
        return (user.Id, tenant.Id);
    });

    // what a change of the options does: the table gets the providers of the configuration, the merged list is read anew
    private async Task SyncAsync()
    {
        await app.App.Services.GetRequiredService<SignInProviderSync>().SyncAsync(Ct);
        await app.App.Services.GetRequiredService<HybridCache>().RemoveByTagAsync(ExternalSchemes.CacheTag, Ct);
    }

    private static int Position(string page, string scheme) => page.IndexOf($"data-provider=\"{scheme}\"", StringComparison.Ordinal);

    private Task<T> SendAsync<T>(Coworkee.Application.Messaging.IRequest<T> request) => OidcFlow.SendAsync(app, _setup.AdminUserId, _setup.TenantId, request);

    private static Task<HttpResponseMessage> PostExternalAsync(HttpClient browser, string page, string provider) =>
        browser.PostAsync("/Account/Login?handler=External", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["provider"] = provider,
            ["__RequestVerificationToken"] = Antiforgery().Match(page).Groups[1].Value,
        }), Ct);

    [GeneratedRegex("name=\"__RequestVerificationToken\" type=\"hidden\" value=\"([^\"]+)\"")]
    private static partial Regex Antiforgery();


    private async Task<string> MethodsAsync()
    {
        var methods = (await SendAsync(new GetSignInProviders())).Value.Methods;
        return $"{methods.Password} [{string.Join(',', methods.Schemes)}] {methods.PasswordForced} {methods.FixedMode}";
    }
}
