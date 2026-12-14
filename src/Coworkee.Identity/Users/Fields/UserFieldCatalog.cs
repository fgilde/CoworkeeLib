using Coworkee.Contracts.Configuration;
using Coworkee.Core.Security;
using Coworkee.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Coworkee.Identity.Users.Fields;

/// <summary>
/// The user fields in force: built-ins, the code's and the admin page's, merged on every call. The rows of <c>cw.UserFields</c> are cached for 15 seconds
/// and dropped at once when a save changes one (<see cref="CacheTag"/>, on every instance with Redis).
/// </summary>
public sealed partial class UserFieldCatalog(
    HybridCache cache, IServiceScopeFactory scopes, IOptionsMonitor<UserFieldOptions> code, IOptionsMonitor<RegistrationOptions> registration,
    ILogger<UserFieldCatalog> logger)
{
    public const string CacheTag = "coworkee:user-fields";

    private static readonly HybridCacheEntryOptions Entry = new()
    {
        Expiration = TimeSpan.FromSeconds(15),
        LocalCacheExpiration = TimeSpan.FromSeconds(15),
        Flags = HybridCacheEntryFlags.DisableDistributedCache,
    };

    private int _unreadableLogged;

    public async ValueTask<UserFieldSet> GetAsync(CancellationToken cancellationToken)
    {
        var rows = await cache.GetOrCreateAsync(CacheTag, this, static (self, ct) => self.RowsAsync(ct), Entry, [CacheTag], cancellationToken);
        return With(rows);
    }

    /// <summary>The fields with <paramref name="rows"/> instead of the cached ones (the admin requests merge the rows they change).</summary>
    public UserFieldSet With(IReadOnlyList<UserField> rows) => UserFieldMerge.Merge(code.CurrentValue, rows, registration.CurrentValue);

    private async ValueTask<List<UserField>> RowsAsync(CancellationToken cancellationToken)
    {
        try
        {
            using var actor = CurrentUserScope.Begin(new ImpersonatedUser(null, null));
            await using var scope = scopes.CreateAsyncScope();
            return await scope.ServiceProvider.GetRequiredService<CoworkeeDbContext>().Set<UserField>().AsNoTracking().ToListAsync(cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // e.g. before the migration that adds the table: the built-in and code fields keep working
            if (Interlocked.Exchange(ref _unreadableLogged, 1) == 0)
            {
                LogRowsUnreadable(exception);
            }

            return [];
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The user fields of the admin page cannot be read; only the built-in fields and those of the code apply.")]
    private partial void LogRowsUnreadable(Exception exception);
}
