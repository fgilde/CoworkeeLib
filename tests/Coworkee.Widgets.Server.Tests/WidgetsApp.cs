using System.Net.Http.Json;
using Coworkee.Account.Captcha;
using Coworkee.AspNetCore;
using Coworkee.AspNetCore.Authentication;
using Coworkee.Contracts.Identity;
using Coworkee.Core.Modularity;
using Coworkee.Core.Security;
using Coworkee.Domain;
using Coworkee.Identity;
using Coworkee.Identity.Setup;
using Coworkee.Infrastructure.Persistence;
using Coworkee.OData;
using Coworkee.Realtime;
using Coworkee.Settings;
using Coworkee.Testing;
using Coworkee.Widgets;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

[assembly: AssemblyFixture(typeof(Coworkee.Widgets.Server.Tests.WidgetsApp))]
[assembly: CollectionBehavior(CollectionBehavior.CollectionPerAssembly)]

namespace Coworkee.Widgets.Server.Tests;

public sealed class WidgetsApp : DatabaseFixture
{
    public WebApplication App { get; private set; } = null!;

    /// <summary>The captcha providers' verify endpoints: Turnstile's form answer, success for the token <see cref="CaptchaStub.GoodToken"/>.</summary>
    public CaptchaStub CaptchaHttp { get; } = new();

    protected override string[] SchemasToExclude => ["hangfire"];

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        App = await StartAsync(createDatabase: true);
    }

    public override async ValueTask DisposeAsync()
    {
        await App.DisposeAsync();
        await base.DisposeAsync();
    }

    /// <summary>A further host on the same database, with <paramref name="settings"/> on top of the fixture's.</summary>
    public async Task<WebApplication> StartAsync(IReadOnlyDictionary<string, string?>? settings = null, bool createDatabase = false)
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Coworkee:SetupToken"] = "token",
            ["ConnectionStrings:test"] = ConnectionString,
            ["Coworkee:Database:Provider"] = Provider,
            ["Coworkee:Jobs:ConnectionStringName"] = "test",
            ["Coworkee:Jobs:RunServer"] = "false",
            ["Coworkee:Account:PublicAuthUrl"] = "https://auth.test",
            // this host has no permissions of its own and publishable keys refuse the library's: opt one back in, as an app may
            ["Coworkee:ApiKeys:PublishableScopes:0"] = "Identity.Roles.View",
        });
        if (settings is not null)
        {
            builder.Configuration.AddInMemoryCollection(settings);
        }

        builder.AddCoworkee<TestWidgetsModule>();
        builder.Services.AddTestAuthentication();
        builder.Services.AddCoworkeeApiKeys();
        builder.Services.AddHttpClient(CaptchaVerifier.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => CaptchaHttp);
        var app = builder.Build();
        if (createDatabase)
        {
            await using var scope = app.Services.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<WidgetsTestDbContext>().Database.EnsureCreatedAsync();
        }

        app.UseCoworkee();
        await app.StartAsync();
        return app;
    }

    public async Task<SetupResultDto> SetupAsync()
    {
        await ResetAsync();
        App.Services.GetRequiredService<SystemStateCache>().Reset();
        // the reset bypassed the save interceptors: what the cache holds of the old rows goes too
        await App.Services.GetRequiredService<HybridCache>().RemoveByTagAsync([ISettingProvider.CacheTag, WidgetOrigins.CacheTag]);
        var response = await App.GetTestClient().PostAsJsonAsync("/api/v1/setup/complete",
            new CompleteSetupRequest("token", "Acme", "admin@acme.test", "Admin#12345", "Ada", "Admin"));
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<SetupResultDto>())!;
    }

    public HttpClient Anonymous() => App.GetTestClient();

    public HttpClient As(Guid userId, Guid tenantId) => App.GetTestClient().AsUser(userId, tenantId);

    /// <summary>A new user of the admin's organisation without roles.</summary>
    public static async Task<Guid> UserAsync(HttpClient admin)
    {
        var ct = TestContext.Current.CancellationToken;
        var response = await admin.PostAsJsonAsync("/api/v1/identity/users", new CreateUserRequest($"{Guid.NewGuid():N}@acme.test", "Passw0rd!x", "Some", "One"), ct);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<UserDto>(ct))!.Id;
    }
}

