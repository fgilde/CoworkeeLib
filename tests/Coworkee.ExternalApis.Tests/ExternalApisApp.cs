using System.Collections.Concurrent;
using System.Net.Http.Json;
using Coworkee.Application.Authorization;
using Coworkee.AspNetCore;
using Coworkee.BackgroundJobs;
using Coworkee.Contracts.Identity;
using Coworkee.Core.Modularity;
using Coworkee.Core.Security;
using Coworkee.Domain;
using Coworkee.Identity;
using Coworkee.Identity.Setup;
using Coworkee.Infrastructure.Persistence;
using Coworkee.OData;
using Coworkee.Testing;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

[assembly: AssemblyFixture(typeof(Coworkee.ExternalApis.Tests.ExternalApisApp))]
[assembly: CollectionBehavior(CollectionBehavior.CollectionPerAssembly)]

namespace Coworkee.ExternalApis.Tests;

/// <summary>An app with external APIs and gadgets, a fake API on a local port, a fake clock, and jobs run by the test.</summary>
public sealed class ExternalApisApp : DatabaseFixture
{
    protected override string[] SchemasToExclude => ["hangfire"];

    public WebApplication App { get; private set; } = null!;

    public WebApplication Api { get; private set; } = null!;

    /// <summary>The fake API's address, without a slash at the end.</summary>
    public string ApiUrl { get; private set; } = "";

    // whole seconds: the database keeps microseconds only
    public FakeTimeProvider Clock { get; } = new(DateTimeOffset.FromUnixTimeSeconds(DateTimeOffset.UtcNow.ToUnixTimeSeconds()));

    public ConcurrentQueue<ApiCall> Calls { get; } = new();

    /// <summary>What the fake API answers; by default 200 with <c>{"ok":true}</c>.</summary>
    public Func<ApiCall, (int Status, string Body)> Answer { get; set; } = _ => (200, """{"ok":true}""");

    public JobLog Jobs { get; } = new();

    /// <summary>An answer body that makes the fake API break the connection halfway through the answer.</summary>
    public const string BreakOff = "<break off>";

    /// <summary>The webhook policy of the code (no admin settings here): a test may make it stricter for a while.</summary>
    public Webhooks.WebhookOptions Policy => App.Services.GetRequiredService<Microsoft.Extensions.Options.IOptions<Webhooks.WebhookOptions>>().Value;

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        await StartApiAsync();

        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Configuration["Coworkee:SetupToken"] = "token";
        builder.Configuration["ConnectionStrings:test"] = ConnectionString;
        builder.Configuration["Coworkee:Database:Provider"] = Provider;
        builder.Configuration["Coworkee:Jobs:ConnectionStringName"] = "test";
        builder.Configuration["Coworkee:Jobs:RunServer"] = "false";
        builder.Configuration["Coworkee:Webhooks:RequireHttps"] = "false";
        builder.Configuration["Coworkee:Webhooks:AllowPrivateNetworks"] = "true";
        builder.Configuration["Coworkee:Webhooks:AllowedPorts:0"] = new Uri(ApiUrl).Port.ToString(System.Globalization.CultureInfo.InvariantCulture);
        builder.AddCoworkee<TestExternalApisModule>();
        builder.Services.AddTestAuthentication();
        builder.Services.AddSingleton<TimeProvider>(Clock);
        builder.Services.AddSingleton(Jobs);
        builder.Services.AddScoped<IBackgroundJobs, RecordingJobs>();
        // a setting addresses may name ({{Test.ApiUrl}}, {setting:Test.ApiUrl})
        builder.Services.AddSingleton<Settings.ISettingDefinitionContributor>(new TestSettings(ApiUrl));
        // constants (with the dynamic entities: administrators' values per period) addresses may name when no setting has the name
        builder.Services.AddSingleton<OData.Mapping.IFormulaConstants>(new TestConstants(ApiUrl));
        App = builder.Build();
        await using (var scope = App.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<ExternalApisTestDbContext>().Database.EnsureCreatedAsync();
        }

