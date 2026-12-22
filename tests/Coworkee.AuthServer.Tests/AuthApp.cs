using Coworkee.Settings;
using System.Net.Http.Json;
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Coworkee.AspNetCore;
using Coworkee.Contracts.Identity;
using Coworkee.Core.Modularity;
using Coworkee.Core.Security;
using Coworkee.Infrastructure.Persistence;
using Coworkee.Testing;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing.Handlers;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

[assembly: AssemblyFixture(typeof(Coworkee.AuthServer.Tests.AuthApp))]
[assembly: CollectionBehavior(CollectionBehavior.CollectionPerAssembly)]

namespace Coworkee.AuthServer.Tests;

public class AuthApp : DatabaseFixture
{
    public const string ClientId = "test-web";

    private int _metadataReads;

    /// <summary>Requests of the API keys page's handler for the auth server's metadata.</summary>
    public int MetadataReads => Volatile.Read(ref _metadataReads);

    private sealed class CountingHandler(Action counted) : DelegatingHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            counted();
            return base.SendAsync(request, cancellationToken);
        }
    }
    /// <summary>The app's MCP server, the one resource (RFC 8707) the auth server takes.</summary>
    public const string McpResource = "https://app.test/mcp";
    public const string RedirectUri = "https://client.test/signin-oidc";
    public const string ToolClientId = "test-tool";
    public const string ToolRedirectUri = "https://tool.test/oauth2/callback";
    public const string SpaClientId = "test-spa";
    public const string SpaUrl = "http://spa.test";
    public const string RabbitMqClientId = "test-rabbitmq";
    public const string RabbitMqUrl = "http://rabbitmq.test";
    public const string PdfToolsClientId = "test-pdftools";
    public const string PdfToolsRedirectUri = "https://pdf.test/oauth2/callback";

    /// <summary>A client with Permission and SystemAdministratorsOnly: both must hold.</summary>
    public const string AdminPdfToolsClientId = "test-admin-pdftools";

    public WebApplication App { get; private set; } = null!;

    public CapturingMailSender Mails { get; } = new();

    /// <summary>The warnings and errors the app logged.</summary>
    public WarningLog Warnings { get; } = new();

    public CapturingDocumentStore Documents { get; } = new();

    /// <summary>Answers the captcha providers' verify calls; <see cref="SetupAsync"/> puts back the default answer (solved).</summary>
    public CaptchaStub CaptchaHttp { get; } = new();

    /// <summary>Answers the auth server's requests for a design's own font file (SignInOwnFont); <see cref="SetupAsync"/> puts back the default answer (a woff2 file).</summary>
    public CaptchaStub FontHttp { get; } = new() { Respond = Woff2 };

    public static HttpResponseMessage Woff2() => new(System.Net.HttpStatusCode.OK) { Content = new ByteArrayContent([.. "wOF2font"u8]) };

    /// <summary>The app's clock; tests move it ahead, <see cref="SetupAsync"/> puts it back.</summary>
    public ShiftedClock Clock { get; } = new();

    protected override string[] SchemasToExclude => ["hangfire"];

    /// <summary>Configuration of a variant of the app, over the defaults.</summary>
    protected virtual IReadOnlyDictionary<string, string?> MoreSettings => new Dictionary<string, string?>();

    /// <summary>The documents of the registration go to the real files store (CoworkeeFileRegistrationDocumentsModule) instead of <see cref="Documents"/>.</summary>
    protected virtual bool FileStore => false;

    /// <summary>The sign-in templates TestFrame and Ghost are registered (an app without templates serves no static files).</summary>
    protected virtual bool Templates => true;

    /// <summary>The auth host loads CoworkeeTextsModule and language files of the app (<see cref="TestAppTexts"/>), like the template's infrastructure module.</summary>
    protected virtual bool AppTexts => false;

    /// <summary>The blob storage of <see cref="FileStore"/>.</summary>
    public string BlobRoot { get; } = Path.Combine(Path.GetTempPath(), $"coworkee-auth-blobs-{Guid.NewGuid():N}");

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        Microsoft.Extensions.Hosting.HostingHostBuilderExtensions.UseDefaultServiceProvider(builder.Host, provider => provider.ValidateOnBuild = provider.ValidateScopes = true);
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:test"] = ConnectionString,
            ["Coworkee:Database:Provider"] = Provider,
            ["Coworkee:SetupToken"] = "token",
            ["Coworkee:RateLimiting:Policies:auth:PermitLimit"] = "100000",
            ["Coworkee:RateLimiting:Policies:clientRegistration:PermitLimit"] = "100000",
            ["Coworkee:Auth:AllowHttp"] = "true",
            ["Coworkee:Auth:Issuer"] = "http://localhost/",
            ["Coworkee:Auth:DynamicBackchannel"] = "true",
            ["Coworkee:Auth:SigningCertificate:Path"] = TestCertificates.Write("signing", System.Security.Cryptography.X509Certificates.X509KeyUsageFlags.DigitalSignature),
            ["Coworkee:Auth:EncryptionCertificate:Path"] = TestCertificates.Write("encryption", System.Security.Cryptography.X509Certificates.X509KeyUsageFlags.KeyEncipherment),
            ["Coworkee:Auth:ApiScopes:test_api"] = "test_api",
            // what the template turns on together with the MCP server (Coworkee.Ai)
            ["Coworkee:Auth:DynamicRegistration:Enabled"] = "true",
            ["Coworkee:Auth:McpResources:0"] = McpResource,
            ["Coworkee:Auth:Clients:0:ClientId"] = ClientId,
            ["Coworkee:Auth:Clients:0:DisplayName"] = "Test",
            ["Coworkee:Auth:Clients:0:RedirectUris:0"] = RedirectUri,
            ["Coworkee:Auth:Clients:0:PostLogoutRedirectUris:0"] = "https://client.test/",
            ["Coworkee:Auth:Clients:0:Scopes:0"] = "test_api",
            ["Coworkee:Auth:Clients:0:ClientUri"] = "https://client.test/",
            ["Coworkee:Auth:Clients:0:Description"] = "The test app",
            ["Coworkee:Auth:Clients:0:AllowImpersonation"] = "true",
            ["Coworkee:Auth:Clients:1:ClientId"] = ToolClientId,
            ["Coworkee:Auth:Clients:1:ClientSecret"] = "tool-secret",
            ["Coworkee:Auth:Clients:1:RedirectUris:0"] = ToolRedirectUri,
            ["Coworkee:Auth:Clients:1:ShowInLauncher"] = "false",
            ["Coworkee:Auth:Clients:1:SystemAdministratorsOnly"] = "true",
            // what UseStirlingPdf configures: a sign-in proxy for the users with the permission of the PDF tools, which exist while the app host lists them
            ["Coworkee:Auth:Clients:4:ClientId"] = PdfToolsClientId,
            ["Coworkee:Auth:Clients:4:ClientSecret"] = "pdf-secret",
            ["Coworkee:Auth:Clients:4:RedirectUris:0"] = PdfToolsRedirectUri,
            ["Coworkee:Auth:Clients:4:ShowInLauncher"] = "false",
            ["Coworkee:Auth:Clients:4:Permission"] = Coworkee.Contracts.Pdf.PdfToolsPermissions.Use,
            ["Coworkee:Services:stirlingpdf-signin:Url"] = "https://pdf.test",
            ["Coworkee:Auth:Clients:5:ClientId"] = AdminPdfToolsClientId,
            ["Coworkee:Auth:Clients:5:ClientSecret"] = "admin-pdf-secret",
            ["Coworkee:Auth:Clients:5:RedirectUris:0"] = PdfToolsRedirectUri,
            ["Coworkee:Auth:Clients:5:ShowInLauncher"] = "false",
            ["Coworkee:Auth:Clients:5:SystemAdministratorsOnly"] = "true",
            ["Coworkee:Auth:Clients:5:Permission"] = Coworkee.Contracts.Pdf.PdfToolsPermissions.Use,
            // what AddSpaClient configures: a public client at the app's address, an alias of the api scope and its origin in the CORS policy
            ["Coworkee:Auth:Clients:2:ClientId"] = SpaClientId,
            ["Coworkee:Auth:Clients:2:RedirectUris:0"] = SpaUrl,
            ["Coworkee:Auth:Clients:2:PostLogoutRedirectUris:0"] = SpaUrl,
            ["Coworkee:Auth:Clients:2:Scopes:0"] = "Shop",
            ["Coworkee:Auth:Clients:2:ShowInLauncher"] = "false",
            ["Coworkee:Auth:Clients:2:AllowImpersonation"] = "true",
            ["Coworkee:Auth:ApiScopes:Shop"] = "test_api",
            ["Coworkee:Cors:Origins:0"] = SpaUrl,
            // what UseRabbitMq configures with the auth server: the management UI as public client, alone allowed to ask for the scope RabbitMQ knows as administrator
            ["Coworkee:Auth:Clients:3:ClientId"] = RabbitMqClientId,
            ["Coworkee:Auth:Clients:3:RedirectUris:0"] = RabbitMqUrl + "/js/oidc-oauth/login-callback.html",
            ["Coworkee:Auth:Clients:3:PostLogoutRedirectUris:0"] = RabbitMqUrl + "/",
            ["Coworkee:Auth:Clients:3:Scopes:0"] = "rabbitmq-admin",
            ["Coworkee:Auth:Clients:3:ShowInLauncher"] = "false",
            ["Coworkee:Auth:Clients:3:SystemAdministratorsOnly"] = "true",
            ["Coworkee:Auth:ApiScopes:rabbitmq-admin"] = "rabbitmq",
            ["Coworkee:Cors:Origins:1"] = RabbitMqUrl,
            ["Coworkee:Jobs:ConnectionStringName"] = "test",
            ["Coworkee:Jobs:RunServer"] = "false",
            ["Coworkee:Account:PublicAuthUrl"] = "http://localhost",
            ["Coworkee:Auth:External:Providers:keycloak:DisplayName"] = "Keycloak",
            ["Coworkee:Auth:External:Providers:keycloak:Authority"] = "http://keycloak.test/realms/demo",
            ["Coworkee:Auth:External:Providers:keycloak:ClientId"] = "demo-auth",
            ["Coworkee:Auth:External:Providers:keycloak:ClientSecret"] = "secret",
            ["Coworkee:Auth:External:Providers:keycloak:RequireHttpsMetadata"] = "false",
            ["Coworkee:Auth:External:Providers:trusted:Authority"] = "http://trusted.test/realms/demo",
            ["Coworkee:Auth:External:Providers:trusted:ClientId"] = "demo-auth",
            ["Coworkee:Auth:External:Providers:trusted:RequireHttpsMetadata"] = "false",
            ["Coworkee:Auth:External:Providers:trusted:TrustEmail"] = "true",
            ["Coworkee:Auth:Login:AllowUserName"] = "true",
            ["Coworkee:Auth:Login:AllowedEmails:0"] = "*@acme.test",
            ["Coworkee:Registration:RequireAddress"] = "true",
            ["Coworkee:Registration:AllowedEmails:0"] = "*@acme.test",
            ["Coworkee:Registration:RequireDocuments"] = "true",
            ["Coworkee:Registration:Documents:0:Name"] = "Passport",
            ["Coworkee:Registration:Documents:0:Names:de"] = "Reisepass",
            ["Coworkee:Registration:Documents:0:Description"] = "A scan of your passport",
            ["Coworkee:Registration:Documents:0:Descriptions:de"] = "Ein Scan Ihres Reisepasses",
            ["Coworkee:Registration:Documents:0:ContentTypes:0"] = "image/*",
            ["Coworkee:Registration:Documents:0:ContentTypes:1"] = "application/pdf",
            ["Coworkee:Registration:Documents:0:MaxSize"] = "1000",
            ["Coworkee:Registration:Documents:1:Name"] = "Certificate",
            ["Coworkee:Registration:Documents:1:Required"] = "false",
        });
        builder.Configuration.AddInMemoryCollection(MoreSettings);
        // changes made in the app (the sign-in design) reach the options like in a real deployment
        builder.Configuration.AddCoworkeeDatabaseConfiguration("test", TimeSpan.FromHours(1));
        builder.Services.AddSingleton<TimeProvider>(Clock);
        // a sign-in template with its view in this assembly (Pages/_DesignTestFrame.cshtml, wwwroot/test-frame.css) and one whose view is missing
        builder.WebHost.UseWebRoot(Path.Combine(AppContext.BaseDirectory, "wwwroot"));
        builder.Services.AddRazorPages().AddApplicationPart(typeof(AuthApp).Assembly);
        if (Templates)
        {
            builder.Services.AddSignInTemplate("TestFrame", "Test frame", supports: Coworkee.Contracts.Theming.SignInBlocks.Font | Coworkee.Contracts.Theming.SignInBlocks.CardLogo
                | Coworkee.Contracts.Theming.SignInBlocks.LanguageSwitch);
            builder.Services.AddSignInTemplate("Ghost", "Ghost");
        }

        builder.Services.AddSingleton<Microsoft.Extensions.Logging.ILoggerProvider>(Warnings);
        if (FileStore)
        {
            builder.AddCoworkee<TestAuthWithFilesModule>();
        }
        else if (AppTexts)
        {
            builder.AddCoworkee<TestAuthWithTextsModule>();
        }
        else
        {
            builder.AddCoworkee<TestAuthModule>();
        }

        // an API next to the auth server, validating its access tokens like the real API does
        builder.Services.AddAuthentication().AddJwtBearer(jwt =>
        {
            jwt.Authority = "http://localhost";
            jwt.Audience = "test_api";
            jwt.RequireHttpsMetadata = false;
            jwt.MapInboundClaims = false;
            jwt.BackchannelHttpHandler = App.GetTestServer().CreateHandler();
        });
        builder.Services.PostConfigure<Microsoft.AspNetCore.Authentication.JwtBearer.JwtBearerOptions>("Bearer", jwt => Coworkee.AspNetCore.Authentication.McpTokens.Apply(jwt, [McpResource]));
        builder.Services.AddSingleton<Coworkee.Storage.IVirusScanner, FileNameVirusScanner>();
        builder.Services.RemoveAll<Coworkee.Mailing.IMailSender>();
        builder.Services.AddSingleton<Coworkee.Mailing.IMailSender>(Mails);
        if (!FileStore)
        {
            builder.Services.AddSingleton<Coworkee.Application.Registration.IRegistrationDocumentStore>(Documents);
        }
        builder.Services.AddHttpClient(Coworkee.Account.Captcha.CaptchaVerifier.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => CaptchaHttp);
        builder.Services.AddHttpClient(SignInOwnFont.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => FontHttp);
        // the metadata of the auth server the API reads for the MCP page: this test server
        builder.Services.AddHttpClient(Clients.GetMcpOAuthHandler.HttpClientName)
            .ConfigurePrimaryHttpMessageHandler(() => new CountingHandler(() => Interlocked.Increment(ref _metadataReads)) { InnerHandler = App.GetTestServer().CreateHandler() });
        // the sign-in providers' discovery documents come from here: a challenge redirects without the network
        builder.Services.ConfigureAll<Microsoft.AspNetCore.Authentication.OpenIdConnect.OpenIdConnectOptions>(oidc => oidc.BackchannelHttpHandler = new DiscoveryStub());
        App = builder.Build();
        await using (var scope = App.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<AuthTestDbContext>().Database.EnsureCreatedAsync();
        }

        App.UseCoworkee();
        App.MapGet("/test/api", (System.Security.Claims.ClaimsPrincipal user) => user.FindFirst("sub")?.Value)
            .RequireAuthorization(new Microsoft.AspNetCore.Authorization.AuthorizeAttribute { AuthenticationSchemes = "Bearer" });
        // the MCP route of the API: the one place a token for the MCP server works
        App.MapGet("/mcp", (System.Security.Claims.ClaimsPrincipal user) => user.FindFirst("sub")?.Value)
            .RequireAuthorization(new Microsoft.AspNetCore.Authorization.AuthorizeAttribute { AuthenticationSchemes = "Bearer" });
        App.MapGet("/test/me", (ICurrentUser user) => new { user.UserId, user.ClientId, user.TenantId })
            .RequireAuthorization(new Microsoft.AspNetCore.Authorization.AuthorizeAttribute { AuthenticationSchemes = "Bearer" });
        // a change through the api with a real access token, for the audit trail
        App.MapPost("/test/audit", async (AuthTestDbContext db, ICurrentUser user) =>
            {
                db.Add(new Coworkee.Identity.Domain.UserGroup { Name = "Audited " + Guid.NewGuid(), TenantId = user.TenantId!.Value });
                await db.SaveChangesAsync();
            })
            .RequireAuthorization(new Microsoft.AspNetCore.Authorization.AuthorizeAttribute { AuthenticationSchemes = "Bearer" });
        App.MapGet("/test/clients", (Coworkee.Application.Messaging.IDispatcher dispatcher, CancellationToken ct) =>
                Coworkee.AspNetCore.Http.ResultHttpExtensions.ToHttpResult(dispatcher.SendAsync(new Clients.GetClients(), ct)))
            .RequireAuthorization(new Microsoft.AspNetCore.Authorization.AuthorizeAttribute { AuthenticationSchemes = "Bearer" });

        // stands in for the provider's callback: signs the browser into the external cookie like the OIDC handler does; test=1 answers a provider test
        App.MapGet("/test/external", (HttpContext context, string sub, string email, string? given, string? family, string? xsrf, string? provider, bool test = false) => context.SignInAsync(IdentityConstants.ExternalScheme,
            new ClaimsPrincipal(new ClaimsIdentity(
            [
                new Claim(ClaimTypes.NameIdentifier, sub), new Claim(ClaimTypes.Email, email), new Claim("email_verified", "true"),
                .. given is null ? Array.Empty<Claim>() : [new Claim(ClaimTypes.GivenName, given)],
                .. family is null ? Array.Empty<Claim>() : [new Claim(ClaimTypes.Surname, family)],
            ], provider ?? "keycloak")),
            new AuthenticationProperties(new Dictionary<string, string?>
            {
                [test ? "coworkee.test-scheme" : "LoginProvider"] = provider ?? "keycloak", ["XsrfId"] = xsrf,
            })));

        // whether the browser still holds an external sign-in
        App.MapGet("/test/has-external", async (HttpContext context) => (await context.AuthenticateAsync(IdentityConstants.ExternalScheme)).Succeeded);

        // the user the application cookie names
        App.MapGet("/test/whoami", async (HttpContext context) =>
            (await context.AuthenticateAsync(IdentityConstants.ApplicationScheme)).Principal?.FindFirst(ClaimTypes.Email)?.Value ?? "nobody");

        await App.StartAsync();
    }

    public override async ValueTask DisposeAsync()
    {
        await App.DisposeAsync();
        await base.DisposeAsync();
    }

    public HttpClient Browser()
    {
        var server = App.GetTestServer();
        return new HttpClient(new CookieContainerHandler { InnerHandler = server.CreateHandler() }) { BaseAddress = server.BaseAddress };
    }

    public async Task<SetupResultDto> SetupAsync()
    {
        await ResetAsync();
        Clock.Shift = TimeSpan.Zero;
        App.Services.GetRequiredService<Microsoft.Extensions.Options.IOptions<Coworkee.Contracts.Configuration.AuthServerOptions>>().Value.DynamicRegistration.MaxClients = 500;
        App.Services.GetRequiredService<Microsoft.Extensions.Options.IOptions<Coworkee.Contracts.Configuration.AuthServerOptions>>().Value.DynamicRegistration.UnusedFor = TimeSpan.FromHours(24);
        Mails.Sent.Clear();
        Documents.Saved.Clear();
        CaptchaHttp.Reset();
        FontHttp.Reset();
        FontHttp.Respond = Woff2;
        await App.Services.GetRequiredService<Microsoft.Extensions.Caching.Hybrid.HybridCache>().RemoveByTagAsync("coworkee:settings");
        // the clients of the content security policy (origins, logos) are read again from the emptied table
        await App.Services.GetRequiredService<Microsoft.Extensions.Caching.Hybrid.HybridCache>().RemoveAsync("coworkee:auth-clients");
        App.Services.GetRequiredService<Coworkee.Identity.Setup.SystemStateCache>().Reset();
        await App.Services.GetRequiredService<AuthClientSeeder>().SeedAsync(CancellationToken.None);
        // the reset emptied the table: the providers of the configuration are written again, and the merged list is read anew
        await App.Services.GetRequiredService<External.SignInProviderSync>().SyncAsync(CancellationToken.None);
        await App.Services.GetRequiredService<Microsoft.Extensions.Caching.Hybrid.HybridCache>().RemoveByTagAsync(External.ExternalSchemes.CacheTag);
        await App.Services.GetRequiredService<Microsoft.Extensions.Caching.Hybrid.HybridCache>().RemoveByTagAsync(Coworkee.Identity.Users.Fields.UserFieldCatalog.CacheTag);
        var response = await Browser().PostAsJsonAsync("/api/v1/setup/complete",
            new CompleteSetupRequest("token", "Acme", "admin@acme.test", "Admin#12345", "Ada", "Admin"));
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<SetupResultDto>())!;
    }

    public async Task<int> AuditEntriesForAsync(string entityTypePrefix)
    {
        await using var scope = App.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<AuthTestDbContext>().Set<Coworkee.Infrastructure.Auditing.AuditEntry>()
            .CountAsync(e => e.EntityType.StartsWith(entityTypePrefix));
    }

    public async Task<DateTimeOffset?> LastLoginAsync(string email)
    {
        using var actor = CurrentUserScope.Begin(new ImpersonatedUser(null, null));
        await using var scope = App.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<AuthTestDbContext>().Set<Coworkee.Identity.Domain.User>()
            .Where(u => u.Email == email).Select(u => u.LastLoginAt).SingleAsync();
    }

    public Task SetSettingAsync(string name, string value) => InDbAsync(async db =>
    {
        var stored = await db.Set<Coworkee.Settings.SettingValue>()
            .SingleOrDefaultAsync(s => s.Name == name && s.Scope == Coworkee.Contracts.Settings.SettingScope.Global && s.ScopeKey == null);
        if (stored is null)
        {
            db.Add(new Coworkee.Settings.SettingValue { Name = name, Scope = Coworkee.Contracts.Settings.SettingScope.Global, Value = value });
        }
        else
        {
            stored.Value = value;
        }

        return await db.SaveChangesAsync();
    });

    public async Task<T> InDbAsync<T>(Func<AuthTestDbContext, Task<T>> action)
    {
        using var actor = CurrentUserScope.Begin(new ImpersonatedUser(null, null));
        await using var scope = App.Services.CreateAsyncScope();
        return await action(scope.ServiceProvider.GetRequiredService<AuthTestDbContext>());
    }

    public async Task DeactivateAsync(Guid userId)
    {
        using var actor = CurrentUserScope.Begin(new ImpersonatedUser(null, null));
        await using var scope = App.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AuthTestDbContext>();
        var user = await db.Set<Coworkee.Identity.Domain.User>().SingleAsync(u => u.Id == userId);
        user.IsActive = false;
        await db.SaveChangesAsync();
    }
}

