using Coworkee.Domain;

namespace Coworkee.Chat;

/// <summary>A direct chat of two people (<see cref="DirectKey"/> set), a free group with a name, or the chat of a group (organisation unit) (<see cref="GroupId"/> set).</summary>
public sealed class ChatConversation : Entity, IMultiTenant
{
    public Guid TenantId { get; set; }

    public bool IsGroup { get; set; }

    public string? Name { get; set; }

    /// <summary>"{smaller id}:{larger id}" of a direct chat, so there is one per pair.</summary>
    public string? DirectKey { get; set; }

    /// <summary>
    /// The group (organisation unit) whose chat this is, one per group: its members are the group's members (<see cref="ChatViews.GroupMembersAsync"/>),
    /// its name the group's name, so both follow the group. <see cref="ChatMember"/> rows of such a chat only keep read marks, they grant nothing.
    /// </summary>
    public Guid? GroupId { get; set; }

    public Guid CreatedBy { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset? LastMessageAt { get; set; }

    public static string KeyOf(Guid a, Guid b) => a.CompareTo(b) < 0 ? $"{a:N}:{b:N}" : $"{b:N}:{a:N}";
}
