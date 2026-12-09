using System.Collections.Concurrent;
using System.Net.Http.Json;
using Coworkee.AspNetCore;
using Coworkee.Contracts.Identity;
using Coworkee.OData;
using Coworkee.Contracts.Realtime;
using Coworkee.Core.Modularity;
using Coworkee.Core.Security;
using Coworkee.Identity.Domain;
using Coworkee.Identity.Setup;
using Coworkee.Infrastructure.Persistence;
using Coworkee.Testing;
using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

[assembly: AssemblyFixture(typeof(Coworkee.Pdf.Tests.PdfApp))]
[assembly: CollectionBehavior(CollectionBehavior.CollectionPerAssembly)]

namespace Coworkee.Pdf.Tests;

/// <summary>An app with the Pdf module and a real Gotenberg, started with the arguments the app host gives it (no remote resources).</summary>
public sealed class PdfApp : DatabaseFixture
{
    public const string GotenbergImage = "gotenberg/gotenberg:8.40.0";

    private IContainer _gotenberg = null!;

    public WebApplication App { get; private set; } = null!;

    public string GotenbergUrl { get; private set; } = string.Empty;

    public override async ValueTask InitializeAsync()
    {
        _gotenberg = new ContainerBuilder(GotenbergImage)
            .WithName($"pdf-gotenberg-test-{Guid.NewGuid():N}"[..32])
            .WithCommand("gotenberg", "--chromium-deny-list=^(?!file:///tmp/).*")
            .WithPortBinding(3000, true)
            .WithWaitStrategy(Wait.ForUnixContainer().UntilHttpRequestIsSucceeded(r => r.ForPort(3000).ForPath("/health")))
            .Build();
        await Task.WhenAll(base.InitializeAsync().AsTask(), _gotenberg.StartAsync());
        GotenbergUrl = $"http://{_gotenberg.Hostname}:{_gotenberg.GetMappedPublicPort(3000)}";

        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Configuration["Coworkee:SetupToken"] = "token";
        builder.Configuration["ConnectionStrings:test"] = ConnectionString;
        builder.Configuration["ConnectionStrings:gotenberg"] = GotenbergUrl;
        builder.Configuration["Coworkee:Jobs:ConnectionStringName"] = "test";
        builder.Configuration["Coworkee:Jobs:RunServer"] = "false";
        builder.Configuration["Coworkee:Database:Provider"] = Provider;
        builder.Configuration["Coworkee:Pdf:MaxListRows"] = "50";
        builder.Configuration["Coworkee:Pdf:MaxBulkDocuments"] = "3";
        builder.AddCoworkee<TestPdfModule>();
        builder.Services.AddTestAuthentication();
        builder.Services.AddSingleton<Coworkee.Application.Localization.ITextTranslator, GermanYes>();
        App = builder.Build();
        await using (var scope = App.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<PdfTestDbContext>().Database.EnsureCreatedAsync();
        }

        App.UseCoworkee();
        await App.StartAsync();
    }

    public override async ValueTask DisposeAsync()
    {
        await App.DisposeAsync();
        await _gotenberg.DisposeAsync();
        await base.DisposeAsync();
    }

