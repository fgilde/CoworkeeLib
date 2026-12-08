using Coworkee.Application.Messaging;
using Coworkee.Contracts.Realtime;
using Coworkee.Core.Results;
using Coworkee.Core.Security;
using Coworkee.Infrastructure.Persistence;
using Microsoft.Extensions.Options;

namespace Coworkee.Realtime.Status;

/// <summary>The status of the current user; a change goes to the tenant on <see cref="PresenceEvents.Topic"/> after the commit.</summary>
internal sealed class UserStatusHandlers(
    CoworkeeDbContext db, UserPresence presence, RealtimePresence connections, ICurrentUser currentUser, IOptions<UserStatusOptions> options, IRealtimePublisher publisher,
    RealtimeChangeSink pending)
    : IHandler<SetUserStatusCommand, Result<UserStatusSetupDto>>,
      IHandler<SetUserAwayCommand, Result>,
      IHandler<GetUserStatusQuery, Result<UserStatusSetupDto>>,
      IHandler<GetPresenceQuery, Result<IReadOnlyList<PresenceDto>>>
{
    public async Task<Result<UserStatusSetupDto>> HandleAsync(SetUserStatusCommand command, CancellationToken cancellationToken)
    {
        if (currentUser is not { UserId: { } me, TenantId: { } tenantId })
        {
            return UserStatusErrors.NoTenant;
        }

        var row = await RowAsync(me, tenantId, cancellationToken);
        var key = command.Status is UserStatusKeys.Online ? null : command.Status;
        (row.Key, row.Text, row.Until) = key is null ? (null, null, null) : (key, string.IsNullOrWhiteSpace(command.Text) ? null : command.Text.Trim(), command.Until?.ToUniversalTime());
        await AnnounceAsync(row, tenantId, cancellationToken);
        return Setup(me, row);
    }

    public async Task<Result> HandleAsync(SetUserAwayCommand command, CancellationToken cancellationToken)
    {
        if (currentUser is not { UserId: { } me, TenantId: { } tenantId })
        {
            return UserStatusErrors.NoTenant;
        }

        // every window reports its idle state; only a change is written and sent
        var row = await RowAsync(me, tenantId, cancellationToken);
        if (row.Away != command.Away)
        {
            row.Away = command.Away;
            await AnnounceAsync(row, tenantId, cancellationToken);
        }

        return Result.Success();
    }

    public async Task<Result<UserStatusSetupDto>> HandleAsync(GetUserStatusQuery query, CancellationToken cancellationToken) =>
        currentUser.UserId is { } me ? Setup(me, await presence.RowAsync(me, cancellationToken)) : UserStatusErrors.NoTenant;

    public async Task<Result<IReadOnlyList<PresenceDto>>> HandleAsync(GetPresenceQuery query, CancellationToken cancellationToken) =>
        Result<IReadOnlyList<PresenceDto>>.Success(await presence.VisibleAsync(currentUser.TenantId, cancellationToken));

    private async Task<UserStatus> RowAsync(Guid me, Guid tenantId, CancellationToken cancellationToken)
    {
        if (await presence.RowAsync(me, cancellationToken) is { } row)
        {
            return row;
        }

        row = new UserStatus { TenantId = tenantId, UserId = me };
        db.Add(row);
        return row;
    }

    // with the commit of the change; others see what Shown makes of it (offline while appearing offline)
    private async Task AnnounceAsync(UserStatus row, Guid tenantId, CancellationToken cancellationToken)
    {
        var shown = presence.Shown(row.UserId, (await connections.OnlineAsync(tenantId)).Contains(row.UserId), row);
        if (db.ChangeTracker.HasChanges())
        {
            pending.Enqueue(tenantId, PresenceEvents.Topic, PresenceEvents.Changed, shown);
        }
        else
        {
            await publisher.PublishAsync(tenantId, PresenceEvents.Topic, PresenceEvents.Changed, shown, cancellationToken);
        }
    }

    private UserStatusSetupDto Setup(Guid me, UserStatus? row)
    {
        var value = options.Value;
        return new UserStatusSetupDto(value.Statuses, value.AutomaticAway, value.AllowAppearOffline, presence.Mine(me, row));
    }
}
