using System.Net.Http.Json;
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
using Coworkee.Testing;
using Coworkee.Workflows.Elsa.Activities;
using Elsa.Workflows;
using Elsa.Extensions;
using Elsa.Workflows.Activities;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

[assembly: AssemblyFixture(typeof(Coworkee.Workflows.Elsa.Tests.ElsaApp))]
[assembly: CollectionBehavior(CollectionBehavior.CollectionPerAssembly)]

namespace Coworkee.Workflows.Elsa.Tests;

/// <summary>One app for all tests and one setup: resetting the database would also empty Elsa's tables with the indexed triggers.</summary>
public sealed class ElsaApp : DatabaseFixture
{
    private SetupResultDto? _setup;

    protected override string[] SchemasToExclude => ["hangfire"];

    public WebApplication App { get; private set; } = null!;

    public CapturedLogs Logs { get; } = new();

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
        builder.Configuration["Coworkee:Workflows:Elsa:StudioUrl"] = "https://studio.example/";
        builder.AddCoworkee<TestElsaModule>();
        builder.Services.AddTestAuthentication();
        builder.Logging.AddProvider(Logs);
        App = builder.Build();
        await using (var scope = App.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<ElsaTestDbContext>().Database.EnsureCreatedAsync();
        }

        InstallJobTables();
        App.UseCoworkee();
        await App.StartAsync();
    }

    // the tests run the jobs themselves, so the host has no job server, and only a job server installs Hangfire's tables
    private void InstallJobTables()
    {
        switch (Provider)
        {
            case Contracts.Configuration.DatabaseProviders.Postgres:
                using (var connection = new Npgsql.NpgsqlConnection(ConnectionString))
                {
                    connection.Open();
                    global::Hangfire.PostgreSql.PostgreSqlObjectsInstaller.Install(connection, "hangfire");
                }

                break;
            case Contracts.Configuration.DatabaseProviders.SqlServer:
                using (var connection = new Microsoft.Data.SqlClient.SqlConnection(ConnectionString))
                {
                    connection.Open();
                    global::Hangfire.SqlServer.SqlServerObjectsInstaller.Install(connection, "hangfire");
                }

                break;
        }
    }

    public override async ValueTask DisposeAsync()
    {
        await App.DisposeAsync();
        await base.DisposeAsync();
    }

    public async Task<SetupResultDto> SetupAsync()
    {
        if (_setup is null)
        {
            var response = await App.GetTestClient().PostAsJsonAsync("/api/v1/setup/complete",
                new CompleteSetupRequest("token", "Acme", "admin@acme.test", "Admin#12345", "Ada", "Admin"));
            response.EnsureSuccessStatusCode();
            _setup = (await response.Content.ReadFromJsonAsync<SetupResultDto>())!;
        }

        return _setup;
    }

    public HttpClient As(Guid userId, Guid tenantId) => App.GetTestClient().AsUser(userId, tenantId);

    public async Task<Guid> AddDocumentAsync(Guid tenantId)
    {
        using var actor = CurrentUserScope.Begin(new ImpersonatedUser(null, tenantId));
        await using var scope = App.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ElsaTestDbContext>();
        var document = new Document { Title = "Contract", TenantId = tenantId };
        db.Add(document);
        await db.SaveChangesAsync();
        return document.Id;
    }

    /// <summary>Runs the outbox until it is empty, as the app's background service would.</summary>
    public async Task DrainOutboxAsync()
    {
        var outbox = App.Services.GetRequiredService<OutboxProcessor<ElsaTestDbContext>>();
        while (await outbox.ProcessBatchAsync(50, CancellationToken.None) > 0)
        {
        }
    }

    public async Task<T> InDbAsync<T>(Guid? userId, Guid? tenantId, Func<ElsaTestDbContext, Task<T>> action)
    {
        using var actor = CurrentUserScope.Begin(new ImpersonatedUser(userId, tenantId));
        await using var scope = App.Services.CreateAsyncScope();
        return await action(scope.ServiceProvider.GetRequiredService<ElsaTestDbContext>());
    }

    /// <summary>Sends a signal as the user, saved like the unit of work of a command would.</summary>
    public async Task SignalAsync(Guid userId, Guid tenantId, string name, Guid? entityId = null, object? payload = null)
    {
        using var actor = CurrentUserScope.Begin(new ImpersonatedUser(userId, tenantId));
        await using var scope = App.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<Signals.IWorkflowSignals>().SendAsync(name, entityId is null ? null : "Documents", entityId, payload);
        await scope.ServiceProvider.GetRequiredService<ElsaTestDbContext>().SaveChangesAsync();
        await DrainOutboxAsync();
    }

    /// <summary>A second organisation (not the system one) with an active user that holds Workflows.Elsa.Manage and may run workflow transitions.</summary>
    public async Task<(Guid TenantId, Guid UserId)> OtherTenantAsync()
    {
        _other ??= await InDbAsync(null, null, async db =>
        {
            var tenant = new Coworkee.Identity.Domain.Tenant { Name = "Globex", Identifier = $"globex-{Guid.NewGuid():N}" };
            var email = $"elsa-{Guid.NewGuid():N}@globex.test";
            var user = new Coworkee.Identity.Domain.User
            {
                TenantId = tenant.Id, UserName = email, NormalizedUserName = email.ToUpperInvariant(), Email = email, NormalizedEmail = email.ToUpperInvariant(),
                SecurityStamp = Guid.NewGuid().ToString(), IsActive = true,
            };
            db.AddRange(tenant, user);
            db.AddRange(new[] { Contracts.Workflows.WorkflowPermissions.Elsa, Contracts.Workflows.WorkflowPermissions.View, Contracts.Workflows.WorkflowPermissions.Transition }
                .Select(name => new Coworkee.Identity.Domain.PermissionGrant { TenantId = tenant.Id, Name = name, ProviderType = PermissionProviderType.User, ProviderKey = user.Id }));
            await db.SaveChangesAsync();
            return (tenant.Id, user.Id);
        });
        return _other.Value;
    }

    private (Guid TenantId, Guid UserId)? _other;

    /// <summary>What Elsa does when the API starts: stores the workflows of the providers (code-first ones) again and indexes their triggers.</summary>
    public async Task RestartWorkflowsAsync()
    {
        await using var scope = App.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<global::Elsa.Workflows.Runtime.IWorkflowDefinitionStorePopulator>().PopulateStoreAsync(true);
    }

    public async Task<List<Notification>> NotificationsAsync()
    {
        using var actor = CurrentUserScope.Begin(new ImpersonatedUser(null, null));
        await using var scope = App.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<ElsaTestDbContext>().Set<Notification>().AsNoTracking().ToListAsync();
    }
}

