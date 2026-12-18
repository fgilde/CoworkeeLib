using System.Collections.Concurrent;
using System.Text.Json;
using Coworkee.Application;
using Coworkee.Contracts.DynamicEntities;
using Coworkee.Contracts.Identity;
using Coworkee.Core.Security;
using Coworkee.DynamicEntities.Domain;
using Coworkee.DynamicEntities.Persistence;
using Coworkee.DynamicEntities.Runtime;
using Coworkee.Infrastructure.Persistence;
using Coworkee.OData;
using Coworkee.Realtime;
using Coworkee.Testing;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Coworkee.DynamicEntities.Tests;

/// <summary>
/// A host of its own on the shared database, as a replica of an installation is: it follows the stored generation. Publishing here is what the
/// publish command (a later task) does: column plan, DDL, the rows and the generation in one transaction, then the host follows.
/// </summary>
internal sealed class DynamicHost(WebApplication app, SetupResultDto setup) : IAsyncDisposable
{
    public WebApplication App => app;

    public IServiceProvider Services => app.Services;

    public DynamicRuntime Runtime => app.Services.GetRequiredService<DynamicRuntime>();

    public Recorded Realtime => app.Services.GetRequiredService<Recorded>();

    public HoldGate Hold => app.Services.GetRequiredService<HoldGate>();

    public CapturedLogs Logs => app.Services.GetRequiredService<CapturedLogs>();

    public HttpClient Admin => As(setup.AdminUserId);

    public Guid TenantId => setup.TenantId;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <param name="poll">Seconds between two looks at the generation without a request; 0: only requests follow.</param>
    public static async Task<DynamicHost> StartAsync(DynamicApp fixture, SetupResultDto setup, double poll = 0, Action<WebApplicationBuilder>? configure = null)
    {
        var host = new DynamicHost(await fixture.StartAnotherAsync(builder =>
        {
            builder.Configuration["Coworkee:DynamicEntities:PollSeconds"] = poll.ToString(System.Globalization.CultureInfo.InvariantCulture);
            builder.Services.AddSingleton<Recorded>();
            builder.Services.AddSingleton<IRealtimePublisher>(provider => provider.GetRequiredService<Recorded>());
            builder.Services.AddSingleton<HoldGate>();
            builder.Services.AddScoped(typeof(IODataEntityFilter<>), typeof(HoldFilter<>));
            builder.Services.AddSingleton<CapturedLogs>();
            builder.Services.AddSingleton<ILoggerProvider>(provider => provider.GetRequiredService<CapturedLogs>());
            configure?.Invoke(builder);
        }), setup);
        host.Services.GetRequiredService<DynamicContexts>().Configure =
            options => options.ConfigureWarnings(w => w.Ignore(Microsoft.EntityFrameworkCore.Diagnostics.CoreEventId.ManyServiceProvidersCreatedWarning));
        return host;
    }

    public ValueTask DisposeAsync() => app.DisposeAsync();

    public HttpClient As(Guid userId, Guid? tenantId = null) => app.GetTestClient().AsUser(userId, tenantId ?? setup.TenantId);

    public async Task<JsonElement> JsonAsync(string url, HttpClient? client = null)
    {
        using var response = await (client ?? Admin).GetAsync(url, Ct);
        var body = await response.Content.ReadAsStringAsync(Ct);
        response.IsSuccessStatusCode.ShouldBeTrue($"{url}: {(int)response.StatusCode} {body}");
        return JsonDocument.Parse(body).RootElement.Clone();
    }

    public async Task<T> InScopeAsync<T>(Guid? tenantId, Func<IServiceProvider, Task<T>> action)
    {
        using var actor = CurrentUserScope.Begin(new ImpersonatedUser(null, tenantId));
        await using var scope = app.Services.CreateAsyncScope();
        return await action(scope.ServiceProvider);
    }

