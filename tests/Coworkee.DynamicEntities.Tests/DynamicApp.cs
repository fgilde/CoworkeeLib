using System.Net.Http.Json;
using Coworkee.AspNetCore;
using Coworkee.Contracts.Configuration;
using Coworkee.Contracts.Identity;
using Coworkee.Core.Modularity;
using Coworkee.Core.Security;
using Coworkee.Identity;
using Coworkee.Identity.Setup;
using Coworkee.Infrastructure.Persistence;
using Coworkee.Testing;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

[assembly: AssemblyFixture(typeof(Coworkee.DynamicEntities.Tests.DynamicApp))]
[assembly: CollectionBehavior(CollectionBehavior.CollectionPerAssembly)]

namespace Coworkee.DynamicEntities.Tests;

/// <summary>An app with the dynamic entities module on a real database. <see cref="SetupAsync"/> empties it, drops the tables of the records and leaves generation 0.</summary>
public sealed class DynamicApp : DatabaseFixture
{
    private readonly string _blobs = Path.Combine(Path.GetTempPath(), $"coworkee-dynamic-{Guid.NewGuid():N}");

    public WebApplication App { get; private set; } = null!;

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        // the shared app follows no generation in the background: its tests work with snapshots of their own
        App = Build(builder => builder.Configuration["Coworkee:DynamicEntities:PollSeconds"] = "0");
        await using (var scope = App.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<DynamicTestDbContext>().Database.EnsureCreatedAsync();
        }

        // Hangfire's storage may try the database before it exists; SqlClient's pool then answers every connection with that failure for a while
        Microsoft.Data.SqlClient.SqlConnection.ClearAllPools();
        App.UseCoworkee();
        await App.StartAsync();
    }

    /// <summary>A second host on the same database; the caller disposes it.</summary>
    public async Task<WebApplication> StartAnotherAsync(Action<WebApplicationBuilder>? configure = null)
    {
        var app = Build(configure ?? (_ => { }));
        app.UseCoworkee();
        await app.StartAsync();
        return app;
    }

    private WebApplication Build(Action<WebApplicationBuilder>? configure = null)
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Configuration["Coworkee:SetupToken"] = "token";
        builder.Configuration["Coworkee:Storage:FileSystem:Root"] = _blobs;
        builder.Configuration["ConnectionStrings:test"] = ConnectionString;
        builder.Configuration["Coworkee:Jobs:ConnectionStringName"] = "test";
        builder.Configuration["Coworkee:Jobs:RunServer"] = "false";
        builder.Configuration["Coworkee:Database:Provider"] = Provider;
        builder.AddCoworkee<TestDynamicModule>();
        builder.Services.AddTestAuthentication();
        // the tests start many apps in one process, each with its own service provider of EF for its dynamic contexts: EF counts them per
        // process and would refuse the twenty-first. That the contexts of one host share one is asserted by itself (DynamicContextTests)
        builder.Services.AddSingleton(new Coworkee.DynamicEntities.Persistence.DynamicContextTuning(
            options => options.ConfigureWarnings(w => w.Ignore(Microsoft.EntityFrameworkCore.Diagnostics.CoreEventId.ManyServiceProvidersCreatedWarning))));
        configure?.Invoke(builder);
        return builder.Build();
    }

    public override async ValueTask DisposeAsync()
    {
        await App.DisposeAsync();
        await base.DisposeAsync();
        if (Directory.Exists(_blobs))
        {
            Directory.Delete(_blobs, recursive: true);
        }
    }

    public async Task<SetupResultDto> SetupAsync()
    {
        // before the reset: it remembers the tables it saw first, and the tables of the records come and go
        await DropRecordTablesAsync();
        await ResetAsync();
        App.Services.GetRequiredService<SystemStateCache>().Reset();
        var response = await App.GetTestClient().PostAsJsonAsync("/api/v1/setup/complete",
            new CompleteSetupRequest("token", "Acme", "admin@acme.test", "Admin#12345", "Ada", "Admin"));
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<SetupResultDto>())!;
    }

    public HttpClient As(Guid userId, Guid tenantId) => App.GetTestClient().AsUser(userId, tenantId);

    public async Task<T> WithDbAsync<T>(Func<CoworkeeDbContext, Task<T>> action)
    {
        using var actor = CurrentUserScope.Begin(new ImpersonatedUser(null, null));
        await using var scope = App.Services.CreateAsyncScope();
        return await action(scope.ServiceProvider.GetRequiredService<CoworkeeDbContext>());
    }

    /// <summary>The name of a record table as the provider has it: <c>dyn.Moves</c>, on SQLite <c>dyn_Moves</c>.</summary>
    public string RecordTable(string entitySet) => Provider == DatabaseProviders.Sqlite ? $"\"dyn_{entitySet}\"" : $"dyn.\"{entitySet}\"";

    private Task<int> DropRecordTablesAsync() => WithDbAsync(db => Provider switch
    {
        DatabaseProviders.SqlServer => db.Database.ExecuteSqlRawAsync("""
            DECLARE @sql nvarchar(max) = N'';
            SELECT @sql += N'ALTER TABLE [dyn].' + QUOTENAME(t.name) + N' DROP CONSTRAINT ' + QUOTENAME(f.name) + N';'
            FROM sys.foreign_keys f JOIN sys.tables t ON f.parent_object_id = t.object_id JOIN sys.schemas s ON t.schema_id = s.schema_id WHERE s.name = N'dyn';
            SELECT @sql += N'DROP TABLE [dyn].' + QUOTENAME(t.name) + N';'
            FROM sys.tables t JOIN sys.schemas s ON t.schema_id = s.schema_id WHERE s.name = N'dyn';
            EXEC sp_executesql @sql;
            """),
        DatabaseProviders.Sqlite => DropSqliteAsync(db),
        _ => db.Database.ExecuteSqlRawAsync("DROP SCHEMA IF EXISTS dyn CASCADE"),
    });

    private static async Task<int> DropSqliteAsync(CoworkeeDbContext db)
    {
        var tables = await db.Database.SqlQueryRaw<string>("SELECT name AS \"Value\" FROM sqlite_master WHERE type = 'table' AND name LIKE 'dyn\\_%' ESCAPE '\\'").ToListAsync();
        await db.Database.ExecuteSqlRawAsync("PRAGMA foreign_keys = OFF;" + string.Concat(tables.Select(t => $"DROP TABLE \"{t}\";")) + "PRAGMA foreign_keys = ON;");
        return tables.Count;
    }
}