public sealed class AuthTestDbContext(DbContextOptions<AuthTestDbContext> options, ICurrentUser currentUser, IEnumerable<IModelContributor> contributors)
    : CoworkeeDbContext(options, currentUser, contributors);

/// <summary>An auth server like the template's: the registration documents land in the files, without the files api.</summary>
public sealed class AuthAppWithFiles : AuthApp
{
    protected override bool FileStore => true;
}

/// <summary>An app as before sign-in templates: none registered (its web root still exists).</summary>
public sealed class AuthAppWithoutTemplates : AuthApp
{
    protected override bool Templates => false;
}

[DependsOn(typeof(TestAuthModule), typeof(Coworkee.Files.CoworkeeFileRegistrationDocumentsModule))]
public sealed class TestAuthWithFilesModule : CoworkeeModule;

/// <summary>An auth host whose app registers its texts where both hosts load them.</summary>
public sealed class AuthAppWithTexts : AuthApp
{
    protected override bool AppTexts => true;
}

[DependsOn(typeof(TestAuthModule), typeof(Coworkee.Localization.CoworkeeTextsModule))]
public sealed class TestAuthWithTextsModule : CoworkeeModule
{
    public override void ConfigureServices(ModuleServiceContext context) =>
        context.Services.AddSingleton<Coworkee.Localization.Resources.ILocalizationResourceContributor, TestAppTexts>();
}