        App.UseCoworkee();
        await App.StartAsync();
    }

    private async Task StartApiAsync()
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        Api = builder.Build();
        Api.Map("/{**path}", async (HttpRequest request) =>
        {
            using var reader = new StreamReader(request.Body);
            var call = new ApiCall(request.Method, request.Path.Value + request.QueryString.Value, request.Headers.ToDictionary(h => h.Key.ToLowerInvariant(), h => h.Value.ToString()),
                await reader.ReadToEndAsync());
            Calls.Enqueue(call);
            var (status, body) = Answer(call);
            if (body == BreakOff)
            {
                // the headers and half of the answer, then the connection is gone
                request.HttpContext.Response.StatusCode = status;
                request.HttpContext.Response.ContentLength = 1000;
                await request.HttpContext.Response.WriteAsync("{\"half\":");
                await request.HttpContext.Response.Body.FlushAsync();
                request.HttpContext.Abort();
                return Results.Empty;
            }

            if (status is >= 300 and < 400)
            {
                request.HttpContext.Response.Headers.Location = "/elsewhere";
            }

            return Results.Text(body, "application/json", statusCode: status);
        });
        await Api.StartAsync();
        ApiUrl = Api.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First().TrimEnd('/');
    }

    public override async ValueTask DisposeAsync()
    {
        await App.DisposeAsync();
        await Api.DisposeAsync();
        await base.DisposeAsync();
    }

    public async Task<SetupResultDto> SetupAsync()
    {
        await ResetAsync();
        App.Services.GetRequiredService<SystemStateCache>().Reset();
        Calls.Clear();
        Jobs.Clear();
        Answer = _ => (200, """{"ok":true}""");
        var response = await App.GetTestClient().PostAsJsonAsync("/api/v1/setup/complete",
            new CompleteSetupRequest("token", "Acme", "admin@acme.test", "Admin#12345", "Ada", "Admin"));
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<SetupResultDto>())!;
    }

    public HttpClient As(Guid userId, Guid tenantId) => App.GetTestClient().AsUser(userId, tenantId);

    public async Task<T> WithDbAsync<T>(Guid? userId, Guid tenantId, Func<ExternalApisTestDbContext, Task<T>> action)
    {
        using var actor = CurrentUserScope.Begin(new ImpersonatedUser(userId, tenantId));
        await using var scope = App.Services.CreateAsyncScope();
        return await action(scope.ServiceProvider.GetRequiredService<ExternalApisTestDbContext>());
    }

    /// <summary>As <paramref name="userId"/>, a service of a new scope.</summary>
    public async Task<T> InScopeAsync<T>(Guid userId, Guid tenantId, Func<IServiceProvider, Task<T>> action)
    {
        using var actor = CurrentUserScope.Begin(new ImpersonatedUser(userId, tenantId));
        await using var scope = App.Services.CreateAsyncScope();
        return await action(scope.ServiceProvider);
    }

    /// <summary>Runs every job that is due, as the user who queued it; repeats while one ran.</summary>
    public async Task SettleAsync()
    {
        bool busy;
        do
        {
            busy = false;
            foreach (var job in Jobs.TakeDue(Clock.GetUtcNow()))
            {
                busy = true;
                using var actor = CurrentUserScope.Begin(new ImpersonatedUser(job.UserId, job.TenantId));
                await using var scope = App.Services.CreateAsyncScope();
                await ActivatorUtilities.CreateInstance<ExternalApiJobRunner>(scope.ServiceProvider).ExecuteAsync(job.JobId, CancellationToken.None);
            }
        }
        while (busy);
    }
}

public sealed record ApiCall(string Method, string Url, Dictionary<string, string> Headers, string Body);

public sealed record RecordedJob(Guid JobId, DateTimeOffset DueAt, TimeSpan Delay, Guid? UserId, Guid? TenantId);

public sealed class JobLog
{
    private readonly List<RecordedJob> _pending = [];

    public List<TimeSpan> Delays { get; } = [];

    public int Pending
    {
        get
        {
            lock (_pending)
            {
                return _pending.Count;
            }
        }
    }

    public void Add(RecordedJob job)
    {
        lock (_pending)
        {
            _pending.Add(job);
            Delays.Add(job.Delay);
        }
    }

    public List<RecordedJob> TakeDue(DateTimeOffset now)
    {
        lock (_pending)
        {
            var due = _pending.Where(j => j.DueAt <= now).ToList();
            _pending.RemoveAll(due.Contains);
            return due;
        }
    }

    public void Clear()
    {
        lock (_pending)
        {
            _pending.Clear();
            Delays.Clear();
        }
    }
}

