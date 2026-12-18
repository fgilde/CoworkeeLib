using System.Collections.Concurrent;
using System.Data.Common;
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
using Coworkee.Infrastructure.Outbox;
using Coworkee.Infrastructure.Persistence;
using Coworkee.Notifications;
using Coworkee.OData;
using Coworkee.Testing;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

[assembly: AssemblyFixture(typeof(Coworkee.Alerts.Tests.AlertsApp))]
[assembly: CollectionBehavior(CollectionBehavior.CollectionPerAssembly)]

namespace Coworkee.Alerts.Tests;

/// <summary>An app with alerts on parcels, a fake clock, and the job and the outbox run by the test.</summary>
public sealed class AlertsApp : DatabaseFixture
{
    protected override string[] SchemasToExclude => ["hangfire"];

    public WebApplication App { get; private set; } = null!;

    // whole seconds: the database keeps microseconds only
    public FakeTimeProvider Clock { get; } = new(DateTimeOffset.FromUnixTimeSeconds(DateTimeOffset.UtcNow.ToUnixTimeSeconds()));

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Configuration["Coworkee:SetupToken"] = "token";
        builder.Configuration["ConnectionStrings:test"] = ConnectionString;
        builder.Configuration["Coworkee:Database:Provider"] = Provider;
        builder.Configuration["Coworkee:Jobs:ConnectionStringName"] = "test";
        builder.Configuration["Coworkee:Jobs:RunServer"] = "false";
        builder.Configuration["Coworkee:Alerts:MaxMatchesPerRule"] = "3";
        builder.Configuration["Coworkee:Alerts:NotificationsPerRecipient"] = "2";
        builder.AddCoworkee<TestAlertsModule>();
        builder.Services.AddTestAuthentication();
        builder.Services.AddSingleton<TimeProvider>(Clock);
        builder.Services.AddSingleton<OutboxProcessor<AlertsTestDbContext>>();
        builder.Services.AddSingleton(Jobs);
        builder.Services.AddSingleton(Commands);
        builder.Services.AddScoped<IBackgroundJobs, QueuedJobs>();
        App = builder.Build();
        await using (var scope = App.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<AlertsTestDbContext>().Database.EnsureCreatedAsync();
        }

        App.UseCoworkee();
        await App.StartAsync();
    }

    public override async ValueTask DisposeAsync()
    {
        await App.DisposeAsync();
        await base.DisposeAsync();
    }

    public async Task<SetupResultDto> SetupAsync()
    {
        await ResetAsync();
        App.Services.GetRequiredService<SystemStateCache>().Reset();
        Jobs.Clear();
        App.Services.GetRequiredService<AlertWatches>().Changed();
        var response = await App.GetTestClient().PostAsJsonAsync("/api/v1/setup/complete",
            new CompleteSetupRequest("token", "Acme", "admin@acme.test", "Admin#12345", "Ada", "Admin"));
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<SetupResultDto>())!;
    }

    public HttpClient As(Guid userId, Guid tenantId) => App.GetTestClient().AsUser(userId, tenantId);

    public async Task<T> WithDbAsync<T>(Guid? userId, Guid tenantId, Func<AlertsTestDbContext, Task<T>> action)
    {
        using var actor = CurrentUserScope.Begin(new ImpersonatedUser(userId, tenantId));
        await using var scope = App.Services.CreateAsyncScope();
        return await action(scope.ServiceProvider.GetRequiredService<AlertsTestDbContext>());
    }

    public async Task WithServicesAsync(Guid? userId, Guid? tenantId, Func<IServiceProvider, Task> action)
    {
        using var actor = CurrentUserScope.Begin(new ImpersonatedUser(userId, tenantId));
        await using var scope = App.Services.CreateAsyncScope();
        await action(scope.ServiceProvider);
    }

    /// <summary>One run of the alert job, as Hangfire runs it (no user, no tenant).</summary>
    public Task RunJobAsync() => WithServicesAsync(null, null, services => services.GetRequiredService<AlertJob>().ExecuteAsync(CancellationToken.None));

    /// <summary>Processes the outbox until it is empty.</summary>
    public async Task SettleAsync()
    {
        do
        {
            await ProcessOutboxAsync();
        }
        while (await Jobs.RunAsync(App.Services));
    }

    /// <summary>Processes the outbox until it is empty, without running the background jobs it queues.</summary>
    public async Task ProcessOutboxAsync()
    {
        var processor = App.Services.GetRequiredService<OutboxProcessor<AlertsTestDbContext>>();
        while (await processor.ProcessBatchAsync(50, CancellationToken.None) > 0)
        {
        }
    }

    public JobQueue Jobs { get; } = new();

    /// <summary>The SQL the app sent, for tests that count queries.</summary>
    public CommandLog Commands { get; } = new();
}

