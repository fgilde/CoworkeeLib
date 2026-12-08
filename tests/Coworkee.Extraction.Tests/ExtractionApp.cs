using System.Collections.Concurrent;
using System.ComponentModel.DataAnnotations;
using System.Net.Http.Json;
using System.Text;
using Coworkee.Application.Ai;
using Coworkee.Application.Authorization;
using Coworkee.Application.Messaging;
using Coworkee.AspNetCore;
using Coworkee.BackgroundJobs;
using Coworkee.Contracts.Identity;
using Coworkee.Core.Modularity;
using Coworkee.Core.Results;
using Coworkee.Core.Security;
using Coworkee.Domain;
using Coworkee.Identity;
using Coworkee.Identity.Setup;
using Coworkee.Infrastructure.Outbox;
using Coworkee.Infrastructure.Persistence;
using Coworkee.OData;
using Coworkee.Testing;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

[assembly: AssemblyFixture(typeof(Coworkee.Extraction.Tests.ExtractionApp))]
[assembly: CollectionBehavior(CollectionBehavior.CollectionPerAssembly)]

namespace Coworkee.Extraction.Tests;

/// <summary>An app with the extraction module, a fake AI, memos as a source kind of its own, parcels to import, and the outbox and jobs run by the test.</summary>
public sealed class ExtractionApp : DatabaseFixture
{
    protected override string[] SchemasToExclude => ["hangfire"];

    public WebApplication App { get; private set; } = null!;

    public FakeStructuredAi Ai { get; } = new();

    public Memos Memos { get; } = new();

    public JobQueue Jobs { get; } = new();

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
        builder.Configuration["Coworkee:Extraction:PagesPerChunk"] = "1";
        builder.AddCoworkee<TestExtractionModule>();
        builder.Services.AddTestAuthentication();
        builder.Services.AddSingleton<OutboxProcessor<ExtractionTestDbContext>>();
        builder.Services.AddSingleton<IAiStructuredGenerator>(Ai);
        builder.Services.AddSingleton(Memos);
        builder.Services.AddSingleton(Jobs);
        builder.Services.AddScoped<IBackgroundJobs, QueuedJobs>();
        App = builder.Build();
        await using (var scope = App.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<ExtractionTestDbContext>().Database.EnsureCreatedAsync();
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
        Ai.Reset();
        Memos.Clear();
        var response = await App.GetTestClient().PostAsJsonAsync("/api/v1/setup/complete",
            new CompleteSetupRequest("token", "Acme", "admin@acme.test", "Admin#12345", "Ada", "Admin"));
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<SetupResultDto>())!;
    }

    public HttpClient As(Guid userId, Guid tenantId) => App.GetTestClient().AsUser(userId, tenantId);

    public async Task<T> WithServicesAsync<T>(Guid? userId, Guid? tenantId, Func<IServiceProvider, Task<T>> action)
    {
        using var actor = CurrentUserScope.Begin(new ImpersonatedUser(userId, tenantId));
        await using var scope = App.Services.CreateAsyncScope();
        return await action(scope.ServiceProvider);
    }

    /// <summary>Processes the outbox and runs the jobs it queued until nothing is left.</summary>
    public async Task SettleAsync()
    {
        var processor = App.Services.GetRequiredService<OutboxProcessor<ExtractionTestDbContext>>();
        do
        {
            while (await processor.ProcessBatchAsync(50, CancellationToken.None) > 0)
            {
            }
        }
        while (await Jobs.RunAsync(App.Services));
    }
}

public static class MemoPermissions
{
    public const string View = "Memos.View";
    public const string Secret = "Memos.Secret";
}

/// <summary>Text documents per tenant, some secret: the source kind "memo" of the tests.</summary>
public sealed class Memos
{
    private readonly ConcurrentDictionary<(Guid Tenant, string Id), (string Text, bool Secret)> _memos = new();

    public void Add(Guid tenantId, string id, string text, bool secret = false) => _memos[(tenantId, id)] = (text, secret);

    public void Clear() => _memos.Clear();

    internal (string Text, bool Secret)? Find(Guid? tenantId, string id) => tenantId is { } tenant && _memos.TryGetValue((tenant, id), out var memo) ? memo : null;
}

internal sealed class MemoSource(Memos memos, ICurrentUser user, IPermissionChecker permissions) : IDocumentSourceResolver
{
    public async Task<Result<DocumentContent>> OpenAsync(string id, CancellationToken cancellationToken) =>
        memos.Find(user.TenantId, id) is { } memo && await permissions.IsGrantedAsync(MemoPermissions.View, cancellationToken)
        && (!memo.Secret || await permissions.IsGrantedAsync(MemoPermissions.Secret, cancellationToken))
            ? new DocumentContent($"{id}.txt", "text/plain", Encoding.UTF8.GetBytes(memo.Text))
            : Error.NotFound("memo.not_found", "No such memo.");
}