public sealed class Document : AuditedEntity, IMultiTenant
{
    public required string Title { get; set; }

    public Guid TenantId { get; set; }
}

/// <summary>A watched type that is deleted softly.</summary>
public sealed class Memo : AuditedEntity, IMultiTenant, ISoftDelete
{
    public required string Text { get; set; }

    public Guid TenantId { get; set; }

    public bool IsDeleted { get; set; }

    public DateTimeOffset? DeletedAt { get; set; }

    public Guid? DeletedBy { get; set; }
}

public sealed class ElsaTestDbContext(DbContextOptions<ElsaTestDbContext> options, ICurrentUser currentUser, IEnumerable<IModelContributor> contributors)
    : CoworkeeDbContext(options, currentUser, contributors);

internal sealed class DocumentModelContributor : IModelContributor
{
    public void Apply(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Document>(document => document.ToTable("Documents"));
        modelBuilder.Entity<Memo>(memo => memo.ToTable("Memos"));
    }
}

/// <summary>Review starts it: the reviewers hear about it, then it waits for the decision and tells the requester.</summary>
public sealed class ReviewWorkflow : WorkflowBase
{
    protected override void Build(IWorkflowBuilder builder)
    {
        var entityId = builder.WithVariable<Guid>();
        builder.Root = new Sequence
        {
            Activities =
            {
                new WorkflowStateReached { EntityType = new("Documents"), State = new("Review"), EntityId = new(entityId), CanStartWorkflow = true },
                new Notify { Role = new("Reviewer"), Title = new("A document waits for review") },
                new WaitForApproval { EntityType = new("Documents"), EntityId = new(entityId) },
                new Notify { Role = new("Reviewer"), Title = new("The review is decided") },
            },
        };
    }
}