public static class ParcelPermissions
{
    public const string View = "Parcels.View";
    public const string Costs = "Parcels.Costs";
    public const string Restricted = "Parcels.Restricted";
    public const string Pallets = "Parcels.Pallets";
}

public sealed class Parcel : Entity, IMultiTenant
{
    public Guid TenantId { get; set; }

    public required string Name { get; set; }

    public DateTimeOffset? Eta { get; set; }

    public DateTimeOffset? Ata { get; set; }

    public DateTime UpdatedAt { get; set; }

    public DateOnly? DueOn { get; set; }

    public decimal Weight { get; set; }

    public decimal Cost { get; set; }

    public bool Restricted { get; set; }

    public string? Notes { get; set; }

    public Guid? PalletId { get; set; }
}

public sealed class AlertsTestDbContext(DbContextOptions<AlertsTestDbContext> options, ICurrentUser currentUser, IEnumerable<IModelContributor> contributors)
    : CoworkeeDbContext(options, currentUser, contributors);

internal sealed class ParcelModel : IModelContributor
{
    public void Apply(ModelBuilder modelBuilder) => modelBuilder.Entity<Parcel>(parcel =>
    {
        parcel.ToTable("Parcels");
        modelBuilder.Entity<Crate>(crate => crate.ToTable("Crates"));
        modelBuilder.Entity<Drum>(drum => drum.ToTable("Drums"));
        modelBuilder.Entity<Keg>(keg => keg.ToTable("Kegs"));
        modelBuilder.Entity<Pallet>(pallet =>
        {
            pallet.ToTable("Pallets");
            pallet.HasMany(p => p.Parcels).WithOne().HasForeignKey(p => p.PalletId);
        });
        parcel.Property(p => p.Weight).HasPrecision(18, 2);
        parcel.Property(p => p.Cost).HasPrecision(18, 2);
    });
}

internal sealed class ParcelPermissionDefinitions : IPermissionDefinitionContributor
{
    public void Define(PermissionDefinitionContext context) =>
        context.Group("Parcels", "Parcels").Add(ParcelPermissions.View, "View parcels").Add(ParcelPermissions.Costs, "See costs").Add(ParcelPermissions.Restricted, "See restricted parcels")
            .Add(ParcelPermissions.Pallets, "View pallets");
}

/// <summary>Restricted parcels are for users with Parcels.Restricted only.</summary>
internal sealed class ParcelRowFilter(IPermissionChecker permissions) : IODataEntityFilter<Parcel>
{
    public async Task<IQueryable<Parcel>> ApplyAsync(IQueryable<Parcel> query, CancellationToken cancellationToken) =>
        await permissions.IsGrantedAsync(ParcelPermissions.Restricted, cancellationToken) ? query : query.Where(p => !p.Restricted);
}

[DependsOn(typeof(CoworkeeAlertsModule), typeof(CoworkeeNotificationsModule), typeof(CoworkeeIdentityModule))]
public sealed class TestAlertsModule : CoworkeeModule
{
    public override void ConfigureServices(ModuleServiceContext context)
    {
        context.Services.AddSingleton<IModelContributor, ParcelModel>();
        context.Services.AddSingleton<IPermissionDefinitionContributor, ParcelPermissionDefinitions>();
        context.Services.AddODataEntity<Parcel>("Parcels", ParcelPermissions.View, o => o.Hide(p => p.Notes).HideUnless(p => p.Cost, ParcelPermissions.Costs));
        context.Services.AddScoped<IODataEntityFilter<Parcel>, ParcelRowFilter>();
        context.Services.AddODataEntity<Crate>("Crates", ParcelPermissions.View);
        context.Services.AddScoped<IODataEntityFilter<Crate>, BrokenCrateFilter>();
        context.Services.AddODataEntity<Pallet>("Pallets", ParcelPermissions.Pallets);
        context.Services.AddCoworkeeAlerts(alerts => alerts.AddAllEntities());
        context.Services.AddCoworkeeDbContext<AlertsTestDbContext>((provider, options) =>
            options.UseCoworkeeDatabase(provider.GetRequiredService<IConfiguration>(), "test").AddInterceptors(provider.GetRequiredService<CommandLog>()));
    }
}

