using System.Net.Http.Json;
using Coworkee.Application.Authorization;
using Coworkee.AspNetCore;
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
        var processor = App.Services.GetRequiredService<OutboxProcessor<AlertsTestDbContext>>();
        while (await processor.ProcessBatchAsync(50, CancellationToken.None) > 0)
        {
        }
    }
}

public static class ParcelPermissions
{
    public const string View = "Parcels.View";
    public const string Costs = "Parcels.Costs";
    public const string Restricted = "Parcels.Restricted";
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
}

public sealed class AlertsTestDbContext(DbContextOptions<AlertsTestDbContext> options, ICurrentUser currentUser, IEnumerable<IModelContributor> contributors)
    : CoworkeeDbContext(options, currentUser, contributors);

internal sealed class ParcelModel : IModelContributor
{
    public void Apply(ModelBuilder modelBuilder) => modelBuilder.Entity<Parcel>(parcel =>
    {
        parcel.ToTable("Parcels");
        parcel.Property(p => p.Weight).HasPrecision(18, 2);
        parcel.Property(p => p.Cost).HasPrecision(18, 2);
    });
}

internal sealed class ParcelPermissionDefinitions : IPermissionDefinitionContributor
{
    public void Define(PermissionDefinitionContext context) =>
        context.Group("Parcels", "Parcels").Add(ParcelPermissions.View, "View parcels").Add(ParcelPermissions.Costs, "See costs").Add(ParcelPermissions.Restricted, "See restricted parcels");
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
        context.Services.AddCoworkeeAlerts(alerts => alerts.AddAllEntities());
        context.Services.AddCoworkeeDbContext<AlertsTestDbContext>((provider, options) =>
            options.UseCoworkeeDatabase(provider.GetRequiredService<IConfiguration>(), "test"));
    }
}
