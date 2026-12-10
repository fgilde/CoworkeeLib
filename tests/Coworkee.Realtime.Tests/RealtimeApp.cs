using System.Collections.Concurrent;
using System.Net.Http.Json;
using Coworkee.Application.Authorization;
using Coworkee.AspNetCore;
using Coworkee.Contracts.Identity;
using Coworkee.Contracts.Realtime;
using Coworkee.Core.Modularity;
using Coworkee.Core.Security;
using Coworkee.Domain;
using Coworkee.Identity;
using Coworkee.Identity.Domain;
using Coworkee.Identity.Setup;
using Coworkee.Infrastructure.Persistence;
using Coworkee.Realtime.Status;
using Coworkee.Testing;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

[assembly: AssemblyFixture(typeof(Coworkee.Realtime.Tests.RealtimeApp))]
[assembly: CollectionBehavior(CollectionBehavior.CollectionPerAssembly)]

namespace Coworkee.Realtime.Tests;

public sealed class RealtimeApp : DatabaseFixture
{
    public WebApplication App { get; private set; } = null!;

    /// <summary>The app's log lines, with the SQL of every command.</summary>
    public CapturedLogs Logs { get; } = new();

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        App = await StartInstanceAsync(null);
    }

    /// <summary>An instance of the app on the shared database, behind <paramref name="redis"/> when given.</summary>
    public async Task<WebApplication> StartInstanceAsync(string? redis, Dictionary<string, string?>? settings = null)
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Logging.AddProvider(Logs).AddFilter<CapturedLogs>("Microsoft.EntityFrameworkCore.Database.Command", LogLevel.Information);
        builder.Configuration.AddInMemoryCollection(settings ?? []);
        builder.Configuration["Coworkee:SetupToken"] = "token";
        builder.Configuration["ConnectionStrings:test"] = ConnectionString;
        builder.Configuration["ConnectionStrings:redis"] = redis;
        builder.Configuration["Coworkee:Database:Provider"] = Provider;
        builder.AddCoworkee<TestRealtimeModule>();
        builder.Services.AddTestAuthentication();
        var app = builder.Build();
        await using (var scope = app.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<RealtimeTestDbContext>().Database.EnsureCreatedAsync();
        }

        app.UseCoworkee();
        await app.StartAsync();
        return app;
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
        var response = await App.GetTestClient().PostAsJsonAsync("/api/v1/setup/complete",
            new CompleteSetupRequest("token", "Acme", "admin@acme.test", "Admin#12345", "Ada", "Admin"));
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<SetupResultDto>())!;
    }

    /// <param name="claims">further claims of the token, e.g. <c>sid=abc</c></param>
    public async Task<Listener> ConnectAsync(
        Guid userId, Guid tenantId, DateTimeOffset? expires = null, WebApplication? on = null, HttpTransportType transport = HttpTransportType.LongPolling, params string[] claims)
    {
        var server = (on ?? App).GetTestServer();
        var connection = new HubConnectionBuilder()
            .WithUrl(new Uri(server.BaseAddress, "hubs/realtime"), options =>
            {
                options.HttpMessageHandlerFactory = _ => server.CreateHandler();
                options.Transports = transport;
                options.Headers["Authorization"] = string.Join(';', [$"{TestAuthHandler.SchemeName} {userId}", tenantId.ToString(), $"{expires?.ToUnixTimeSeconds()}", .. claims]);
            })
            .Build();
        var listener = new Listener(connection);
        await connection.StartAsync();
        return listener;
    }

    public async Task<T> AsActorAsync<T>(Guid? userId, Guid? tenantId, Func<RealtimeTestDbContext, Task<T>> action)
    {
        using var actor = CurrentUserScope.Begin(new ImpersonatedUser(userId, tenantId));
        await using var scope = App.Services.CreateAsyncScope();
        return await action(scope.ServiceProvider.GetRequiredService<RealtimeTestDbContext>());
    }

    public Task<(Guid UserId, Guid TenantId)> CreateTenantAdminAsync() => AsActorAsync(null, null, async db =>
    {
        var tenant = new Tenant { Name = "Other", Identifier = "other-" + Guid.NewGuid().ToString("N")[..8] };
        var email = $"admin-{Guid.NewGuid():N}@other.test";
        var user = new User { TenantId = tenant.Id, UserName = email, NormalizedUserName = email.ToUpperInvariant(), Email = email, NormalizedEmail = email.ToUpperInvariant() };
        var adminRole = await db.Set<Role>().Where(r => r.IsSystem && r.Name == SystemRoles.Admin).Select(r => r.Id).SingleAsync();
        db.AddRange(tenant, user, new IdentityUserRole<Guid> { UserId = user.Id, RoleId = adminRole });
        await db.SaveChangesAsync();
        return (user.Id, tenant.Id);
    });
}