/// <summary>Rows whose every read fails, like a set whose query times out.</summary>
public sealed class Crate : Entity, IMultiTenant
{
    public Guid TenantId { get; set; }

    public required string Name { get; set; }

    public DateTimeOffset? Eta { get; set; }
}

internal sealed class BrokenCrateFilter : IODataEntityFilter<Crate>
{
    public Task<IQueryable<Crate>> ApplyAsync(IQueryable<Crate> query, CancellationToken cancellationToken) => throw new InvalidOperationException("The crates are out of order.");
}

/// <summary>Mapped, but no set of the app's code: a test adds the set <c>Drums</c> while the app runs (RuntimeSetTests).</summary>
public sealed class Drum : Entity, IMultiTenant
{
    public Guid TenantId { get; set; }

    public required string Name { get; set; }

    public DateTimeOffset? Eta { get; set; }
}

/// <summary>Mapped, no set of the app's code and no Eta: the type a test gives the set <c>Drums</c> in place of <see cref="Drum"/>.</summary>
public sealed class Keg : Entity, IMultiTenant
{
    public Guid TenantId { get; set; }

    public required string Name { get; set; }
}

/// <summary>Rows with a collection of parcels, readable with another permission than the parcels.</summary>
public sealed class Pallet : Entity, IMultiTenant
{
    public Guid TenantId { get; set; }

    public required string Name { get; set; }

    public List<Parcel> Parcels { get; set; } = [];
}

/// <summary>The alert jobs queued by the app, run by the test as the user and tenant that queued them.</summary>
public sealed class JobQueue
{
    private readonly ConcurrentQueue<(Guid? UserId, Guid? TenantId, Func<IServiceProvider, Task> Run)> _jobs = new();

    public int Count => _jobs.Count;

    public void Add(Guid? userId, Guid? tenantId, Func<IServiceProvider, Task> run) => _jobs.Enqueue((userId, tenantId, run));

    /// <summary>Runs the queued jobs; whether there were any.</summary>
    public async Task<bool> RunAsync(IServiceProvider services)
    {
        var ran = false;
        while (_jobs.TryDequeue(out var job))
        {
            ran = true;
            using var actor = CurrentUserScope.Begin(new ImpersonatedUser(job.UserId, job.TenantId));
            await using var scope = services.CreateAsyncScope();
            await job.Run(scope.ServiceProvider);
        }

        return ran;
    }

    public void Clear() => _jobs.Clear();
}

internal sealed class QueuedJobs(JobQueue queue, ICurrentUser currentUser) : IBackgroundJobs
{
    public string Enqueue<TJob, TArgs>(TArgs args, string queueName = "default")
        where TJob : IBackgroundJob<TArgs> => Schedule<TJob, TArgs>(args, TimeSpan.Zero, queueName);

    public string Schedule<TJob, TArgs>(TArgs args, TimeSpan delay, string queueName = "default")
        where TJob : IBackgroundJob<TArgs>
    {
        // only the alerts' own jobs: mails and the like have no server here
        if (typeof(TJob) == typeof(AlertSignalJob))
        {
            queue.Add(currentUser.UserId, currentUser.TenantId, services => ActivatorUtilities.GetServiceOrCreateInstance<TJob>(services).ExecuteAsync(args, CancellationToken.None));
        }

        return Guid.NewGuid().ToString();
    }
}

/// <summary>Every SQL command the app sends.</summary>
public sealed class CommandLog : DbCommandInterceptor
{
    public ConcurrentQueue<string> Texts { get; } = new();

    public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
        DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
    {
        Texts.Enqueue(command.CommandText);
        return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
    }

    public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
        DbCommand command, CommandEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        Texts.Enqueue(command.CommandText);
        return base.NonQueryExecutingAsync(command, eventData, result, cancellationToken);
    }

    public override ValueTask<InterceptionResult<object>> ScalarExecutingAsync(
        DbCommand command, CommandEventData eventData, InterceptionResult<object> result, CancellationToken cancellationToken = default)
    {
        Texts.Enqueue(command.CommandText);
        return base.ScalarExecutingAsync(command, eventData, result, cancellationToken);
    }
}
