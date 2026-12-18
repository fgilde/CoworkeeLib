using Coworkee.Core.Security;
using Coworkee.DynamicEntities.Domain;
using Coworkee.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Coworkee.DynamicEntities.Runtime;

/// <summary>
/// What the database says about the schemas: the published ones with their versions (archived ones included, their tables and keys stay) and the
/// generation every host compares its model with. Tables that cannot be read (no migration yet, the database is away) are no schemas and one log line.
/// </summary>
public sealed partial class DynamicSchemaCatalog(IServiceScopeFactory scopes, HybridCache cache, ILogger<DynamicSchemaCatalog> logger)
{
    /// <summary>Dropped on every instance when a save changed a schema: what is cached of the schemas carries it.</summary>
    public const string CacheTag = "coworkee:dynamic-entities";

    private int _unreadableLogged;
    private int _stateReads;
    private int _schemaReads;

    /// <summary>How often the database was asked for the generation alone, and for the schemas: what the tests of the cost count.</summary>
    internal (int State, int Schemas) Reads => (Volatile.Read(ref _stateReads), Volatile.Read(ref _schemaReads));

    /// <summary>Every schema that has a published version, with all its versions. Empty when the tables cannot be read.</summary>
    public async Task<IReadOnlyList<(DynamicSchema Schema, IReadOnlyList<DynamicSchemaVersion> Versions)>> PublishedAsync(CancellationToken cancellationToken) =>
        (await ReadAsync(cancellationToken))?.Published ?? [];

    /// <summary>The stored generation, read from the database on every call; 0 without a row and when the table cannot be read.</summary>
    public async Task<long> GenerationAsync(CancellationToken cancellationToken) => await StoredAsync(cancellationToken) ?? 0;

    /// <summary>The stored generation; null when it cannot be read: then nobody knows whether anything changed.</summary>
    internal Task<long?> StoredAsync(CancellationToken cancellationToken) => WithDbAsync(async db =>
        (long?)(Interlocked.Increment(ref _stateReads) * 0 + await db.Set<DynamicEntityState>().AsNoTracking().Where(s => s.Id == DynamicEntityState.SingleId).Select(s => (long?)s.Generation).FirstOrDefaultAsync(cancellationToken) ?? 0),
        cancellationToken);

    /// <summary>
    /// The stored generation as the background follower and the requests that are not for records ask for it: remembered for <paramref name="lifetime"/> and asked again at once after a
    /// save changed a schema (<see cref="CacheTag"/>, on every instance with Redis).
    /// </summary>
    internal async Task<long?> RememberedAsync(TimeSpan lifetime, CancellationToken cancellationToken) => await cache.GetOrCreateAsync(
        CacheTag + ":generation", this, static async (self, ct) => await self.StoredAsync(ct),
        new HybridCacheEntryOptions { Expiration = lifetime, LocalCacheExpiration = lifetime, Flags = HybridCacheEntryFlags.DisableDistributedCache }, [CacheTag], cancellationToken);

    /// <summary>
    /// Generation and schemas of one moment; null when they cannot be read. The generation is read first: schemas a publish committed in between are
    /// then newer than their number says, and the next look at the number finds that out.
    /// </summary>
    internal Task<(long Generation, IReadOnlyList<(DynamicSchema Schema, IReadOnlyList<DynamicSchemaVersion> Versions)> Published)?> ReadAsync(CancellationToken cancellationToken) =>
        WithDbAsync<(long, IReadOnlyList<(DynamicSchema, IReadOnlyList<DynamicSchemaVersion>)>)?>(async db =>
        {
            Interlocked.Increment(ref _schemaReads);
            var generation = await db.Set<DynamicEntityState>().AsNoTracking().Where(s => s.Id == DynamicEntityState.SingleId).Select(s => (long?)s.Generation).FirstOrDefaultAsync(cancellationToken) ?? 0;
            var schemas = await db.Set<DynamicSchema>().AsNoTracking().Where(s => s.CurrentVersion > 0).OrderBy(s => s.Key).ToListAsync(cancellationToken);
            var ids = schemas.Select(s => s.Id).ToList();
            var versions = (await db.Set<DynamicSchemaVersion>().AsNoTracking().Where(v => ids.Contains(v.SchemaId)).OrderBy(v => v.Number).ToListAsync(cancellationToken)).ToLookup(v => v.SchemaId);
            return (generation, [.. schemas.Select(s => (s, (IReadOnlyList<DynamicSchemaVersion>)[.. versions[s.Id]]))]);
        }, cancellationToken);

    private async Task<T?> WithDbAsync<T>(Func<CoworkeeDbContext, Task<T?>> read, CancellationToken cancellationToken)
    {
        try
        {
            // the schemas belong to the installation: read whoever asks
            using var actor = CurrentUserScope.Begin(new ImpersonatedUser(null, null));
            await using var scope = scopes.CreateAsyncScope();
            var result = await read(scope.ServiceProvider.GetRequiredService<CoworkeeDbContext>());
            _unreadableLogged = 0;
            return result;
        }
        catch (Exception exception) when (exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            // e.g. before the migration that adds the tables, or while the database is away: the app runs, with the sets it has
            if (Interlocked.Exchange(ref _unreadableLogged, 1) == 0)
            {
                LogUnreadable(exception);
            }

            return default;
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The schemas of the dynamic entities cannot be read; the app keeps the entity sets it has until they can.")]
    private partial void LogUnreadable(Exception exception);
}
