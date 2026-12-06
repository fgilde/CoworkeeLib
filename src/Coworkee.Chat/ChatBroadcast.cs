using Coworkee.Contracts.Realtime;
using Coworkee.Realtime;

namespace Coworkee.Chat;

/// <summary>Sends a chat event to the own topic of each member, so every tab of every member follows.</summary>
// ponytail: one realtime message per member; a topic per chat when chats of groups with thousands of members get busy
internal sealed class ChatBroadcast(IRealtimePublisher realtime, ChatViews views)
{
    public async Task SendAsync(IEnumerable<Guid> userIds, string type, object payload, CancellationToken cancellationToken)
    {
        foreach (var userId in userIds.Distinct())
        {
            await realtime.PublishAsync(views.TenantId, RealtimeTopics.User(userId), type, payload, cancellationToken);
        }
    }

    /// <summary>To every member who has the chat on his list: one who hid it hears nothing until it is back.</summary>
    public async Task ToMembersAsync(Guid conversationId, string type, object payload, CancellationToken cancellationToken)
    {
        var hidden = await views.HiddenMembersAsync(conversationId, cancellationToken);
        await SendAsync((await views.MemberIdsAsync(conversationId, cancellationToken)).Where(id => !hidden.Contains(id)), type, payload, cancellationToken);
    }
}