public sealed class Listener : IAsyncDisposable
{
    public Listener(HubConnection connection)
    {
        Connection = connection;
        connection.On<RealtimeEnvelope>(RealtimeHubMethods.OnEvent, Events.Enqueue);
    }

    public HubConnection Connection { get; }

    public ConcurrentQueue<RealtimeEnvelope> Events { get; } = new();

    public Task SubscribeAsync(string topic) => Connection.InvokeAsync(RealtimeHubMethods.Subscribe, topic);

    public async Task<RealtimeEnvelope> NextAsync(Func<RealtimeEnvelope, bool> match, TimeSpan? timeout = null)
    {
        var deadline = DateTime.UtcNow + (timeout ?? TimeSpan.FromSeconds(15));
        while (DateTime.UtcNow < deadline)
        {
            if (Events.FirstOrDefault(match) is { } found)
            {
                return found;
            }

            await Task.Delay(100);
        }

        throw new TimeoutException("No matching realtime event.");
    }

    public async ValueTask DisposeAsync() => await Connection.DisposeAsync();
}

[Realtime(Ticket.ViewPermission, ResourceType = "Ticket")]
public class Ticket : AggregateRoot, IMultiTenant
{
    public const string ViewPermission = "Test.Tickets.View";

    public required string Title { get; set; }

    public Guid TenantId { get; set; }
}

[Realtime(Ticket.ViewPermission)]
public sealed class Memo : AggregateRoot, IMultiTenant, ISoftDelete
{
    public required string Text { get; set; }

    public Guid TenantId { get; set; }

    public bool IsDeleted { get; set; }

    public DateTimeOffset? DeletedAt { get; set; }

    public Guid? DeletedBy { get; set; }
}

/// <summary>A row the app does not write (another system does, like the hub's shipments): no [Realtime], watched by its dates.</summary>
public sealed class Parcel : AggregateRoot
{
    public required string Code { get; set; }

    public DateTimeOffset CreatedUtc { get; set; }

    public DateTimeOffset? UpdatedUtc { get; set; }
}

/// <summary>Names its own topics.</summary>
public sealed class Board : AggregateRoot, IMultiTenant, IHasRealtimeTopics
{
    public required string Name { get; set; }

    public Guid TenantId { get; set; }

    public IEnumerable<string> RealtimeTopics => ["tenant:boards", $"tenant:board:{Name}"];
}

/// <summary>Announces itself with payload-free signals: on its organisation's topic, or on a global one.</summary>
public sealed class Rule : AggregateRoot, IMultiTenant, IHasRealtimeSignals
{
    public required string Secret { get; set; }

    public bool Everywhere { get; set; }

    public Guid TenantId { get; set; }

    public IEnumerable<string> RealtimeSignals => [Everywhere ? "global:rules" : "tenant:rules"];
}

/// <summary>Mapped to topics by <see cref="CrateTopics"/>, like the permission tables of the identity module.</summary>
public sealed class Crate : AggregateRoot
{
    public required string Label { get; set; }
}

internal sealed class CrateTopics : IRealtimeTopicMapper
{
    public IEnumerable<string> TopicsFor(object entity) => entity is Crate crate ? ["tenant:crates", $"tenant:crate:{crate.Label}", Contracts.Realtime.RealtimeTopics.TenantPermissions] : [];
}

public sealed class UrgentTicket : Ticket
{
    public int Priority { get; set; }
}

