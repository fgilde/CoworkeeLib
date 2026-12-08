using Coworkee.Identity.Domain;
using Coworkee.Identity.Users;
using Coworkee.Mailing;

namespace Coworkee.Account.Users;

/// <summary>The invitation mail of the users list (<see cref="SendInvitation"/>), for users created elsewhere, e.g. by an import.</summary>
internal sealed class UserInvitations(IAccountMailer mailer, IMailSender mails) : IUserInvitations
{
    public Task<bool> CanSendAsync(CancellationToken cancellationToken) => mails.IsConfiguredAsync(cancellationToken);

    public Task SendAsync(User user, CancellationToken cancellationToken) => mailer.SendInvitationAsync(user, cancellationToken);
}
