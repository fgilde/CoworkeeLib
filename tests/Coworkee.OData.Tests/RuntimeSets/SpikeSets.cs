using System.Collections.Concurrent;
using System.Data.Common;
using System.Diagnostics;
using Coworkee.Contracts.Configuration;
using Coworkee.Core.Modularity;
using Coworkee.Infrastructure.Persistence;
using Coworkee.Realtime;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Coworkee.OData.Tests.RuntimeSets;

/// <summary>What one publish cost: emitting the type, building the EF model and its DDL, running the DDL, and the registry, EDM models and MVC routes.</summary>
internal sealed record SpikePublish(SpikeGeneration Generation, TimeSpan Emit, TimeSpan Model, TimeSpan Ddl, TimeSpan Routes);

/// <summary>
/// The spike's one schema (<see cref="EntitySet"/>) on one host: its generations, publishing a new one (DDL, the stored definition, the OData set) and
/// following a generation another host published. The definition lives in the table <c>SpikeState</c>, one row.
/// </summary>
internal sealed class SpikeSets(IServiceProvider services, IConfiguration configuration)
{
    public const string Setting = "Test:Spike";
    public const string EntitySet = "SpikeMoves";
    public const string TypeName = "SpikeMove";

    private static readonly Dictionary<string, Type> Types = new()
    {
        ["string"] = typeof(string), ["decimal"] = typeof(decimal?), ["int"] = typeof(int?), ["date"] = typeof(DateTimeOffset?),
    };

    private readonly SemaphoreSlim _gate = new(1, 1);
    private volatile SpikeGeneration[] _generations = [];

    public SpikeGeneration? Current => _generations.LastOrDefault();

    /// <summary>How often this host read the stored generation and found a newer one.</summary>
    public int Followed { get; private set; }

    public SpikeGeneration? Find(Type type) => Array.Find(_generations, g => g.Type == type);

    /// <summary>Drops the spike's own reference to a generation that is not the current one.</summary>
    public void Forget(SpikeGeneration generation) => _generations = [.. _generations.Where(g => g != generation)];

    /// <summary>The services of the spike, for a host started with <see cref="Setting"/>.</summary>
    public static void Register(ModuleServiceContext context)
    {
        var services = context.Services;
        // the realtime sink of the save pipeline, as in an app with the Realtime module; its hub is not mapped
        new CoworkeeRealtimeModule().ConfigureServices(context);
        services.AddSingleton<SpikeRealtime>();
        services.AddSingleton<IRealtimePublisher>(provider => provider.GetRequiredService<SpikeRealtime>());
        services.AddSingleton<SpikeSets>();
        services.AddSingleton<SpikeEfCache>();
        services.AddScoped<SpikeContexts>();
        services.AddSingleton<IEntityDbContextSource, SpikeSource>();
        services.AddSingleton<IStartupFilter, SpikeFollow>();
        services.AddSingleton<SpikeCompilations>();
        services.AddSingleton<IInterceptor>(provider => provider.GetRequiredService<SpikeCompilations>());
    }

    /// <summary>A new generation with these columns: the table is created or altered and the set is added or replaced, in this host at once.</summary>
    public async Task<SpikePublish> PublishAsync(IReadOnlyList<(string Name, Type Type)> properties, CancellationToken cancellationToken, bool collectible = false)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            await using var scope = services.CreateAsyncScope();
            var contexts = scope.ServiceProvider.GetRequiredService<SpikeContexts>();
            var app = scope.ServiceProvider.GetRequiredService<CoworkeeDbContext>();
            var from = Current;

            var watch = Stopwatch.StartNew();
            var next = new SpikeGeneration((from?.Number ?? 0) + 1, SpikeTypes.Emit(TypeName, properties, collectible), properties);
            var emit = watch.Elapsed;

            watch.Restart();
            var target = contexts.Get(next);
            _ = target.Model;
            var sql = SpikeDdl.Sql(from is null ? null : SpikeDdl.DesignModel(contexts.Get(from)), SpikeDdl.DesignModel(target), target);
            var model = watch.Elapsed;

            // DDL, the stored definition and the generation number in one transaction
            watch.Restart();
            await using (var transaction = await app.Database.BeginTransactionAsync(cancellationToken))
            {
                foreach (var statement in sql)
                {
                    await ExecuteAsync(app, statement, cancellationToken);
                }

                await ExecuteAsync(app, "DELETE FROM \"SpikeState\"", cancellationToken);
                await ExecuteAsync(app, $"INSERT INTO \"SpikeState\" (\"Generation\", \"Definition\") VALUES ({next.Number}, '{Definition(properties)}')", cancellationToken);
                await transaction.CommitAsync(cancellationToken);
            }

            var ddl = watch.Elapsed;