public sealed class RealtimeTestDbContext(DbContextOptions<RealtimeTestDbContext> options, ICurrentUser currentUser, IEnumerable<IModelContributor> contributors)
    : CoworkeeDbContext(options, currentUser, contributors);

internal sealed class TicketModel : IModelContributor, IPermissionDefinitionContributor
{
    public void Apply(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Ticket>().Property(t => t.Title).HasMaxLength(20);
        modelBuilder.Entity<UrgentTicket>();
        modelBuilder.Entity<Memo>();
        modelBuilder.Entity<Parcel>();
        modelBuilder.Entity<Board>();
        modelBuilder.Entity<Crate>();
        modelBuilder.Entity<Rule>();
    }

    public void Define(PermissionDefinitionContext context) => context.Group("Test", "Test").Add(Ticket.ViewPermission, "View tickets");
}

[DependsOn(typeof(CoworkeeRealtimeModule), typeof(CoworkeeIdentityModule))]
public sealed class TestRealtimeModule : CoworkeeModule
{
    public override void ConfigureServices(ModuleServiceContext context)
    {
        context.Services.AddSingleton<IRealtimeTopicMapper, CrateTopics>();
        context.Services.AddCoworkeeUserStatuses(s => s.Add("meeting", "In a meeting", "info", doNotDisturb: true));
        context.Services.AddSingleton<TicketModel>();
        context.Services.AddSingleton<IModelContributor>(sp => sp.GetRequiredService<TicketModel>());
        context.Services.AddSingleton<IPermissionDefinitionContributor>(sp => sp.GetRequiredService<TicketModel>());
        context.Services.AddCoworkeeDbContext<RealtimeTestDbContext>((provider, options) =>
            options.UseCoworkeeDatabase(provider.GetRequiredService<IConfiguration>(), "test"));
        context.Services.AddRealtimeWatch<Parcel>(Ticket.ViewPermission, watch => watch
            .CreatedAt(p => p.CreatedUtc)
            .ChangedAt(p => p.UpdatedUtc)
            .Every(TimeSpan.FromMilliseconds(200))
            .LookBack(TimeSpan.FromMinutes(1))
            .MaxEvents(3));
        context.Services.AddSingleton<TestWatchListener>();
        context.Services.AddSingleton<Coworkee.Realtime.Watch.IRealtimeWatchListener>(sp => sp.GetRequiredService<TestWatchListener>());

        // an app bridge to another hub: it decorates the publisher
        var publisher = context.Services.Single(d => d.ServiceType == typeof(IRealtimePublisher));
        context.Services.Remove(publisher);
        context.Services.AddSingleton<IRealtimePublisher>(provider =>
            new RecordingPublisher((IRealtimePublisher)ActivatorUtilities.CreateInstance(provider, publisher.ImplementationType!)));
    }
}

/// <summary>A listener of the watches like the webhooks: switched on by a test, it keeps the Parcel watch reading without followers.</summary>
public sealed class TestWatchListener : Coworkee.Realtime.Watch.IRealtimeWatchListener
{
    public volatile bool Wanting;

    public ConcurrentQueue<Coworkee.Realtime.Watch.RealtimeWatchChange> Changes { get; } = new();

    public ValueTask<bool> WantsAsync(Type entityType, CancellationToken cancellationToken) => ValueTask.FromResult(Wanting && entityType == typeof(Parcel));

    public Task ChangedAsync(Type entityType, IReadOnlyList<Coworkee.Realtime.Watch.RealtimeWatchChange> changes, CancellationToken cancellationToken)
    {
        foreach (var change in changes)
        {
            Changes.Enqueue(change);
        }

        return Task.CompletedTask;
    }
}

/// <summary>What passed the publisher, as a decorator of an app sees it.</summary>
public sealed class RecordingPublisher(IRealtimePublisher inner) : IRealtimePublisher
{
    public ConcurrentQueue<(string Topic, string Type, object Payload, Guid? TenantId)> Published { get; } = new();

    public Task PublishAsync(Guid? tenantId, string topic, string type, object payload, CancellationToken cancellationToken = default)
    {
        Published.Enqueue((topic, type, payload, tenantId));
        return inner.PublishAsync(tenantId, topic, type, payload, cancellationToken);
    }
}