/// <summary>A new document starts it.</summary>
public sealed class NewDocumentWorkflow : WorkflowBase
{
    protected override void Build(IWorkflowBuilder builder) => builder.Root = new Sequence
    {
        Activities =
        {
            new EntityChangedTrigger { EntityType = new("Documents"), Action = new("Created"), CanStartWorkflow = true },
            new Notify { Role = new("Reviewer"), Title = new("A new document") },
        },
    };
}

/// <summary>Switched on and off by the tests: a signal starts it.</summary>
public sealed class SwitchableWorkflow : WorkflowBase
{
    protected override void Build(IWorkflowBuilder builder) => builder.Root = new Sequence
    {
        Activities =
        {
            new SignalReceived { Signal = new("switch.test"), CanStartWorkflow = true },
            new Notify { Role = new("Reviewer"), Title = new("The switchable workflow ran") },
        },
    };
}

/// <summary>A signal starts it for an entity; then it waits for a second signal of the same entity.</summary>
public sealed class SignalWorkflow : WorkflowBase
{
    protected override void Build(IWorkflowBuilder builder)
    {
        var entityId = builder.WithVariable<Guid?>("EntityId", null);
        builder.Root = new Sequence
        {
            Activities =
            {
                new SignalReceived { Signal = new("document.sent"), SignalEntityId = new(entityId), CanStartWorkflow = true },
                new Notify { Role = new("Reviewer"), Title = new("A document was sent") },
                new SignalReceived { Signal = new("document.reviewed"), EntityId = new(entityId) },
                new Notify { Role = new("Reviewer"), Title = new("The sent document was reviewed") },
            },
        };
    }
}

/// <summary>A signal starts it, then it waits two hours and notifies with a notification type of the app.</summary>
public sealed class DelayWorkflow : WorkflowBase
{
    protected override void Build(IWorkflowBuilder builder) => builder.Root = new Sequence
    {
        Activities =
        {
            new SignalReceived { Signal = new("delay.test"), CanStartWorkflow = true },
            new global::Elsa.Scheduling.Activities.Delay(TimeSpan.FromHours(2)),
            new Notify { Role = new("Reviewer"), Title = new("Two hours passed"), NotificationType = new("documents.reminder") },
        },
    };
}

/// <summary>A row another system wrote (a watched external set) changed.</summary>
public sealed class ExternalRowWorkflow : WorkflowBase
{
    protected override void Build(IWorkflowBuilder builder) => builder.Root = new Sequence
    {
        Activities =
        {
            new EntityChangedTrigger { EntityType = new("ExternalRows"), Action = new("Updated"), CanStartWorkflow = true },
            new Notify { Role = new("Reviewer"), Title = new("An external row changed") },
        },
    };
}

/// <summary>Run through Elsa's execute API: notifies the users of the input "Notify", as the user of the input "RunAs" when given.</summary>
public sealed class ExecutableWorkflow : WorkflowBase
{
    protected override void Build(IWorkflowBuilder builder) => builder.Root = new Sequence
    {
        Activities =
        {
            new Notify
            {
                Users = new(context => Ids(context, "Notify")), RunAs = new(context => Ids(context, "RunAs").Cast<Guid?>().FirstOrDefault()),
                Title = new("The executed workflow ran"),
            },
        },
    };

    private static List<Guid> Ids(global::Elsa.Expressions.Models.ExpressionExecutionContext context, string name) =>
        context.GetWorkflowExecutionContext().Input.TryGetValue(name, out var value) && value is not null
            ? [.. (value is System.Collections.IEnumerable items and not string ? items.Cast<object>() : [value]).Select(item => Guid.Parse(item.ToString()!))]
            : [];
}

/// <summary>A signal starts it, then it waits until a document of its tenant reaches review.</summary>
public sealed class StateWaitWorkflow : WorkflowBase
{
    public const string Title = "A document reached review while the workflow waited";

    protected override void Build(IWorkflowBuilder builder) => builder.Root = new Sequence
    {
        Activities =
        {
            new SignalReceived { Signal = new("state.wait"), CanStartWorkflow = true },
            new WorkflowStateReached { EntityType = new("Documents"), State = new("Review") },
            new Notify { Role = new("Reviewer"), Title = new(Title) },
        },
    };
}

/// <summary>A signal starts it, then it waits until a document of its tenant is created.</summary>
public sealed class ChangeWaitWorkflow : WorkflowBase
{
    public const string Title = "A document was created while the workflow waited";

