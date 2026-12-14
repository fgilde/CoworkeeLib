using System.Net.Http.Json;
using Coworkee.Application.Authorization;
using Coworkee.Application.Messaging;
using Coworkee.AspNetCore;
using Coworkee.AspNetCore.Authentication;
using Coworkee.Contracts.Identity;
using Coworkee.Core.Modularity;
using Coworkee.Core.Security;
using Coworkee.Identity.Setup;
using Coworkee.Identity;
using Coworkee.Infrastructure.Persistence;
using Coworkee.Testing;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

[assembly: AssemblyFixture(typeof(Coworkee.Identity.Tests.IdentityApp))]
[assembly: CollectionBehavior(CollectionBehavior.CollectionPerAssembly)]

namespace Coworkee.Identity.Tests;

public sealed class IdentityApp : DatabaseFixture
{
    public const string SetupToken = "test-setup-token";

    public WebApplication App { get; private set; } = null!;

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Configuration["Coworkee:SetupToken"] = SetupToken;
        builder.Configuration[CoworkeeWebApplicationExtensions.OpenApiSetting] = "true";
        builder.Configuration[$"{ApiDocsOptions.Section}:Uis"] = "swagger,scalar,redoc";
        builder.Configuration["ConnectionStrings:test"] = ConnectionString;
        builder.Configuration["Coworkee:Jobs:ConnectionStringName"] = "test";
        builder.Configuration["Coworkee:Jobs:RunServer"] = "false";
        builder.Configuration["Coworkee:Database:Provider"] = Provider;
        builder.Configuration[$"Coworkee:Identity:FixedRoleNames:{RoleAdministrationTests.FixedName}"] = RoleAdministrationTests.UsedBy;
        builder.AddCoworkee<TestAppModule>();
        builder.Services.AddTestAuthentication();
        builder.Services.AddCoworkeeApiKeys();
        builder.Services.AddCoworkeeIdentitySeed(seed =>
        {
            seed.TenantName = "Seeded";
            seed.Roles.Add(new SeedRole("Editor", "Edits things", [IdentityPermissions.Users.View]));
            seed.Users.Add(new SeedUser("root@seed.test", "Admin#12345", "Root", null, IsAdmin: true));
            seed.Users.Add(new SeedUser("editor@seed.test", "Editor#12345", "Ed") { Roles = ["Editor"] });
            seed.Settings["Theme.Mode"] = "dark";
        });
        builder.Services.AddScoped<Coworkee.Application.Setup.ISetupStep, RecordingSetupStep>();
        builder.Services.AddTransient<Coworkee.Application.Setup.ISeedContributor, EarlySeed>();
        builder.Services.AddTransient<Coworkee.Application.Setup.ISeedContributor, DevelopmentSeed>();
        builder.Services.AddTransient<Coworkee.Application.Setup.ISeedContributor, HostSeed>();
        builder.Services.AddScoped<Microsoft.EntityFrameworkCore.Diagnostics.IInterceptor, RaceInjector>();
        builder.Services.AddScoped<Microsoft.EntityFrameworkCore.Diagnostics.IInterceptor, CommandGate>();
        builder.Services.AddScoped<Microsoft.EntityFrameworkCore.Diagnostics.IInterceptor, SqlRecorder>();
        builder.Services.AddScoped<Microsoft.EntityFrameworkCore.Diagnostics.IInterceptor, SelectionGate>();
        builder.Services.AddSingleton<Coworkee.Realtime.IRealtimePublisher>(RecordingRealtimePublisher.Instance);
        builder.Services.AddComputedPermission(ComputedPermissionTests.Permission, (c, _) => Task.FromResult(ComputedPermissionTests.Leaders.ContainsKey(c.UserId)));
        App = builder.Build();
        await using (var scope = App.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<IdentityTestDbContext>().Database.EnsureCreatedAsync();
        }