/// <summary>Language files of an app: labels of its user fields.</summary>
public sealed class TestAppTexts : Coworkee.Localization.Resources.ILocalizationResourceContributor
{
    public void Define(Coworkee.Localization.Resources.LocalizationResourceContext context) => context
        .Add("de", new Dictionary<string, string> { ["Company"] = "Firma", ["I agree to the [terms]."] = "Ich stimme den [Bedingungen] zu.", ["Enter your company."] = "Geben Sie Ihre Firma an." });
}

[DependsOn(typeof(CoworkeeAuthServerModule), typeof(Coworkee.Auth.OAuth.CoworkeeAuthOAuthModule), typeof(Coworkee.Notifications.CoworkeeNotificationsModule))]
public sealed class TestAuthModule : CoworkeeModule
{
    public override void ConfigureServices(ModuleServiceContext context) =>
        context.Services.AddCoworkeeDbContext<AuthTestDbContext>((provider, options) =>
            options.UseCoworkeeDatabase(provider.GetRequiredService<IConfiguration>(), "test"));
}

public sealed class ShiftedClock : TimeProvider
{
    public TimeSpan Shift { get; set; }

    public override DateTimeOffset GetUtcNow() => base.GetUtcNow() + Shift;
}

/// <summary>An app's own virus scanner, registered after the default: a file named infected* is a finding, offline* one it could not check.</summary>
public sealed class FileNameVirusScanner : Coworkee.Storage.IVirusScanner
{
    public Task<Coworkee.Storage.VirusScanResult> ScanAsync(Stream content, string fileName, CancellationToken cancellationToken) => Task.FromResult(
        fileName.StartsWith("infected", StringComparison.Ordinal) ? Coworkee.Storage.VirusScanResult.Infected("Eicar-Test-Signature")
        : fileName.StartsWith("offline", StringComparison.Ordinal) ? Coworkee.Storage.VirusScanResult.Failed("unreachable")
        : Coworkee.Storage.VirusScanResult.Clean);
}