    protected override void Build(IWorkflowBuilder builder) => builder.Root = new Sequence
    {
        Activities =
        {
            new SignalReceived { Signal = new("change.wait"), CanStartWorkflow = true },
            new EntityChangedTrigger { EntityType = new("Documents"), Action = new("Created") },
            new Notify { Role = new("Reviewer"), Title = new(Title) },
        },
    };
}

/// <summary>A signal starts it, a second one moves it on; then it records who it acts as.</summary>
public sealed class MoverWorkflow : WorkflowBase
{
    protected override void Build(IWorkflowBuilder builder) => builder.Root = new Sequence
    {
        Activities =
        {
            new SignalReceived { Signal = new("mover.start"), CanStartWorkflow = true },
            new SignalReceived { Signal = new("mover.next") },
            new CaptureActor(),
        },
    };
}

/// <summary>Records the user an activity of the instance acts as.</summary>
public sealed class CaptureActor : CodeActivity
{
    public static readonly System.Collections.Concurrent.ConcurrentQueue<Coworkee.Core.Security.ImpersonatedUser> Seen = new();

    protected override async ValueTask ExecuteAsync(ActivityExecutionContext context) =>
        Seen.Enqueue(await ElsaActor.UserAsync(context, null, needsUser: false));
}

/// <summary>Records what is published live, then publishes.</summary>
public sealed class RecordingRealtimePublisher(Coworkee.Realtime.IRealtimePublisher inner) : Coworkee.Realtime.IRealtimePublisher
{
    public static readonly System.Collections.Concurrent.ConcurrentQueue<(Guid? TenantId, string Topic)> Published = new();

    public Task PublishAsync(Guid? tenantId, string topic, string type, object payload, CancellationToken cancellationToken = default)
    {
        Published.Enqueue((tenantId, topic));
        return inner.PublishAsync(tenantId, topic, type, payload, cancellationToken);
    }
}

/// <summary>A row of a set the app does not write (read through a watch).</summary>
public sealed class ExternalRow
{
    public Guid Id { get; set; }
}

[DependsOn(typeof(CoworkeeWorkflowsElsaModule), typeof(CoworkeeNotificationsModule), typeof(CoworkeeIdentityModule))]
public sealed class TestElsaModule : CoworkeeModule
{
    public override void ConfigureServices(ModuleServiceContext context)
    {
        context.Services.AddSingleton<IModelContributor, DocumentModelContributor>();
        context.Services.AddCoworkeeWorkflows(w => w.Entity<Document>("Documents", d =>
        {
            d.Initial("Draft").Describe(x => x.Title);
            d.Transition("Submit", "Draft", "Review");
            d.State("Review").Approval("Approved", "Rejected", a => a.Role("Reviewer"));
        }));
        context.Services.AddCoworkeeElsa(e => e.Watch<Document>("Documents").Watch<Memo>("Memos").Watch<ExternalRow>("ExternalRows"));
        context.Services.AddWorkflow<ReviewWorkflow>();
        context.Services.AddWorkflow<NewDocumentWorkflow>();
        context.Services.AddWorkflow<SwitchableWorkflow>();
        context.Services.AddWorkflow<SignalWorkflow>();
        context.Services.AddWorkflow<DelayWorkflow>();
        context.Services.AddWorkflow<ExternalRowWorkflow>();
        context.Services.AddWorkflow<ExecutableWorkflow>();
        context.Services.AddWorkflow<MoverWorkflow>();
        context.Services.AddWorkflow<StateWaitWorkflow>();
        context.Services.AddWorkflow<ChangeWaitWorkflow>();
        var publisher = context.Services.Single(d => d.ServiceType == typeof(Coworkee.Realtime.IRealtimePublisher));
        context.Services.Remove(publisher);
        context.Services.AddSingleton<Coworkee.Realtime.IRealtimePublisher>(sp =>
            new RecordingRealtimePublisher((Coworkee.Realtime.IRealtimePublisher)ActivatorUtilities.CreateInstance(sp, publisher.ImplementationType!)));
        context.Services.AddCoworkeeDbContext<ElsaTestDbContext>((provider, options) =>
            options.UseCoworkeeDatabase(provider.GetRequiredService<IConfiguration>(), "test"));
        context.Services.AddSingleton<OutboxProcessor<ElsaTestDbContext>>();
    }
}
