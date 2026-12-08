using Coworkee.Application;
using Coworkee.Application.Authorization;
using Coworkee.Application.Messaging;
using Coworkee.Contracts.Chat;
using Coworkee.Core.Results;
using Microsoft.Extensions.Options;

namespace Coworkee.Chat;

/// <summary>
/// Calls of the current user. Changes save in the handler, under the lock of the chat: the next join must see this one, and the members hear of it
/// only once it is stored (as everywhere in the chat).
/// </summary>
internal sealed class ChatCallHandlers(ChatViews views, ChatCalls calls, LiveKit liveKit, IDistributedLock locks, IPermissionChecker permissions, IOptions<ChatOptions> options)
    : IHandler<JoinChatCallCommand, Result<ChatCallTokenDto>>,
      IHandler<LeaveChatCallCommand, Result>,
      IHandler<DeclineChatCallCommand, Result>,
      IHandler<GetChatCallStatusQuery, Result<ChatCallStatusDto>>
{
    private static readonly TimeSpan LockWait = TimeSpan.FromSeconds(10);

    public async Task<Result<ChatCallTokenDto>> HandleAsync(JoinChatCallCommand command, CancellationToken cancellationToken)
    {
        if (!await calls.AvailableAsync(cancellationToken))
        {
            return ChatErrors.CallsOff;
        }

        if (await views.FindAsync(command.ConversationId, cancellationToken) is not { } conversation)
        {
            return ChatErrors.NotFound;
        }

        await using var held = await locks.AcquireAsync(ChatCalls.Lock(conversation.Id), LockWait, cancellationToken);
        if (held is null)
        {
            return ChatErrors.CallBusy;
        }

        var me = views.Me;
        var call = await calls.JoinAsync(conversation, me, command.Video, cancellationToken);
        var room = LiveKit.Room(conversation.Id);
        // over already (the other one does not want to be disturbed): nothing to connect to
        if (call.EndedAt is not null)
        {
            return new ChatCallTokenDto(options.Value.Calls.Url!, string.Empty, room, await calls.ToDtoAsync(call, conversation, cancellationToken));
        }

        var name = (await views.NamesAsync([me], cancellationToken)).GetValueOrDefault(me, string.Empty);
        return new ChatCallTokenDto(options.Value.Calls.Url!, liveKit.JoinToken(room, me, name), room, await calls.ToDtoAsync(call, conversation, cancellationToken));
    }

    public Task<Result> HandleAsync(LeaveChatCallCommand command, CancellationToken cancellationToken) =>
        ChangeAsync(command.ConversationId, (call, conversation) => calls.LeaveAsync(call, conversation, [views.Me], cancellationToken), cancellationToken);

    public Task<Result> HandleAsync(DeclineChatCallCommand command, CancellationToken cancellationToken) =>
        ChangeAsync(command.ConversationId, (call, conversation) => calls.DeclineAsync(call, conversation, views.Me, cancellationToken), cancellationToken);

    public async Task<Result<ChatCallStatusDto>> HandleAsync(GetChatCallStatusQuery query, CancellationToken cancellationToken) =>
        new ChatCallStatusDto(await permissions.IsGrantedAsync(ChatPermissions.Calls, cancellationToken) && await calls.AvailableAsync(cancellationToken), options.Value.Calls.RingTimeout);

    // a call that ended meanwhile (the other side hung up first) is no failure: the user wanted out anyway
    private async Task<Result> ChangeAsync(Guid conversationId, Func<ChatCall, ChatConversation, Task> change, CancellationToken cancellationToken)
    {
        if (await views.FindAsync(conversationId, cancellationToken) is not { } conversation)
        {
            return ChatErrors.NotFound;
        }

        await using var held = await locks.AcquireAsync(ChatCalls.Lock(conversation.Id), LockWait, cancellationToken);
        if (held is null)
        {
            return ChatErrors.CallBusy;
        }

        if (await calls.RunningAsync(conversation.Id, cancellationToken) is { } call)
        {
            await change(call, conversation);
        }

        return Result.Success();
    }
}