public sealed class CaptchaStub : HttpMessageHandler
{
    public System.Collections.Concurrent.ConcurrentQueue<(Uri Url, string Body)> Requests { get; } = new();

    public Func<HttpResponseMessage> Respond { get; set; } = Solved;

    public static HttpResponseMessage Solved() => Answer(new { success = true, action = "login", score = 0.9 });

    public static HttpResponseMessage Answer(object body) => new(System.Net.HttpStatusCode.OK) { Content = JsonContent.Create(body) };

    public void Reset()
    {
        Requests.Clear();
        Respond = Solved;
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Requests.Enqueue((request.RequestUri!, request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken)));
        return Respond();
    }
}

public sealed class WarningLog : Microsoft.Extensions.Logging.ILoggerProvider, Microsoft.Extensions.Logging.ILogger
{
    public System.Collections.Concurrent.ConcurrentQueue<string> Messages { get; } = new();

    public Microsoft.Extensions.Logging.ILogger CreateLogger(string categoryName) => this;

    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

    public bool IsEnabled(Microsoft.Extensions.Logging.LogLevel logLevel) => logLevel >= Microsoft.Extensions.Logging.LogLevel.Warning;

    public void Log<TState>(Microsoft.Extensions.Logging.LogLevel logLevel, Microsoft.Extensions.Logging.EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
    {
        if (IsEnabled(logLevel))
        {
            Messages.Enqueue(formatter(state, exception));
        }
    }

    public void Dispose()
    {
    }
}

/// <summary>Answers every provider's discovery document: the issuer is the requested authority, sign-in goes to its /authorize.</summary>
public sealed class DiscoveryStub : HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var issuer = request.RequestUri!.GetLeftPart(UriPartial.Path).Replace("/.well-known/openid-configuration", string.Empty, StringComparison.Ordinal);
        return Task.FromResult(CaptchaStub.Answer(new { issuer, authorization_endpoint = issuer + "/authorize" }));
    }
}

