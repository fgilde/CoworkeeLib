namespace Coworkee.Contracts.Chat;

/// <param name="Name">The group name, or the other person in a direct chat.</param>
/// <param name="Members">
/// Everyone in a direct or free group chat; empty for the chat of a group of the organisation (<see cref="GroupId"/>), whose members follow the group
/// and can be thousands: page through them with <c>GET /api/v1/chat/chats/{id}/members</c>.
/// </param>
[EntityPage("/chat?c={Id}")]
public sealed record ChatConversationDto(Guid Id, bool IsGroup, string Name, IReadOnlyList<ChatMemberDto> Members, string? LastMessage, DateTimeOffset? LastAt, int Unread)
{
    /// <summary>The group (organisation unit) whose chat this is; its members and name follow the group. Null for direct and free group chats.</summary>
    public Guid? GroupId { get; init; }

    /// <summary>How many people are in the chat.</summary>
    public int MemberCount { get; init; }

    /// <summary>
    /// The reader owns the group of this group's chat: he may delete answers of the assistant here, like the owners of a free group chat
    /// (<see cref="ChatMemberDto.IsOwner"/>). Only in what he loads himself; false in messages to all members.
    /// </summary>
    public bool OwnsGroup { get; init; }

    /// <summary>The call running in the chat, if any; <see cref="ChatEvents.Call"/> keeps it current.</summary>
    public ChatCallDto? Call { get; init; }

    /// <summary>The call the last message reports, so the list shows it in the reader's language instead of <see cref="LastMessage"/>.</summary>
    public ChatCallMessageDto? LastCall { get; init; }
}