    /// <summary>The next version of a schema (the first one creates it), published on this host.</summary>
    public async Task PublishAsync(string key, string entitySet, DynamicSchemaDefinition definition, Action<DynamicSchema>? configure = null)
    {
        await Runtime.EnsureCurrentAsync(Ct);
        (await InScopeAsync(null, async services =>
        {
            var db = services.GetRequiredService<CoworkeeDbContext>();
            var stored = await db.Set<DynamicSchema>().AsNoTracking().SingleOrDefaultAsync(s => s.Key == key, Ct) ?? new DynamicSchema { Key = key, EntitySet = entitySet };
            var versions = await db.Set<DynamicSchemaVersion>().AsNoTracking().Where(v => v.SchemaId == stored.Id).OrderBy(v => v.Number).ToListAsync(Ct);
            var plan = DynamicColumnPlan.Plan(DynamicDefinitionJson.ParseColumns(stored.Columns)!, definition, stored.CurrentVersion + 1);
            var version = new DynamicSchemaVersion { SchemaId = stored.Id, Number = stored.CurrentVersion + 1, Definition = DynamicDefinitionJson.Serialize(plan.Definition), PublishedAt = DateTimeOffset.UtcNow };
            stored.Columns = DynamicDefinitionJson.SerializeColumns(plan.Columns);
            stored.CurrentVersion = version.Number;
            configure?.Invoke(stored);

            var published = (await services.GetRequiredService<DynamicSchemaCatalog>().PublishedAsync(Ct)).Where(p => p.Schema.Key != key)
                .Append((stored, [.. versions, version])).ToList();
            // at the generation it was built from: the DDL refuses a candidate that is behind the stored one (dynamic.stale)
            var candidate = DynamicTypeBuilder.Build(published, Runtime.Current, Runtime.Current.Generation);
            var ddl = services.GetRequiredService<DynamicDdl>();
            return await ddl.ApplyAsync(await ddl.PlanAsync(Runtime.Current, candidate, Ct), key, async context =>
            {
                context.Update(stored);
                if (version.Number == 1)
                {
                    context.Entry(stored).State = EntityState.Added;
                }

                context.Add(version);
                await Runtime.BumpAsync(context, Ct);
            }, Ct);
        })).Error.ShouldBeNull();
        await Runtime.EnsureCurrentAsync(Ct);
    }

    /// <summary>A change of the stored schema that is no version (archive, tenants), with the generation, as its command would.</summary>
    public async Task ChangeAsync(string key, Action<DynamicSchema> change, bool follow = true)
    {
        await InScopeAsync(null, async services =>
        {
            var db = services.GetRequiredService<CoworkeeDbContext>();
            await using var transaction = await db.Database.BeginTransactionAsync(Ct);
            change(await db.Set<DynamicSchema>().SingleAsync(s => s.Key == key, Ct));
            await services.GetRequiredService<IUnitOfWork>().SaveChangesAsync(Ct);
            await Runtime.BumpAsync(db, Ct);
            await transaction.CommitAsync(Ct);
            return 0;
        });
        if (follow)
        {
            await Runtime.EnsureCurrentAsync(Ct);
        }
    }

    /// <summary>Saves a record of the schema as it is now, through the unit of work like a command.</summary>
    public Task<Guid> SaveAsync(string key, Guid tenantId, params (string Name, object? Value)[] values) => InScopeAsync(tenantId, async services =>
    {
        var set = Runtime.Current.Find(key)!;
        var record = set.New();
        record.TenantId = tenantId;
        record.SchemaVersion = set.Schema.CurrentVersion;
        foreach (var (name, value) in values)
        {
            record.SetValue(name, value);
        }

        services.DbContextFor(set.ClrType).Add(record);
        await services.GetRequiredService<IUnitOfWork>().SaveChangesAsync(Ct);
        return record.Id;
    });
}

/// <summary>The realtime messages the host would send.</summary>
internal sealed class Recorded : IRealtimePublisher
{
    public ConcurrentQueue<(Guid? TenantId, string Topic, string Type, object Payload)> Published { get; } = new();

    public Task PublishAsync(Guid? tenantId, string topic, string type, object payload, CancellationToken cancellationToken = default)
    {
        Published.Enqueue((tenantId, topic, type, payload));
        return Task.CompletedTask;
    }
}

/// <summary>Lets a test stop a request to a set of records inside the pipeline, after it was routed, or fail it there.</summary>
internal sealed class HoldGate
{
    public TaskCompletionSource? Entered { get; set; }

    public TaskCompletionSource? Release { get; set; }

    public Exception? Throw { get; set; }
}

internal sealed class HoldFilter<TEntity>(HoldGate gate) : IODataEntityFilter<TEntity>
    where TEntity : class
{
    public async Task<IQueryable<TEntity>> ApplyAsync(IQueryable<TEntity> query, CancellationToken cancellationToken)
    {
        if (typeof(DynamicRecord).IsAssignableFrom(typeof(TEntity)))
        {
            if (gate.Throw is { } exception)
            {
                gate.Throw = null;
                throw exception;
            }

            if (gate.Release is { } release)
            {
                gate.Entered?.TrySetResult();
                await release.Task.WaitAsync(cancellationToken);
            }
        }

        return query;
    }
}
