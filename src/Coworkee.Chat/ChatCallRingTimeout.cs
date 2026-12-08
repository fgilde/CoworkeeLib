using Coworkee.Application;
using Coworkee.BackgroundJobs;
using Coworkee.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Coworkee.Chat;

/// <summary>
/// Runs <see cref="ChatCallOptions.RingTimeout"/> after a ringing call started, as the one who started it: a call nobody answered ends as missed
/// (<see cref="ChatCalls.RingOutAsync"/>). Under the lock of the chat, so an answer at the last moment either wins or comes after the end.
/// </summary>
internal sealed class ChatCallRingTimeout(CoworkeeDbContext db, ChatCalls calls, IDistributedLock locks) : IBackgroundJob<ChatCallRingTimeoutArgs>
{
    private static readonly TimeSpan LockWait = TimeSpan.FromSeconds(10);

    public async Task ExecuteAsync(ChatCallRingTimeoutArgs args, CancellationToken cancellationToken)
    {
        // a join or leave holding the lock that long: the sweep looks again within a minute
        await using var held = await locks.AcquireAsync(ChatCalls.Lock(args.ConversationId), LockWait, cancellationToken);
        if (held is not null
            && await db.Set<ChatCall>().SingleOrDefaultAsync(c => c.Id == args.CallId && c.EndedAt == null, cancellationToken) is { } call
            && await db.Set<ChatConversation>().SingleOrDefaultAsync(c => c.Id == args.ConversationId, cancellationToken) is { } conversation)
        {
            await calls.RingOutAsync(call, conversation, cancellationToken);
        }
    }
}

public sealed record ChatCallRingTimeoutArgs(Guid CallId, Guid ConversationId);