public sealed record CapturedMail(string To, string Template, object Model);

public sealed record CapturedDocument(Guid UserId, string Slot, string FileName, string ContentType, byte[] Content, Guid? ActingUser);

public sealed class CapturingDocumentStore : Coworkee.Application.Registration.IRegistrationDocumentStore
{
    public System.Collections.Concurrent.ConcurrentQueue<CapturedDocument> Saved { get; } = new();

    public async Task SaveAsync(Coworkee.Application.Registration.RegistrationDocument document, CancellationToken cancellationToken)
    {
        using var copy = new MemoryStream();
        await document.Content.CopyToAsync(copy, cancellationToken);
        Saved.Enqueue(new CapturedDocument(document.UserId, document.Slot.Name, document.FileName, document.ContentType, copy.ToArray(), CurrentUserScope.Current?.UserId));
    }
}

public sealed class CapturingMailSender : Coworkee.Mailing.IMailSender
{
    public System.Collections.Concurrent.ConcurrentQueue<CapturedMail> Sent { get; } = new();

    public Task<Guid> QueueAsync(string to, string template, object model, string? culture, Guid? campaignId, CancellationToken cancellationToken)
    {
        Sent.Enqueue(new CapturedMail(to, template, model));
        return Task.FromResult(Guid.CreateVersion7());
    }

    public string LinkFor(string template, string property)
    {
        var mail = Sent.Last(m => m.Template == template);
        return (string)mail.Model.GetType().GetProperty(property)!.GetValue(mail.Model)!;
    }
}