        App.UseCoworkee();
        await App.StartAsync();
    }

    public override async ValueTask DisposeAsync()
    {
        await App.DisposeAsync();
        await base.DisposeAsync();
    }

    public async Task ResetAllAsync()
    {
        await ResetAsync();
        App.Services.GetRequiredService<SystemStateCache>().Reset();
        // the reset deletes past the interceptors: custom permissions of an earlier test stay cached otherwise
        await App.Services.GetRequiredService<Coworkee.Identity.Permissions.PermissionCache>().InvalidateAsync(CancellationToken.None);
        SubgroupSwitch.Instance.On = true;
    }

    public HttpClient Anonymous() => App.GetTestClient();

    public HttpClient As(Guid userId, Guid tenantId) => App.GetTestClient().AsUser(userId, tenantId);

    public async Task<SetupResultDto> SetupAsync()
    {
        var response = await Anonymous().PostAsJsonAsync("/api/v1/setup/complete",
            new CompleteSetupRequest(SetupToken, "Acme", "admin@acme.test", "Admin#12345", "Ada", "Admin"));
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<SetupResultDto>())!;
    }

    public Task<T> InDbAsync<T>(Guid? tenantId, Func<IdentityTestDbContext, Task<T>> action) => InDbAsAsync(new ImpersonatedUser(null, tenantId), action);

    /// <summary>Saves as <paramref name="user"/>: its id lands in CreatedBy and the audit trail.</summary>
    public async Task<T> InDbAsAsync<T>(ImpersonatedUser user, Func<IdentityTestDbContext, Task<T>> action)
    {
        using var actor = CurrentUserScope.Begin(user);
        await using var scope = App.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityTestDbContext>();
        var result = await action(db);
        await db.SaveChangesAsync();
        return result;
    }
}

public sealed class IdentityTestDbContext(DbContextOptions<IdentityTestDbContext> options, ICurrentUser currentUser, IEnumerable<IModelContributor> contributors)
    : CoworkeeDbContext(options, currentUser, contributors);

[DependsOn(typeof(CoworkeeIdentityModule), typeof(Coworkee.OData.CoworkeeODataModule))]
public sealed class TestAppModule : CoworkeeModule
{
    public override void ConfigureServices(ModuleServiceContext context)
    {
        context.Services.AddMessagingFromAssembly(typeof(IdentityApp).Assembly);
        context.Services.AddSingleton<Coworkee.Application.Authorization.IResourceHierarchy>(TestFolderHierarchy.Instance);
        context.Services.AddSingleton<Coworkee.Application.Authorization.IResourceRestriction>(TestFolderRestriction.Instance);
        context.Services.AddSingleton<IPermissionDefinitionContributor, CodedCustomPermission>();
        context.Services.AddSingleton<IPermissionDefinitionContributor, SettingsManagePermission>();
        context.Services.AddSingleton<Coworkee.Identity.Groups.ISubgroupMembershipSwitch>(SubgroupSwitch.Instance);
        context.Services.AddCoworkeeDbContext<IdentityTestDbContext>((provider, options) =>
            options.UseCoworkeeDatabase(provider.GetRequiredService<IConfiguration>(), "test"));
    }
}

/// <summary>Stands in for the setting <c>Groups.MembershipIncludesSubgroups</c> (account module): on unless a test turns it off.</summary>
public sealed class SubgroupSwitch : Coworkee.Identity.Groups.ISubgroupMembershipSwitch
{
    public static readonly SubgroupSwitch Instance = new();

    public bool On { get; set; } = true;

    public Task<bool> IsEnabledAsync(CancellationToken cancellationToken) => Task.FromResult(On);
}

public sealed class TestFolderRestriction : Coworkee.Application.Authorization.IResourceRestriction
{
    public static readonly TestFolderRestriction Instance = new();

    /// <summary>Resource to the role it is hidden from.</summary>
    public System.Collections.Concurrent.ConcurrentDictionary<Guid, Guid> Restricted { get; } = new();

    public string ResourceType => "Folder";

    public Task<bool> IsRestrictedAsync(Guid resourceId, IReadOnlyCollection<Guid> roleIds, CancellationToken cancellationToken) =>
        Task.FromResult(Restricted.TryGetValue(resourceId, out var role) && roleIds.Contains(role));
}

public sealed class TestFolderHierarchy : Coworkee.Application.Authorization.IResourceHierarchy
{
    public static readonly TestFolderHierarchy Instance = new();

    public System.Collections.Concurrent.ConcurrentDictionary<Guid, Guid[]> Chains { get; } = new();

    public string ResourceType => "Folder";

    public Task<IReadOnlyList<Guid>> GetInheritanceChainAsync(Guid resourceId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Guid>>(Chains.TryGetValue(resourceId, out var chain) ? chain : [resourceId]);
}

internal sealed class RecordingSetupStep : Coworkee.Application.Setup.ISetupStep
{
    public static CompleteSetupRequest? Last { get; private set; }

    public Task<Coworkee.Core.Results.Error?> ApplyAsync(CompleteSetupRequest request, Guid tenantId, CancellationToken cancellationToken)
    {
        Last = request;
        return Task.FromResult<Coworkee.Core.Results.Error?>(null);
    }
}

/// <summary>Runs <see cref="Once"/> while the next save that makes a group the default is about to write: another request changing the same rows in between.</summary>
public sealed class RaceInjector : Microsoft.EntityFrameworkCore.Diagnostics.SaveChangesInterceptor
{
    public static Func<Task>? Once { get; set; }

