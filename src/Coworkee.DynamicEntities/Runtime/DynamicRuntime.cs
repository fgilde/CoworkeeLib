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
    private bool _invalidate;
    private long _failedAt = long.MinValue / 2;
    private int _following;

    /// <summary>
    /// How long a change that failed, or a database that could not be asked, waits before the next try: every try may emit types, which stay in
    /// memory, and a database that is away is not asked by every request.
    /// </summary>
    internal TimeSpan RetryAfter { get; set; } = TimeSpan.FromSeconds(5);

    /// <summary>
    /// How long a request waits for a change of the sets another request began. After that it goes on with the sets the host has: a set that is
    /// unchanged answers as before, a column that left is a conflict (<see cref="DynamicSchemaChangedException"/>), a set that is new is not found yet.
    /// </summary>
    internal TimeSpan Wait { get; set; } = TimeSpan.FromSeconds(10);

    /// <summary>One change of the sets at a time; taken by a test that stands for a change under way.</summary>
    internal SemaphoreSlim Gate => _gate;

    /// <summary>For tests: called with the key of every set inside the change of the registry; what it throws, the library refused.</summary>
    internal Action<string>? Registering { get; set; }

    /// <summary>
    /// The schemas this host works with. <see cref="DynamicModelSnapshot.Generation"/> is the stored generation they were read at: a publish
    /// prepared from this snapshot is stale when the stored number is another one by then.
    /// </summary>
    // ponytail: the generation is a counter, not a hash of the schemas. A database restored from a backup that has the same number and other
    // schemas is not noticed: restart the hosts after a restore (or raise the generation, BumpAsync)
    public DynamicModelSnapshot Current => contexts.Current;

    /// <summary>The entity sets do not show <see cref="Current"/> yet: the last change of them failed and waits for its next try.</summary>
    internal bool IsBehind => !ReferenceEquals(_registered, contexts.Current);

    /// <summary>The set of a schema as the library has it; null when the schema is not served (unknown, archived, isolated).</summary>
    internal DynamicSetRegistration? Served(string key) => _served.GetValueOrDefault(key);

    /// <summary>The served sets by schema key; replaced as a whole by every change, so a consumer that built something from it compares the instance.</summary>
    internal IReadOnlyDictionary<string, DynamicSetRegistration> ServedSets => _served;

    /// <summary>Whether a schema is served under the name of this entity set, in any casing.</summary>
    internal bool ServesSet(string entitySet) => _served.Values.Any(s => string.Equals(s.Registration.EntitySet, entitySet, StringComparison.OrdinalIgnoreCase));

    /// <summary>Whether the app's code has an entity of this name: audit trail and realtime name an entity by its type's name.</summary>
    internal bool IsCompiled(string key) => (_compiled ??= Compiled()).Contains(key);

    /// <summary>Brings the host to the stored generation when it is behind, waiting for a change under way. Never throws but for a cancellation.</summary>
    public Task EnsureCurrentAsync(CancellationToken cancellationToken) => FollowAsync(Timeout.InfiniteTimeSpan, cancellationToken);

    /// <summary>
    /// As <see cref="EnsureCurrentAsync"/>, in the background and once at a time: for a caller that must not wait for the database or the change
    /// (a request to a set of the app's code).
    /// </summary>
    internal void Follow()
    {
        if (Interlocked.CompareExchange(ref _following, 1, 0) == 0)
        {
            _ = Task.Run(async () =>
            {
                try
                {
                    await EnsureCurrentAsync(CancellationToken.None);
                }
                finally
                {
                    Volatile.Write(ref _following, 0);
                }
            });
        }
    }

    /// <summary>
    /// <see cref="EnsureCurrentAsync"/> that waits at most <paramref name="wait"/> for a change of the sets someone else began.
    /// False: the wait ran out, the host is as it was.
    /// </summary>
    internal async Task<bool> FollowAsync(TimeSpan wait, CancellationToken cancellationToken)
    {
        // after a failure nobody asks for a while: no request reads a database that is away, none repeats a change that just failed
        if (BacksOff)
        {
            return true;
        }

        if (await catalog.StoredAsync(cancellationToken) is not { } stored)
        {
            Volatile.Write(ref _failedAt, Environment.TickCount64);
            return true;
        }

        if (stored == Current.Generation && !IsBehind)
        {
            return true;
        }

        // one change at a time; who comes meanwhile waits here and finds it done
        if (!await _gate.WaitAsync(wait, cancellationToken))
        {
            return false;
        }

        try
        {
            // done by the one before; it may have read a later number than this call did, so the number is asked again before anything is built
            if (BacksOff || (!IsBehind && (stored == Current.Generation || await catalog.StoredAsync(cancellationToken) == Current.Generation)))
            {
                return true;
            }

            try
            {
                if (await catalog.ReadAsync(cancellationToken) is not { } read)
                {
                    Volatile.Write(ref _failedAt, Environment.TickCount64);
                    return true;
                }

                if (read.Generation != Current.Generation)
                {
                    var next = DynamicTypeBuilder.Build(read.Published, Current, read.Generation);
                    foreach (var failure in next.Failures)
                    {
                        LogSchemaFailed(failure.Key, next.ByKey(failure.Key) is null ? "it is not served" : "it stays as it was", failure.Error.Code, failure.Error.Message);
                    }

                    // first the contexts: a request routed to a new type finds its model, one under way keeps the model it began with
                    contexts.Use(next);
                }

                if (IsBehind)
                {
                    await RegisterAsync(contexts.Current);
                }
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                Volatile.Write(ref _failedAt, Environment.TickCount64);
                LogFailed(exception, stored);
            }
        }
        finally
        {
            _gate.Release();
        }

        return true;
    }

    private bool BacksOff => Environment.TickCount64 - Volatile.Read(ref _failedAt) < (long)RetryAfter.TotalMilliseconds;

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
    /// the keys that point to it, and is no set; so does one whose name the app's code has and one the library refuses, and the sets that point
    /// to one of them do not show the way there.
    /// </summary>
    private async Task RegisterAsync(DynamicModelSnapshot snapshot)
    {
        var registry = services.GetRequiredService<ODataEntityRegistry>();
        var candidates = new List<DynamicSetModel>();
        foreach (var set in snapshot.Sets.Where(s => s.Schema.ArchivedAt is null))
        {
            if (Taken(registry, set.Schema) is { } reason)
            {
                LogIsolated(null, set.Schema.Key, reason);
            }
            else
            {
                candidates.Add(set);
            }
        }

        // what the library has of this host; a set it refuses leaves the candidates, and who points to it is described again
        var applied = new Dictionary<string, DynamicSetRegistration>(_served, StringComparer.Ordinal);
        // every pass but the last takes a set from the candidates
        for (var refused = true; refused;)
        {
            refused = false;
            var desired = new Dictionary<string, DynamicSetRegistration>(StringComparer.Ordinal);
            foreach (var set in candidates.ToList())
            {
                try
                {
                    desired[set.Schema.Key] = new DynamicSetRegistration(set, snapshot, key => candidates.Exists(c => c.Schema.Key == key));
                }
                catch (Exception exception)
                {
                    LogIsolated(exception, set.Schema.Key, exception.Message);
                    candidates.Remove(set);
                    refused = true;
                }
            }

            if (refused)
            {
                continue;
            }

            var changed = desired.Values.Where(d => !(applied.TryGetValue(d.Key, out var had) && had.ClrType == d.ClrType && had.Signature == d.Signature)).ToList();
            var gone = applied.Values.Where(b => !desired.ContainsKey(b.Key)).ToList();

            // before the sets: a request routed to a new set finds its permission defined. With PermissionMode.Owner the permissions of the owner
            // stay defined as long as a served set uses them, also when the owner itself is archived.
            // A grant of a permission that is not defined is ignored (IPermissionDefinitionManager.Expand) and counts again when a schema of that
            // key is served again: the same schema, because schemas are never deleted and their keys are unique (DynamicEntitiesModelContributor)
            _invalidate |= services.GetRequiredService<DynamicPermissionDefinitions>().Use(desired.Values.Select(d => d.Registration.Permission).Distinct()
                .Select(permission => snapshot.Sets.FirstOrDefault(s => DynamicEntitiesPermissions.View(s.Schema.Key) == permission)).OfType<DynamicSetModel>()
                .Select(holder => (holder.Schema.Key, DynamicSetRegistration.Title(holder.Schema))));
            if (_invalidate)
            {
                // the permissions of a user are remembered as the definitions of then gave them: an administrator would not hold the new ones.
                // Remembered until it worked: the definitions are not "changed" again for the next try
                await services.GetRequiredService<Coworkee.Identity.Permissions.PermissionCache>().InvalidateAsync(CancellationToken.None);
                _invalidate = false;
            }

            if (changed.Count == 0 && gone.Count == 0 && !_dirty)
            {
                break;
            }

            // also with nothing to change: a refresh the library could not finish is made up for by the next call
            _dirty = true;
            void Add(ODataEntityRegistry r, DynamicSetRegistration set)
            {
                Registering?.Invoke(set.Key);
                r.AddOrReplace(set.Registration, set.Configure);
            }

            try
            {
                await ODataRuntime.ApplyAsync(services, r =>
                {
                    gone.ForEach(set => r.Remove(set.Registration.EntitySet));
                    changed.ForEach(set => Add(r, set));
                });
                gone.ForEach(set => applied.Remove(set.Key));
                changed.ForEach(set => applied[set.Key] = set);
            }
            catch (Exception exception)
            {
                // ponytail: one refresh per set (about a second each) when the change as a whole is refused; only then is it known which set it was
                LogApplyFailed(exception);
                foreach (var set in gone)
                {
                    if (await IsolatedAsync(set.Key, r => r.Remove(set.Registration.EntitySet)))
                    {
                        applied.Remove(set.Key);
                    }
                }

                foreach (var set in changed)
                {
                    if (await IsolatedAsync(set.Key, r => Add(r, set)))
                    {
                        applied[set.Key] = set;
                    }
                    else
                    {
                        // once more without it: what it was before leaves the sets, and the sets that point to it hide the way
                        candidates.RemoveAll(c => c.Schema.Key == set.Key);
                        refused = true;
                    }
                }
            }

            _dirty = false;
        }

        // history, global search and attachments (Consumers/) build from ServedSets; webhooks, alerts, reports and transfer read the registry
        _served = applied;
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

        if (IsCompiled(schema.Key))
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
