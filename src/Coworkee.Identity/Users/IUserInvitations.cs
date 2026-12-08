using Coworkee.Identity.Domain;

namespace Coworkee.Identity.Users;

/// <summary>Invites a new user by mail to choose a password; the account module provides it. Without it (or without a mail server) nobody is invited.</summary>
public interface IUserInvitations
{
    /// <summary>Whether invitations can go out now: a mail server is configured for the current organisation.</summary>
    Task<bool> CanSendAsync(CancellationToken cancellationToken);

    Task SendAsync(User user, CancellationToken cancellationToken);
}