            watch.Restart();
            Adopt(next);
            return new SpikePublish(next, emit, model, ddl, watch.Elapsed);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Before a request is routed: when the stored generation is not this host's, the type is emitted from the stored definition and the set replaced.</summary>
    public async Task FollowAsync(CancellationToken cancellationToken)
    {
        if (await StoredAsync(cancellationToken) is not { } stored || stored.Generation == Current?.Number)
        {
            return;
        }

        await _gate.WaitAsync(cancellationToken);
        try
        {
            // read again inside the gate: a publish may have come between the first read and the gate, and the number read before would take the set back
            if (await StoredAsync(cancellationToken) is { } fresh && fresh.Generation != Current?.Number)
            {
                stored = fresh;
                List<(string Name, Type Type)> properties = [.. stored.Definition.Split(';').Select(p => p.Split(':')).Select(p => (p[0], Types[p[1]]))];
                Adopt(new SpikeGeneration(stored.Generation, SpikeTypes.Emit(TypeName, properties), properties));
                Followed++;
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Drops the set's table and empties the stored definition, on a connection of its own.</summary>
    public static async Task ResetDatabaseAsync(string provider, string connectionString, CancellationToken cancellationToken)
    {
        var (table, _) = SpikeDbContext.Table(provider);
        await using var connection = CoworkeeDatabase.CreateConnection(provider, connectionString, TimeSpan.FromSeconds(30));
        await connection.OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = provider switch
        {
            DatabaseProviders.SqlServer =>
                $"IF OBJECT_ID(N'{SpikeDbContext.Schema}.{table}') IS NOT NULL DROP TABLE [{SpikeDbContext.Schema}].[{table}]; "
                + "IF OBJECT_ID(N'SpikeState') IS NULL CREATE TABLE [SpikeState] ([Generation] int NOT NULL, [Definition] nvarchar(max) NOT NULL); DELETE FROM [SpikeState];",
            DatabaseProviders.Sqlite =>
                $"DROP TABLE IF EXISTS \"{table}\"; CREATE TABLE IF NOT EXISTS \"SpikeState\" (\"Generation\" INTEGER NOT NULL, \"Definition\" TEXT NOT NULL); DELETE FROM \"SpikeState\";",
            _ =>
                $"DROP TABLE IF EXISTS {SpikeDbContext.Schema}.\"{table}\"; CREATE TABLE IF NOT EXISTS \"SpikeState\" (\"Generation\" integer NOT NULL, \"Definition\" text NOT NULL); DELETE FROM \"SpikeState\";",
        };
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    /// <summary>A statement on the connection and in the transaction of <paramref name="context"/>; DDL has braces <c>ExecuteSqlRaw</c> would read as parameters.</summary>
    public static async Task<object?> ExecuteAsync(DbContext context, string sql, CancellationToken cancellationToken, bool scalar = false)
    {
        var opened = context.Database.GetDbConnection().State != System.Data.ConnectionState.Open;
        if (opened)
        {
            await context.Database.OpenConnectionAsync(cancellationToken);
        }

        try
        {
            await using var command = context.Database.GetDbConnection().CreateCommand();
            command.CommandText = sql;
            command.Transaction = context.Database.CurrentTransaction?.GetDbTransaction();
            return scalar ? await command.ExecuteScalarAsync(cancellationToken) : await command.ExecuteNonQueryAsync(cancellationToken);
        }
        finally
        {
            if (opened)
            {
                await context.Database.CloseConnectionAsync();
            }
        }
    }

    private static string Definition(IReadOnlyList<(string Name, Type Type)> properties) =>
        string.Join(';', properties.Select(p => $"{p.Name}:{Types.Single(t => t.Value == p.Type).Key}"));

    private void Adopt(SpikeGeneration generation)
    {
        _generations = [.. _generations, generation];
        // contexts in use keep their model; whatever asks next builds the model of its generation again
        services.GetRequiredService<SpikeEfCache>().Cache.Clear();
        // the rebuild runs on this thread (ApplyAsync only waits for another change to finish)
        ODataRuntime.ApplyAsync(services, registry => registry.AddOrReplace(new ODataEntityRegistration(generation.Type, EntitySet, ODataApp.ViewGadgets, []))).GetAwaiter().GetResult();
    }

    // ponytail: one scalar read per request on a connection of its own; the package reads through the app's context and may cache
    private async Task<(int Generation, string Definition)?> StoredAsync(CancellationToken cancellationToken)
    {
        await using var connection = CoworkeeDatabase.CreateConnection(CoworkeeDatabase.Provider(configuration), configuration.GetConnectionString("test")!, TimeSpan.FromSeconds(30));
        await connection.OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT \"Generation\", \"Definition\" FROM \"SpikeState\"";
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken) ? (reader.GetInt32(0), reader.GetString(1)) : null;
    }
}

/// <summary>Runs before routing (a startup filter wraps the app's pipeline), so the request that finds a newer generation is routed by it.</summary>
internal sealed class SpikeFollow(SpikeSets sets) : IStartupFilter
{
    public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
    {
        app.Use(async (http, following) =>
        {
            await sets.FollowAsync(http.RequestAborted);
            await following(http);
        });
        next(app);
    };
}

/// <summary>The realtime messages the host would send.</summary>
internal sealed class SpikeRealtime : IRealtimePublisher
{
    public ConcurrentQueue<(Guid? TenantId, string Topic, string Type, object Payload)> Published { get; } = new();

    public Task PublishAsync(Guid? tenantId, string topic, string type, object payload, CancellationToken cancellationToken = default)
    {
        Published.Enqueue((tenantId, topic, type, payload));
        return Task.CompletedTask;
    }
}

/// <summary>Counts the queries EF compiles: a query its cache already has is not compiled again.</summary>
internal sealed class SpikeCompilations : IQueryExpressionInterceptor
{
    private int _count;

    public int Count => _count;

    public System.Linq.Expressions.Expression QueryCompilationStarting(System.Linq.Expressions.Expression queryExpression, QueryExpressionEventData eventData)
    {
        Interlocked.Increment(ref _count);
        return queryExpression;
    }
}