    public async Task<SetupResultDto> SetupAsync()
    {
        await ResetAsync();
        App.Services.GetRequiredService<SystemStateCache>().Reset();
        var response = await App.GetTestClient().PostAsJsonAsync("/api/v1/setup/complete",
            new CompleteSetupRequest("token", "Acme", "admin@acme.test", "Admin#12345", "Ada", "Admin"));
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<SetupResultDto>())!;
    }

    public HttpClient As(Guid userId, Guid tenantId) => App.GetTestClient().AsUser(userId, tenantId);

    public async Task<T> InScopeAsync<T>(ICurrentUser actor, Func<IServiceProvider, Task<T>> action)
    {
        using var scope = CurrentUserScope.Begin(actor);
        await using var services = App.Services.CreateAsyncScope();
        return await action(services.ServiceProvider);
    }

    /// <summary>A second tenant with an admin, made in the database like the tenants module would.</summary>
    public Task<(Guid UserId, Guid TenantId)> CreateTenantAdminAsync() => InScopeAsync(new ImpersonatedUser(null, null), async services =>
    {
        var db = services.GetRequiredService<PdfTestDbContext>();
        var tenant = new Tenant { Name = "Other", Identifier = "other-" + Guid.NewGuid().ToString("N")[..8] };
        var email = $"admin-{Guid.NewGuid():N}@other.test";
        var user = new User { TenantId = tenant.Id, UserName = email, NormalizedUserName = email.ToUpperInvariant(), Email = email, NormalizedEmail = email.ToUpperInvariant() };
        var adminRole = await db.Set<Role>().Where(r => r.IsSystem && r.Name == SystemRoles.Admin).Select(r => r.Id).SingleAsync();
        db.AddRange(tenant, user, new IdentityUserRole<Guid> { UserId = user.Id, RoleId = adminRole });
        await db.SaveChangesAsync();
        return (user.Id, tenant.Id);
    });

    /// <summary>A user of the tenant without roles, with the <paramref name="permissions"/> granted to him.</summary>
    public Task<Guid> CreateUserAsync(Guid tenantId, params string[] permissions) => InScopeAsync(new ImpersonatedUser(null, null), async services =>
    {
        var db = services.GetRequiredService<PdfTestDbContext>();
        var email = $"user-{Guid.NewGuid():N}@acme.test";
        var user = new User { TenantId = tenantId, UserName = email, NormalizedUserName = email.ToUpperInvariant(), Email = email, NormalizedEmail = email.ToUpperInvariant() };
        db.Add(user);
        db.AddRange(permissions.Select(name => new PermissionGrant { TenantId = null, Name = name, ProviderType = PermissionProviderType.User, ProviderKey = user.Id }));
        await db.SaveChangesAsync();
        return user.Id;
    });

    /// <summary>A parcel of the tenant, saved as its admin would.</summary>
    public Task<Guid> AddParcelAsync(Guid tenantId, string name, string? secret = "s3cret", string? note = "internal-note", bool fragile = true) =>
        InScopeAsync(new ImpersonatedUser(null, tenantId), async services =>
    {
        var db = services.GetRequiredService<PdfTestDbContext>();
        var parcel = new Parcel { Name = name, Secret = secret, InternalNote = note, Weight = 12.5m, Fragile = fragile };
        db.Add(parcel);
        await db.SaveChangesAsync();
        return parcel.Id;
    });

    public async Task<(HubConnection Connection, ConcurrentQueue<RealtimeEnvelope> Events)> ConnectAsync(Guid userId, Guid tenantId, string topic)
    {
        var server = App.GetTestServer();
        var connection = new HubConnectionBuilder()
            .WithUrl(new Uri(server.BaseAddress, "hubs/realtime"), options =>
            {
                options.HttpMessageHandlerFactory = _ => server.CreateHandler();
                options.Transports = HttpTransportType.LongPolling;
                options.Headers["Authorization"] = $"{TestAuthHandler.SchemeName} {userId};{tenantId}";
            })
            .Build();
        var events = new ConcurrentQueue<RealtimeEnvelope>();
        connection.On<RealtimeEnvelope>(RealtimeHubMethods.OnEvent, events.Enqueue);
        await connection.StartAsync();
        await connection.InvokeAsync(RealtimeHubMethods.Subscribe, topic);
        return (connection, events);
    }
}

public sealed class PdfTestDbContext(DbContextOptions<PdfTestDbContext> options, ICurrentUser currentUser, IEnumerable<IModelContributor> contributors)
    : CoworkeeDbContext(options, currentUser, contributors);

/// <summary>A set of the app: one hidden and one protected field, a row filter that hides parcels named "Hidden".</summary>
public sealed class Parcel : Coworkee.Domain.AuditedEntity, Coworkee.Domain.IMultiTenant
{
    public const string View = "Parcels.View";
    public const string Secrets = "Parcels.Secrets";

    public required string Name { get; set; }

    public string? Secret { get; set; }

    public string? InternalNote { get; set; }

