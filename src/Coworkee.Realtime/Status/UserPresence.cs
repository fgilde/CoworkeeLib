using Coworkee.Contracts.Realtime;
using Coworkee.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Coworkee.Realtime.Status;

/// <summary>
/// What others see of people: online with the chosen status or away, or offline (no connection, or appearing offline). Rows are read by user id across
/// tenants, so it also works where no user is signed in (a hub connection opening).
/// </summary>
public sealed class UserPresence(CoworkeeDbContext db, RealtimePresence presence, IOptions<UserStatusOptions> options, TimeProvider clock)
{
    /// <summary>The people of the tenant others see online, with their status.</summary>
    public async Task<IReadOnlyList<PresenceDto>> VisibleAsync(Guid? tenantId, CancellationToken cancellationToken)
    {
        var online = await presence.OnlineAsync(tenantId);
        var rows = await RowsAsync(online, cancellationToken);
        return [.. online.Select(id => Shown(id, true, rows.GetValueOrDefault(id))).Where(p => p.Online)];
    }

    /// <summary>What others see of <paramref name="userId"/> now.</summary>
    public async Task<PresenceDto> OfAsync(Guid userId, Guid? tenantId, CancellationToken cancellationToken) =>
        Shown(userId, (await presence.OnlineAsync(tenantId)).Contains(userId), await RowAsync(userId, cancellationToken));

    /// <summary>The own status as chosen (also while appearing offline), for the status menu.</summary>
    internal PresenceDto Mine(Guid userId, UserStatus? row)
    {
        var chosen = Chosen(row);
        return new PresenceDto(userId, true, chosen?.Key, chosen?.Text, chosen?.Until, row?.Away == true && options.Value.AutomaticAway is not null);
    }

    /// <summary>Who of <paramref name="userIds"/> chose a status that does not want to be disturbed (calls do not ring, notifications are silent).</summary>
    public async Task<IReadOnlySet<Guid>> DoNotDisturbAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken)
    {
        var keys = options.Value.Statuses.Where(s => s.DoNotDisturb).Select(s => s.Key).ToList();
        if (keys.Count == 0 || userIds.Count == 0)
        {
            return new HashSet<Guid>();
        }

        // the end is compared here: SQLite compares no DateTimeOffset
        var rows = await db.Set<UserStatus>().IgnoreQueryFilters().AsNoTracking()
            .Where(s => userIds.Contains(s.UserId) && s.Key != null && keys.Contains(s.Key)).ToListAsync(cancellationToken);
        return rows.Where(r => Chosen(r) is not null).Select(r => r.UserId).ToHashSet();
    }

    /// <summary>What others see of a person with this row; appearing offline is offline, a status the app no longer registers is none.</summary>
    internal PresenceDto Shown(Guid userId, bool online, UserStatus? row)
    {
        var chosen = Chosen(row);
        return !online || chosen?.Key == UserStatusKeys.Offline
            ? new PresenceDto(userId, false)
            : new PresenceDto(userId, true, chosen?.Key, chosen?.Text, chosen?.Until, row?.Away == true && options.Value.AutomaticAway is not null);
    }

    internal Task<UserStatus?> RowAsync(Guid userId, CancellationToken cancellationToken) =>
        db.Set<UserStatus>().IgnoreQueryFilters().SingleOrDefaultAsync(s => s.UserId == userId, cancellationToken);

    private UserStatus? Chosen(UserStatus? row) =>
        row?.Key is { } key && options.Value.Allows(key) && (row.Until is null || row.Until > clock.GetUtcNow()) ? row : null;

    private async Task<Dictionary<Guid, UserStatus>> RowsAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken) =>
        userIds.Count == 0
            ? []
            : await db.Set<UserStatus>().IgnoreQueryFilters().AsNoTracking().Where(s => userIds.Contains(s.UserId)).ToDictionaryAsync(s => s.UserId, cancellationToken);
}
