using Coworkee.Domain;

namespace Coworkee.Chat;

public sealed class ChatMember : Entity, IMultiTenant
{
    public Guid TenantId { get; set; }

    public Guid ConversationId { get; set; }

    public Guid UserId { get; set; }

    /// <summary>An admin of a free group chat: renames it, adds and removes people and makes others admins; the creator is the first.</summary>
    public bool IsOwner { get; set; }

    public DateTimeOffset JoinedAt { get; set; }

    /// <summary>Everything sent up to here counts as read by this member.</summary>
    public DateTimeOffset? LastReadAt { get; set; }

    /// <summary>
    /// The member took the chat off his list at this time. A direct chat comes back with the next message, the chat of a group when someone mentions him;
    /// both when he opens or writes in it again. Messages of a hidden chat count as unread for nobody and reach him live only once it is back.
    /// </summary>
    public DateTimeOffset? HiddenAt { get; set; }
}
