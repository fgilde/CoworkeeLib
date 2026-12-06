using Coworkee.Contracts.Chat;

namespace Coworkee.Client.Blazor.Chat;

public interface IChatApi
{
    /// <summary>The page size of people, groups and members.</summary>
    const int PageSize = 50;

    /// <summary>A page of people to chat with: those with a direct chat first, then the others by name; <paramref name="search"/> matches name and email.</summary>
    Task<IReadOnlyList<ChatContactDto>> GetContactsAsync(string? search = null, int skip = 0, int take = PageSize, CancellationToken cancellationToken = default);

    /// <summary>
    /// People to mention: the same people as <see cref="GetContactsAsync"/>, those whose first or last name starts with the first word of
    /// <paramref name="search"/> first, at most <paramref name="take"/>.
    /// </summary>
    Task<IReadOnlyList<ChatContactDto>> FindPeopleAsync(string? search, int take, CancellationToken cancellationToken = default);

    /// <summary>Takes a direct chat or the chat of a group off the user's list until a message for him or opening it brings it back.</summary>
    Task HideAsync(Guid conversationId, CancellationToken cancellationToken = default);

    /// <summary>A page of the user's groups whose chat he may open, by name.</summary>
    Task<IReadOnlyList<ChatGroupDto>> GetChatGroupsAsync(string? search = null, int skip = 0, int take = PageSize, CancellationToken cancellationToken = default);

    /// <summary>The chat of one of the user's groups, created on first use.</summary>
    Task<ChatConversationDto> OpenGroupChatAsync(Guid groupId, CancellationToken cancellationToken = default);

    /// <summary>A page of the people in a chat, by name.</summary>
    Task<IReadOnlyList<ChatMemberDto>> GetMembersAsync(Guid conversationId, string? search = null, int skip = 0, int take = PageSize, CancellationToken cancellationToken = default);

    /// <summary>Makes someone an admin of a free group chat or takes that back (admins only).</summary>
    Task<ChatConversationDto> SetOwnerAsync(Guid conversationId, Guid userId, bool isOwner, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ChatMessageDto>> GetConversationAsync(Guid userId, DateTimeOffset? before = null, CancellationToken cancellationToken = default);

    Task<ChatMessageDto> SendAsync(Guid userId, string text, CancellationToken cancellationToken = default);

    Task MarkReadAsync(Guid userId, CancellationToken cancellationToken = default);

    Task<int> GetUnreadCountAsync(CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ChatConversationDto>> GetChatsAsync(CancellationToken cancellationToken = default);

    Task<ChatConversationDto> GetChatAsync(Guid conversationId, CancellationToken cancellationToken = default);

    Task<ChatConversationDto> OpenDirectAsync(Guid userId, CancellationToken cancellationToken = default);

    Task<ChatConversationDto> CreateGroupAsync(string name, IReadOnlyList<Guid> memberIds, CancellationToken cancellationToken = default);

    Task<ChatConversationDto> RenameAsync(Guid conversationId, string name, CancellationToken cancellationToken = default);

    Task<ChatConversationDto> AddMembersAsync(Guid conversationId, IReadOnlyList<Guid> userIds, CancellationToken cancellationToken = default);

    Task RemoveMemberAsync(Guid conversationId, Guid userId, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ChatMessageDto>> GetMessagesAsync(Guid conversationId, DateTimeOffset? before = null, string? search = null, CancellationToken cancellationToken = default);

    Task<ChatMessageDto> GetMessageAsync(Guid messageId, CancellationToken cancellationToken = default);

    Task<ChatMessageDto> PostAsync(Guid conversationId, PostChatMessageRequest message, CancellationToken cancellationToken = default);

    Task<ChatMessageDto> EditAsync(Guid messageId, string html, CancellationToken cancellationToken = default);

    Task DeleteAsync(Guid messageId, CancellationToken cancellationToken = default);

    Task<ChatMessageDto> ReactAsync(Guid messageId, string emoji, CancellationToken cancellationToken = default);

    Task MarkChatReadAsync(Guid conversationId, CancellationToken cancellationToken = default);

    Task TypingAsync(Guid conversationId, CancellationToken cancellationToken = default);
}