public sealed class WidgetsTestDbContext(DbContextOptions<WidgetsTestDbContext> options, ICurrentUser currentUser, IEnumerable<IModelContributor> contributors)
    : CoworkeeDbContext(options, currentUser, contributors);

[DependsOn(typeof(CoworkeeWidgetsServerModule), typeof(CoworkeeODataModule), typeof(CoworkeeRealtimeModule))]
public sealed class TestWidgetsModule : CoworkeeModule, IWebModule
{
    public void ConfigureApplication(WebApplication app)
    {
        app.MapPost("/test/anon", () => "posted").AllowWidgetAnonymous(captcha: true);
        app.MapGet("/test/anon", () => "read").AllowWidgetAnonymous();
    }

    public override void ConfigureServices(ModuleServiceContext context)
    {
        context.Services.AddCoworkeeDbContext<WidgetsTestDbContext>((provider, options) =>
            options.UseCoworkeeDatabase(provider.GetRequiredService<IConfiguration>(), "test"));
        context.Services.AddSingleton<IModelContributor, TestNoteModel>();
        context.Services.AddODataEntity<TestNote>("TestNotes", null, o => o.HideUnless(n => n.Internal, "Identity.Roles.View"));
        context.Services.AddODataEntity<TestSecret>("TestSecrets", "Identity.Roles.View");
        // a host that depends on the module without widgets of its own (Test:NoWidgetsHost) must start too
        if (context.Configuration["Test:NoWidgetsHost"] != "true")
        {
            context.Services.AddCoworkeeWidgetsHost(TestWidgets.Register);
        }
    }
}

public sealed class CaptchaStub : HttpMessageHandler
{
    public const string GoodToken = "good-token";

    private int _calls;

    /// <summary>How often a provider was asked.</summary>
    public int Calls => _calls;

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref _calls);
        var form = Microsoft.AspNetCore.WebUtilities.QueryHelpers.ParseQuery(await request.Content!.ReadAsStringAsync(cancellationToken));
        return new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = JsonContent.Create(new { success = form["response"] == GoodToken }) };
    }
}

public static class TestWidgets
{
    public static void Register(WidgetRegistry w) => w
        .Add<TestWidget>("cw-test", o => o.Anonymous().Emits<TestPicked>())
        .Add<TestWidget>("cw-private");
}

public sealed record TestPicked(int Id);

public sealed class TestWidget : CoworkeeWidget
{
    [Parameter] public string? Title { get; set; }

    [Parameter] public int PageSize { get; set; } = 10;

    [Parameter] public bool Dense { get; set; }

    [Parameter] public bool Header { get; set; } = true;

    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        builder.OpenElement(0, "div");
        builder.AddAttribute(1, "class", "cw-root");
        builder.AddContent(2, Title);
        builder.CloseElement();
    }
}

public sealed class TestNote : AggregateRoot, IMultiTenant
{
    public Guid TenantId { get; set; }

    public required string Title { get; set; }

    /// <summary>Only for callers with the roles' view permission: the editors' column lists leave it out for everyone else.</summary>
    public string? Internal { get; set; }
}

/// <summary>A set behind a permission: <c>GET /api/v1/widgets</c> names it only to callers who may read it.</summary>
public sealed class TestSecret : AggregateRoot, IMultiTenant
{
    public Guid TenantId { get; set; }

    public required string Title { get; set; }
}

internal sealed class TestNoteModel : IModelContributor
{
    public void Apply(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<TestNote>().ToTable("TestNotes");
        modelBuilder.Entity<TestSecret>().ToTable("TestSecrets");
    }
}