public sealed class DynamicTestDbContext(DbContextOptions<DynamicTestDbContext> options, ICurrentUser currentUser, IEnumerable<IModelContributor> contributors)
    : CoworkeeDbContext(options, currentUser, contributors);

// with the consumers that list the sets by themselves: a save of a record passes their sinks (webhooks, alerts); documents of records (PDF);
// the extraction behind the import from documents
[DependsOn(typeof(CoworkeeDynamicEntitiesModule), typeof(CoworkeeIdentityModule), typeof(Webhooks.CoworkeeWebhooksModule), typeof(Alerts.CoworkeeAlertsModule),
    typeof(Reporting.CoworkeeReportingModule), typeof(Pdf.CoworkeePdfModule), typeof(Extraction.CoworkeeExtractionModule), typeof(ExternalApis.CoworkeeExternalApisModule))]
public sealed class TestDynamicModule : CoworkeeModule
{
    public override void ConfigureServices(ModuleServiceContext context)
    {
        Webhooks.WebhookServiceCollectionExtensions.AddCoworkeeWebhooks(context.Services, webhooks => webhooks.AddAllEntities());
        Alerts.AlertServiceCollectionExtensions.AddCoworkeeAlerts(context.Services, alerts => alerts.AddAllEntities());
        Shipments.Add(context.Services);
        context.Services.AddCoworkeeDbContext<DynamicTestDbContext>((provider, options) =>
            options.UseCoworkeeDatabase(provider.GetRequiredService<IConfiguration>(), "test")
                // the tests start many apps in one process (StartAnotherAsync), each with its own EF service provider
                .ConfigureWarnings(w => w.Ignore(Microsoft.EntityFrameworkCore.Diagnostics.CoreEventId.ManyServiceProvidersCreatedWarning)));
    }
}
