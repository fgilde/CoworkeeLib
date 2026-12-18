using System.Data.Common;
using Coworkee.Contracts.DynamicEntities;
using Coworkee.Core.Security;
using Coworkee.DynamicEntities.Consumers;
using Coworkee.DynamicEntities.Domain;
using Coworkee.DynamicEntities.Persistence;
using Coworkee.Infrastructure.Persistence;
using Coworkee.OData;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Coworkee.DynamicEntities.Runtime;

/// <summary>
/// Keeps this host on the stored generation of the schemas: when the number in the database is another one than the host's, the schemas are read,
/// their record types built, and the entity sets, their permissions and the contexts changed, without a restart. Asked at startup, before every
/// request to a route of the sets, in the background, and by whoever just published.
/// </summary>
/// <remarks>
/// Nothing here stops the app or fails a request. Tables that cannot be read leave the host as it is. A schema that cannot be read or mapped
/// (<see cref="DynamicModelSnapshot"/>: written by a newer library, broken text) stays as it was or is left out; a schema whose name the app's
/// code took meanwhile, or whose set the library refuses, is not served. Each is logged with its key, the others are served. A change that failed
/// as a whole is tried again by the next call, not before <see cref="RetryAfter"/> passed.
/// </remarks>
public sealed partial class DynamicRuntime(
    IServiceProvider services, DynamicContexts contexts, DynamicSchemaCatalog catalog,
    IEnumerable<IEntitySetNameReservation> reservations, ILogger<DynamicRuntime> logger) : IDisposable
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private volatile IReadOnlyDictionary<string, DynamicSetRegistration> _served = new Dictionary<string, DynamicSetRegistration>();
    private volatile DynamicModelSnapshot _registered = DynamicModelSnapshot.Empty;
    private HashSet<string>? _compiled;
    private bool _dirty;
    private long _retryAt;

    /// <summary>How long a change that failed as a whole waits before it is tried again: every try may emit types, which stay in memory.</summary>
    internal TimeSpan RetryAfter { get; set; } = TimeSpan.FromSeconds(5);

    /// <summary>
    /// The schemas this host works with. <see cref="DynamicModelSnapshot.Generation"/> is the stored generation they were read at: a publish
    /// prepared from this snapshot is stale when the stored number is another one by then.
    /// </summary>
    public DynamicModelSnapshot Current => contexts.Current;

    /// <summary>The entity sets do not show <see cref="Current"/> yet: the last change of them failed and waits for its next try.</summary>
    internal bool IsBehind => !ReferenceEquals(_registered, contexts.Current);

    /// <summary>The set of a schema as the library has it; null when the schema is not served (unknown, archived, isolated).</summary>
    internal DynamicSetRegistration? Served(string key) => _served.GetValueOrDefault(key);

    /// <summary>Whether a schema is served under the name of this entity set, in any casing.</summary>
    internal bool ServesSet(string entitySet) => _served.Values.Any(s => string.Equals(s.Registration.EntitySet, entitySet, StringComparison.OrdinalIgnoreCase));

    /// <summary>Brings the host to the stored generation when it is behind. Never throws but for a cancellation.</summary>
    public async Task EnsureCurrentAsync(CancellationToken cancellationToken)
    {
        if (await catalog.StoredAsync(cancellationToken) is not { } stored || (stored == Current.Generation && !IsBehind))
        {
            return;
        }

        // requests that come while the sets are built wait here and find them done
        await _gate.WaitAsync(cancellationToken);
        try
        {
            if ((stored == Current.Generation && !IsBehind) || Environment.TickCount64 < _retryAt)
            {
                return;
            }

            try
            {
                if (stored != Current.Generation && await catalog.ReadAsync(cancellationToken) is { } read && read.Generation != Current.Generation)
                {
                    var next = DynamicTypeBuilder.Build(read.Published, Current, read.Generation);
                    foreach (var failure in next.Failures)
                    {
                        LogSchemaFailed(failure.Key, next.ByKey(failure.Key) is null ? "it is not served" : "it stays as it was", failure.Error.Code, failure.Error.Message);
                    }

                    // first the contexts: a request routed to a new type finds its model, one under way keeps the model it began with
                    contexts.Use(next);
                }

                await RegisterAsync(contexts.Current);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                _retryAt = Environment.TickCount64 + (long)RetryAfter.TotalMilliseconds;
                LogFailed(exception, stored);
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>
    /// Raises the stored generation by one in the transaction of <paramref name="db"/> (the caller's publish): one statement, so two publishes at
    /// once count two. Returns the new number. The hosts follow it; the caller's own with <see cref="EnsureCurrentAsync"/> after its commit.
    /// </summary>
    public async Task<long> BumpAsync(CoworkeeDbContext db, CancellationToken cancellationToken = default)
    {
        var state = db.Set<DynamicEntityState>().Where(s => s.Id == DynamicEntityState.SingleId);
        Task<int> RaiseAsync() => state.ExecuteUpdateAsync(s => s.SetProperty(x => x.Generation, x => x.Generation + 1), cancellationToken);
        if (await RaiseAsync() == 0)
        {
            // no row yet is generation 0. Someone else may add it right now: then the row is there and is raised
            const string Savepoint = "dynamic_generation";
            var transaction = db.Database.CurrentTransaction;
            if (transaction is not null)
            {
                await transaction.CreateSavepointAsync(Savepoint, cancellationToken);
            }

            try
            {
                var entity = db.Model.FindEntityType(typeof(DynamicEntityState))!;
                var sql = db.GetService<ISqlGenerationHelper>();
                // names of the model, no input
#pragma warning disable EF1002
                await db.Database.ExecuteSqlRawAsync(
                    $"INSERT INTO {sql.DelimitIdentifier(entity.GetTableName()!, entity.GetSchema())} ({sql.DelimitIdentifier(nameof(DynamicEntityState.Id))}, {sql.DelimitIdentifier(nameof(DynamicEntityState.Generation))}) VALUES ({DynamicEntityState.SingleId}, 1)",
                    cancellationToken);
#pragma warning restore EF1002
            }
            catch (DbException)
            {
                if (transaction is not null)
                {
                    await transaction.RollbackToSavepointAsync(Savepoint, cancellationToken);
                }

                if (await RaiseAsync() == 0)
                {
                    throw;
                }
            }
        }

        return await state.AsNoTracking().Select(s => s.Generation).FirstAsync(cancellationToken);
    }

    public void Dispose() => _gate.Dispose();

    /// <summary>
    /// Shows the sets of <paramref name="snapshot"/> to the library: every schema that is not archived becomes its entity set (added, replaced when
    /// its type or its rules changed, removed when it left), all in one change of the registry. An archived schema keeps its type, its table and
    /// the keys that point to it, and is no set.
    /// </summary>
    private async Task RegisterAsync(DynamicModelSnapshot snapshot)
    {
        var registry = services.GetRequiredService<ODataEntityRegistry>();
        var desired = new Dictionary<string, DynamicSetRegistration>(StringComparer.Ordinal);
        foreach (var set in snapshot.Sets.Where(s => s.Schema.ArchivedAt is null))
        {
            try
            {
                if (Taken(registry, set.Schema) is { } reason)
                {
                    LogIsolated(null, set.Schema.Key, reason);
                }
                else
                {
                    desired[set.Schema.Key] = new DynamicSetRegistration(set, snapshot);
                }
            }
            catch (Exception exception)
            {
                LogIsolated(exception, set.Schema.Key, exception.Message);
            }
        }

        var before = _served;
        var changed = desired.Values.Where(d => !(before.TryGetValue(d.Key, out var had) && had.ClrType == d.ClrType && had.Signature == d.Signature)).ToList();
        var gone = before.Values.Where(b => !desired.ContainsKey(b.Key)).Select(b => b.Registration.EntitySet).ToList();

        // before the sets: a request routed to a new set finds its permission defined
        if (services.GetRequiredService<DynamicPermissionDefinitions>().Use(desired.Values.Select(d => d.Registration.Permission).Distinct()
            .Select(permission => snapshot.Sets.FirstOrDefault(s => DynamicEntitiesPermissions.View(s.Schema.Key) == permission)).OfType<DynamicSetModel>()
            .Select(holder => (holder.Schema.Key, DynamicSetRegistration.Title(holder.Schema)))))
        {
            // the permissions of a user are remembered as the definitions of then gave them: an administrator would not hold the new ones
            await services.GetRequiredService<Coworkee.Identity.Permissions.PermissionCache>().InvalidateAsync(CancellationToken.None);
        }

        if (changed.Count > 0 || gone.Count > 0 || _dirty)
        {
            // also with nothing to change: a refresh the library could not finish is made up for by the next call
            _dirty = true;
            try
            {
                await ODataRuntime.ApplyAsync(services, r =>
                {
                    gone.ForEach(set => r.Remove(set));
                    changed.ForEach(set => r.AddOrReplace(set.Registration, set.Configure));
                });
            }
            catch (Exception exception)
            {
                // ponytail: one refresh per set (about a second each) when the change as a whole is refused; only then is it known which set it was
                LogApplyFailed(exception);
                foreach (var set in gone)
                {
                    await IsolatedAsync(set, r => r.Remove(set));
                }

                foreach (var set in changed)
                {
                    if (!await IsolatedAsync(set.Key, r => r.AddOrReplace(set.Registration, set.Configure)))
                    {
                        desired.Remove(set.Key);
                    }
                }
            }

            _dirty = false;
        }

        // Task 14: what does not read the registry by itself gets the sets here (changed, gone)
        _served = desired;
        _registered = snapshot;
    }

    private async Task<bool> IsolatedAsync(string name, Action<ODataEntityRegistry> change)
    {
        try
        {
            await ODataRuntime.ApplyAsync(services, change);
            return true;
        }
        catch (Exception exception)
        {
            LogIsolated(exception, name, exception.Message);
            return false;
        }
    }

    /// <summary>Why the schema cannot be a set now although the rules let it be one when it was made: the app's code took its name since.</summary>
    private string? Taken(ODataEntityRegistry registry, DynamicSchema schema)
    {
        if (registry.Entities.Any(e => !typeof(DynamicRecord).IsAssignableFrom(e.EntityType) && string.Equals(e.EntitySet, schema.EntitySet, StringComparison.OrdinalIgnoreCase)))
        {
            return $"the app's code has an entity set '{schema.EntitySet}'";
        }

        if ((_compiled ??= Compiled()).Contains(schema.Key))
        {
            return $"the app's code has an entity '{schema.Key}'";
        }

        return DynamicDefinitionRules.Reserved(reservations, schema.Key, schema.EntitySet).FirstOrDefault() is { } reserved
            ? $"another feature of the app reads the name '{reserved}' as its own (a report source)"
            : null;
    }

    // audit trail and realtime name an entity by its type's name
    private HashSet<string> Compiled()
    {
        using var actor = CurrentUserScope.Begin(new ImpersonatedUser(null, null));
        using var scope = services.CreateScope();
        return scope.ServiceProvider.GetRequiredService<CoworkeeDbContext>().Model.GetEntityTypes().Select(t => t.ClrType.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "The schema '{Key}' cannot be built as it is stored, {Outcome}; the other schemas are not affected. {Code}: {Reason}")]
    private partial void LogSchemaFailed(string key, string outcome, string code, string reason);

    [LoggerMessage(Level = LogLevel.Error, Message = "The schema '{Key}' is not served as an entity set, the other schemas are: {Reason}")]
    private partial void LogIsolated(Exception? exception, string key, string reason);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The entity sets of the schemas could not be changed in one step; they are changed one by one.")]
    private partial void LogApplyFailed(Exception exception);

    [LoggerMessage(Level = LogLevel.Error, Message = "Following the schemas to generation {Generation} failed; the app keeps the entity sets it has and tries again.")]
    private partial void LogFailed(Exception exception, long generation);
}