internal sealed class RecordingJobs(JobLog log, ICurrentUser currentUser, TimeProvider clock) : IBackgroundJobs
{
    public string Enqueue<TJob, TArgs>(TArgs args, string queue = "default")
        where TJob : IBackgroundJob<TArgs> => Schedule<TJob, TArgs>(args, TimeSpan.Zero, queue);

    public string Schedule<TJob, TArgs>(TArgs args, TimeSpan delay, string queue = "default")
        where TJob : IBackgroundJob<TArgs>
    {
        if (args is Guid id && typeof(TJob) == typeof(ExternalApiJobRunner))
        {
            log.Add(new RecordedJob(id, clock.GetUtcNow() + delay, delay, currentUser.UserId, currentUser.TenantId));
        }

        return Guid.NewGuid().ToString();
    }
}

public static class GadgetPermissions
{
    public const string View = "Gadgets.View";
    public const string Prices = "Gadgets.Prices";
}

public sealed class Gadget : Entity, IMultiTenant
{
    public Guid TenantId { get; set; }

    public required string Name { get; set; }

    public decimal Price { get; set; }

    public DateOnly? Due { get; set; }
}

public sealed class ExternalApisTestDbContext(DbContextOptions<ExternalApisTestDbContext> options, ICurrentUser currentUser, IEnumerable<IModelContributor> contributors)
    : CoworkeeDbContext(options, currentUser, contributors);

internal sealed class GadgetModel : IModelContributor
{
    public void Apply(ModelBuilder modelBuilder) => modelBuilder.Entity<Gadget>(gadget => gadget.ToTable("Gadgets"));
}

internal sealed class GadgetPermissionDefinitions : IPermissionDefinitionContributor
{
    public void Define(PermissionDefinitionContext context) =>
        context.Group("Gadgets", "Gadgets").Add(GadgetPermissions.View, "View gadgets").Add(GadgetPermissions.Prices, "See prices");
}

/// <summary>Gadgets named "secret" are no one's to see.</summary>
internal sealed class GadgetRowFilter : IODataEntityFilter<Gadget>
{
    public Task<IQueryable<Gadget>> ApplyAsync(IQueryable<Gadget> query, CancellationToken cancellationToken) => Task.FromResult(query.Where(g => g.Name != "secret"));
}

// the features module brings the tenants
[DependsOn(typeof(CoworkeeExternalApisModule), typeof(CoworkeeIdentityModule), typeof(Features.CoworkeeFeaturesModule), typeof(Settings.CoworkeeSettingsModule))]
public sealed class TestExternalApisModule : CoworkeeModule
{
    public override void ConfigureServices(ModuleServiceContext context)
    {
        context.Services.AddSingleton<IModelContributor, GadgetModel>();
        context.Services.AddSingleton<IPermissionDefinitionContributor, GadgetPermissionDefinitions>();
        context.Services.AddODataEntity<Gadget>("Gadgets", GadgetPermissions.View, o => o.HideUnless(g => g.Price, GadgetPermissions.Prices));
        context.Services.AddScoped<IODataEntityFilter<Gadget>, GadgetRowFilter>();
        context.Services.AddCoworkeeDbContext<ExternalApisTestDbContext>((provider, options) =>
            options.UseCoworkeeDatabase(provider.GetRequiredService<IConfiguration>(), "test"));
    }
}

internal sealed class TestSettings(string apiUrl) : Settings.ISettingDefinitionContributor
{
    public const string ApiUrl = "Test.ApiUrl";

    public void Define(Settings.SettingDefinitionContext context) =>
        context.Group("Test", "Test").Add(ApiUrl, "The fake API", Contracts.Settings.SettingType.String, [Contracts.Settings.SettingScope.Global], apiUrl);
}

/// <summary>Constants as the dynamic entities give them: one with the fake API's address, one without a value today, one named like a setting.</summary>
internal sealed class TestConstants(string apiUrl) : OData.Mapping.IFormulaConstants
{
    public const string ApiUrl = "CARRIER_URL";

    public const string Expired = "OLD_URL";

    public Task<(bool Found, string? Value)> ValueAsync(string name, DateOnly at, CancellationToken cancellationToken) => Task.FromResult<(bool, string?)>(name switch
    {
        ApiUrl => (true, apiUrl),
        Expired => (true, null),
        // the setting of that name comes first: this one is never read
        TestSettings.ApiUrl => (true, "http://wrong.invalid"),
        _ => (false, null),
    });
}
