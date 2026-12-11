using System.Net;
using System.Net.Http.Json;
using Coworkee.AspNetCore;
using Coworkee.AuthServer;
using Coworkee.Contracts.Captcha;
using Coworkee.Contracts.Configuration;
using Coworkee.Contracts.Identity;
using Coworkee.Core.Modularity;
using Coworkee.Core.Security;
using Coworkee.Infrastructure.Persistence;
using Coworkee.Settings;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Data.SqlClient;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace Coworkee.Widgets.E2E.Tests;

/// <summary>
/// The real auth server on Kestrel (<see cref="Url"/>), on a database of its own next to the API's, set up with the organisation Acme and its
/// administrator. Started by the first test that needs it (<see cref="E2EHost.AuthAsync"/>): the sign-in pages in a real browser.
/// </summary>
public sealed class E2EAuth : IAsyncDisposable
{
    public const string Email = "admin@acme.test";
    public const string Password = "Admin#12345";

    private WebApplication _app = null!;

    public string Url { get; private set; } = "";

    public Guid TenantId { get; private set; }

    public Guid AdminId { get; private set; }

    public static async Task<E2EAuth> StartAsync(string connectionString, string provider)
    {
        var probe = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        var port = ((IPEndPoint)probe.LocalEndpoint).Port;
        probe.Stop();
        var auth = new E2EAuth { Url = $"http://localhost:{port}" };
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = Environments.Production });
        builder.WebHost.UseKestrel(kestrel => kestrel.Listen(IPAddress.Loopback, port));
        builder.Logging.SetMinimumLevel(LogLevel.Warning).AddFilter("Hangfire", LogLevel.None);
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:auth"] = OwnDatabase(connectionString, provider),
            ["Coworkee:Database:Provider"] = provider,
            ["Coworkee:SetupToken"] = "token",
            ["Coworkee:Jobs:ConnectionStringName"] = "auth",
            ["Coworkee:Jobs:RunServer"] = "false",
            ["Coworkee:Auth:AllowHttp"] = "true",
            ["Coworkee:Auth:Issuer"] = auth.Url + "/",
            ["Coworkee:Auth:DevelopmentCertificates"] = "true",
            ["Coworkee:Account:PublicAuthUrl"] = auth.Url,
            ["Coworkee:RateLimiting:Policies:auth:PermitLimit"] = "100000",
        });
        builder.AddCoworkee<E2EAuthModule>();
        auth._app = builder.Build();
        await using (var scope = auth._app.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<E2EAuthDbContext>().Database.EnsureCreatedAsync();
        }

        auth._app.UseCoworkee();
        await auth._app.StartAsync();

        using var http = new HttpClient { BaseAddress = new Uri(auth.Url) };
        var setup = await http.PostAsJsonAsync("/api/v1/setup/complete", new CompleteSetupRequest("token", "Acme", Email, Password, "Ada", "Admin"));
        setup.EnsureSuccessStatusCode();
        (auth.TenantId, auth.AdminId) = (await setup.Content.ReadFromJsonAsync<SetupResultDto>()) is { } result ? (result.TenantId, result.AdminUserId) : default;
        return auth;
    }

    /// <summary>Saves a captcha configuration as the administrator and chooses it globally for <paramref name="setting"/> (empty value: none).</summary>
    public async Task<Guid> UseCaptchaAsync(string setting, CaptchaProviderRequest request)
    {
        Guid id;
        using (CurrentUserScope.Begin(new ImpersonatedUser(AdminId, TenantId)))
        await using (var scope = _app.Services.CreateAsyncScope())
        {
            var saved = await scope.ServiceProvider.GetRequiredService<Coworkee.Application.Messaging.IDispatcher>()
                .SendAsync(new Coworkee.Account.Captcha.SaveCaptchaProvider(null, request));
            id = saved.Value;
        }

        await SetAsync(setting, id.ToString());
        return id;
    }

    public async Task SetAsync(string setting, string value)
    {
        using (CurrentUserScope.Begin(new ImpersonatedUser(null, null)))
        await using (var scope = _app.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<E2EAuthDbContext>();
            await db.Set<SettingValue>().Where(s => s.Name == setting && s.Scope == Contracts.Settings.SettingScope.Global).ExecuteDeleteAsync();
            db.Add(new SettingValue { Name = setting, Scope = Contracts.Settings.SettingScope.Global, Value = value });
            await db.SaveChangesAsync();
        }

        await _app.Services.GetRequiredService<HybridCache>().RemoveByTagAsync(ISettingProvider.CacheTag);
    }

    /// <summary>Another layout of the account pages, as a change in the app would bring with the next reload of the configuration.</summary>
    public void UseLayout(string layout)
    {
        _app.Configuration[$"{AuthServerOptions.Section}:Design:Layout"] = layout;
        ((IConfigurationRoot)_app.Configuration).Reload();
    }

    public ValueTask DisposeAsync() => _app.DisposeAsync();

    // the API's database server, another database: the auth server's tables (OpenIddict, settings) come with EnsureCreated
    private static string OwnDatabase(string connectionString, string provider) => provider switch
    {
        DatabaseProviders.Sqlite => new SqliteConnectionStringBuilder(connectionString) { DataSource = Path.Combine(Path.GetTempPath(), $"coworkee-e2e-auth-{Guid.NewGuid():N}.db") }.ConnectionString,
        DatabaseProviders.SqlServer => new SqlConnectionStringBuilder(connectionString) { InitialCatalog = "auth" }.ConnectionString,
        _ => new NpgsqlConnectionStringBuilder(connectionString) { Database = "auth" }.ConnectionString,
    };
}

public sealed class E2EAuthDbContext(DbContextOptions<E2EAuthDbContext> options, ICurrentUser currentUser, IEnumerable<IModelContributor> contributors)
    : CoworkeeDbContext(options, currentUser, contributors);

[DependsOn(typeof(CoworkeeAuthServerModule))]
public sealed class E2EAuthModule : CoworkeeModule
{
    public override void ConfigureServices(ModuleServiceContext context) =>
        context.Services.AddCoworkeeDbContext<E2EAuthDbContext>((provider, options) =>
            options.UseCoworkeeDatabase(provider.GetRequiredService<IConfiguration>(), "auth"));
}
