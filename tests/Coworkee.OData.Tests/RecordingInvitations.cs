using System.Collections.Concurrent;
using Coworkee.Identity.Domain;
using Coworkee.Identity.Users;

namespace Coworkee.OData.Tests;

public sealed class RecordingInvitations : IUserInvitations
{
    /// <summary>Whether a mail server is configured.</summary>
    public bool CanSend { get; set; } = true;

    /// <summary>The addresses invited.</summary>
    public ConcurrentQueue<string> Sent { get; set; } = new();

    public Task<bool> CanSendAsync(CancellationToken cancellationToken) => Task.FromResult(CanSend);

    public Task SendAsync(User user, CancellationToken cancellationToken)
    {
        Sent.Enqueue(user.Email!);
        return Task.CompletedTask;
    }
}