public sealed class Parcel : Entity, IMultiTenant
{
    public Guid TenantId { get; set; }

    public required string Name { get; set; }

    public decimal Weight { get; set; }

    public DateOnly? DueOn { get; set; }

    public Guid? BrandId { get; set; }

    public Brand? Brand { get; set; }
}

public sealed class Brand : Entity, IMultiTenant
{
    public Guid TenantId { get; set; }

    public required string Name { get; set; }
}

public sealed record ParcelRow([property: Required] string Name, decimal Weight, DateOnly? DueOn, Guid? BrandId);

public sealed record AddParcelCommand(ParcelRow Row) : ICommand<Result<Guid>>;

internal sealed class AddParcelHandler(CoworkeeDbContext db) : IHandler<AddParcelCommand, Result<Guid>>
{
    public Task<Result<Guid>> HandleAsync(AddParcelCommand command, CancellationToken cancellationToken)
    {
        var parcel = new Parcel { Name = command.Row.Name, Weight = command.Row.Weight, DueOn = command.Row.DueOn, BrandId = command.Row.BrandId };
        db.Add(parcel);
        return Task.FromResult<Result<Guid>>(parcel.Id);
    }
}

public sealed class ExtractionTestDbContext(DbContextOptions<ExtractionTestDbContext> options, ICurrentUser currentUser, IEnumerable<IModelContributor> contributors)
    : CoworkeeDbContext(options, currentUser, contributors);

internal sealed class ParcelModel : IModelContributor
{
    public void Apply(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Brand>(brand => brand.ToTable("Brands"));
        modelBuilder.Entity<Parcel>(parcel =>
        {
            parcel.ToTable("Parcels");
            parcel.Property(p => p.Weight).HasPrecision(18, 2);
        });
    }
}

internal sealed class TestPermissions : IPermissionDefinitionContributor
{
    public void Define(PermissionDefinitionContext context) =>
        context.Group("Memos", "Memos").Add(MemoPermissions.View, "Read memos").Add(MemoPermissions.Secret, "Read secret memos").Add("Parcels.View", "View parcels");
}

/// <summary>An invoice of the schema tests and the panel.</summary>
public sealed class Invoice
{
    [Display(Name = "Invoice number")]
    [Contracts.Extraction.ExtractionHint(Aliases = ["Inv. no."], Examples = ["RE-2026-0042"])]
    public required string Number { get; set; }

    [System.ComponentModel.Description("The day the invoice was written.")]
    public DateOnly? Date { get; set; }

    [DataType(DataType.Currency)]
    public decimal Total { get; set; }

    public InvoiceKind Kind { get; set; }

    public List<InvoiceLine> Lines { get; set; } = [];
}

public enum InvoiceKind
{
    Invoice,
    CreditNote,
}

public sealed class InvoiceLine
{
    public string? Text { get; set; }

    public decimal Amount { get; set; }
}

[DependsOn(typeof(CoworkeeExtractionModule), typeof(CoworkeeIdentityModule))]
public sealed class TestExtractionModule : CoworkeeModule
{
    public override void ConfigureServices(ModuleServiceContext context)
    {
        context.Services.AddSingleton<IModelContributor, ParcelModel>();
        context.Services.AddSingleton<IPermissionDefinitionContributor, TestPermissions>();
        context.Services.AddMessagingFromAssembly(typeof(TestExtractionModule).Assembly);
        context.Services.AddODataEntity<Brand>("Brands", "Parcels.View");
        context.Services.AddODataEntity<Parcel>("Parcels", "Parcels.View");
        context.Services.AddODataImport<ParcelRow, Result<Guid>>("Parcels", row => new AddParcelCommand(row));
        context.Services.AddDocumentSource<MemoSource>("memo");
        context.Services.AddDocumentExtraction(e => e.AddSchema(Contracts.Extraction.ExtractionSchema.For<Invoice>("invoice")));
        context.Services.AddCoworkeeDbContext<ExtractionTestDbContext>((provider, options) =>
            options.UseCoworkeeDatabase(provider.GetRequiredService<IConfiguration>(), "test"));
    }
}

/// <summary>The jobs queued by the app (extractions, imports), run by the test as the user and tenant that queued them.</summary>
public sealed class JobQueue
{
    private readonly ConcurrentQueue<(Guid? UserId, Guid? TenantId, Func<IServiceProvider, Task> Run)> _jobs = new();

    public int Count => _jobs.Count;

    public void Add(Guid? userId, Guid? tenantId, Func<IServiceProvider, Task> run) => _jobs.Enqueue((userId, tenantId, run));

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
        queue.Add(currentUser.UserId, currentUser.TenantId, services => ActivatorUtilities.GetServiceOrCreateInstance<TJob>(services).ExecuteAsync(args, CancellationToken.None));
        return Guid.NewGuid().ToString();
    }
}