    public override async ValueTask<Microsoft.EntityFrameworkCore.Diagnostics.InterceptionResult<int>> SavingChangesAsync(
        Microsoft.EntityFrameworkCore.Diagnostics.DbContextEventData eventData, Microsoft.EntityFrameworkCore.Diagnostics.InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        if (Once is { } race && eventData.Context!.ChangeTracker.Entries<Coworkee.Identity.Domain.UserGroup>()
                .Any(e => e.State == EntityState.Modified && e.Entity.IsDefault))
        {
            Once = null;
            await race();
        }

        return result;
    }
}

/// <summary>Holds the next query that has <see cref="Held.Parameter"/> among its parameters until the test releases it: a slow load other requests wait on.</summary>
/// <summary>Records the SQL of every query while <see cref="Start"/> is active on the calling flow.</summary>
public sealed class SqlRecorder : Microsoft.EntityFrameworkCore.Diagnostics.DbCommandInterceptor
{
    private static readonly AsyncLocal<List<string>?> Current = new();

    public static List<string> Start() => Current.Value = [];

    public static void Stop() => Current.Value = null;

    public override ValueTask<Microsoft.EntityFrameworkCore.Diagnostics.InterceptionResult<System.Data.Common.DbDataReader>> ReaderExecutingAsync(
        System.Data.Common.DbCommand command, Microsoft.EntityFrameworkCore.Diagnostics.CommandEventData eventData,
        Microsoft.EntityFrameworkCore.Diagnostics.InterceptionResult<System.Data.Common.DbDataReader> result, CancellationToken cancellationToken = default)
    {
        Current.Value?.Add(command.CommandText);
        return ValueTask.FromResult(result);
    }
}

public sealed class CommandGate : Microsoft.EntityFrameworkCore.Diagnostics.DbCommandInterceptor
{
    private static Held? _next;

    public static Held Arm(object parameter) => _next = new Held(parameter);

    public override async ValueTask<Microsoft.EntityFrameworkCore.Diagnostics.InterceptionResult<System.Data.Common.DbDataReader>> ReaderExecutingAsync(
        System.Data.Common.DbCommand command, Microsoft.EntityFrameworkCore.Diagnostics.CommandEventData eventData,
        Microsoft.EntityFrameworkCore.Diagnostics.InterceptionResult<System.Data.Common.DbDataReader> result, CancellationToken cancellationToken = default)
    {
        if (_next is { } held && command.Parameters.Cast<System.Data.Common.DbParameter>().Any(p => Equals(p.Value, held.Parameter))
            && Interlocked.CompareExchange(ref _next, null, held) == held)
        {
            held.Entered.TrySetResult();
            await held.Released.Task.WaitAsync(TimeSpan.FromSeconds(30), CancellationToken.None);
        }

        return result;
    }

    public sealed class Held(object parameter)
    {
        public object Parameter { get; } = parameter;

        public TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public TaskCompletionSource Released { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }
}

/// <summary>
/// Holds saves that change group selections until <c>parties</c> of them arrived, so their requests read the stored selection at the same time.
/// Requests that wait for each other never all arrive: a held save goes on after <see cref="Patience"/>.
/// </summary>
public sealed class SelectionGate : Microsoft.EntityFrameworkCore.Diagnostics.SaveChangesInterceptor
{
    public static readonly TimeSpan Patience = TimeSpan.FromSeconds(2);

    private static int _missing;
    private static TaskCompletionSource? _all;

    public static IDisposable Arm(int parties)
    {
        _missing = parties;
        _all = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        return new Disarm();
    }

    public override async ValueTask<Microsoft.EntityFrameworkCore.Diagnostics.InterceptionResult<int>> SavingChangesAsync(
        Microsoft.EntityFrameworkCore.Diagnostics.DbContextEventData eventData, Microsoft.EntityFrameworkCore.Diagnostics.InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        if (_all is { } all && eventData.Context!.ChangeTracker.Entries<Coworkee.Identity.Domain.GroupSelection>().Any(e => e.State is EntityState.Added or EntityState.Deleted))
        {
            if (Interlocked.Decrement(ref _missing) <= 0)
            {
                all.TrySetResult();
            }

            await Task.WhenAny(all.Task, Task.Delay(Patience, cancellationToken));
        }

        return result;
    }

    private sealed class Disarm : IDisposable
    {
        public void Dispose() => _all = null;
    }
}