    public decimal Weight { get; set; }

    public bool Fragile { get; set; }

    public Guid TenantId { get; set; }
}

/// <summary>A set that switched documents off.</summary>
public sealed class Crate : Coworkee.Domain.AuditedEntity, Coworkee.Domain.IMultiTenant
{
    public required string Name { get; set; }

    public Guid TenantId { get; set; }
}

internal sealed class HideParcels : Coworkee.OData.IODataEntityFilter<Parcel>
{
    public Task<IQueryable<Parcel>> ApplyAsync(IQueryable<Parcel> query, CancellationToken cancellationToken) => Task.FromResult(query.Where(p => p.Name != "Hidden"));
}

internal sealed class ParcelModel : IModelContributor
{
    public void Apply(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Parcel>(parcel => parcel.ToTable("Parcels"));
        modelBuilder.Entity<Crate>(crate => crate.ToTable("Crates"));
    }
}

internal sealed class ParcelPermissions : Coworkee.Application.Authorization.IPermissionDefinitionContributor
{
    public void Define(Coworkee.Application.Authorization.PermissionDefinitionContext context) =>
        context.Group("Parcels", "Parcels").Add(Parcel.View, "View parcels").Add(Parcel.Secrets, "See parcel secrets");
}

/// <summary>An app template of one set: a label for parcels.</summary>
public sealed class ParcelTemplates : IPdfTemplateContributor
{
    public const string Key = "Parcels.Label";

    public void Define(PdfTemplateContext context) => context.Add(new PdfTemplateDefinition(Key, "Parcel label", Contracts.Pdf.PdfTemplateKind.Document,
        new PdfTemplateContent("<h1>{{ record.name }}</h1><p>{{ record.weight }} kg</p>"), RecordModel.Sample()) { EntitySet = "Parcels" });
}

/// <summary>An app template next to the library's: a document with its own model.</summary>
public sealed class InvoiceTemplates : IPdfTemplateContributor
{
    public const string Key = "Sales.Invoice";

    public void Define(PdfTemplateContext context) => context.Add(new PdfTemplateDefinition(Key, "Invoice", Contracts.Pdf.PdfTemplateKind.Document,
        new PdfTemplateContent("<h1>Invoice {{ number }}</h1><p>{{ customer.name }}</p>", Footer: "<span class=\"pageNumber\"></span>"),
        new { number = "INV-1", customer = new { name = "Ada & Co" } }));
}

[DependsOn(typeof(CoworkeePdfModule), typeof(Coworkee.Identity.CoworkeeIdentityModule))]
public sealed class TestPdfModule : CoworkeeModule
{
    public override void ConfigureServices(ModuleServiceContext context)
    {
        context.Services.AddSingleton<IPdfTemplateContributor, InvoiceTemplates>();
        context.Services.AddSingleton<IPdfTemplateContributor, ParcelTemplates>();
        context.Services.AddSingleton<IModelContributor, ParcelModel>();
        context.Services.AddSingleton<Coworkee.Application.Authorization.IPermissionDefinitionContributor, ParcelPermissions>();
        context.Services.AddODataEntity<Parcel>("Parcels", Parcel.View, o => o.Hide(p => p.InternalNote).HideUnless(p => p.Secret, Parcel.Secrets));
        context.Services.AddScoped<Coworkee.OData.IODataEntityFilter<Parcel>, HideParcels>();
        context.Services.AddODataEntity<Crate>("Crates", Parcel.View, o => o.WithoutDocuments());
        context.Services.AddCoworkeeDbContext<PdfTestDbContext>((provider, options) =>
            options.UseCoworkeeDatabase(provider.GetRequiredService<IConfiguration>(), "test"));
    }
}

/// <summary>A translation for the tests of documents in the reader's language: "Yes" is "Ja" in German.</summary>
internal sealed class GermanYes : Coworkee.Application.Localization.ITextTranslator
{
    public string? Translate(string text, System.Globalization.CultureInfo culture) =>
        text == "Yes" && culture.TwoLetterISOLanguageName == "de" ? "Ja" : null;
}
