using Coworkee.Domain;

namespace Coworkee.Chat;

/// <summary>A call of a chat: running while <see cref="EndedAt"/> is empty, one per chat at a time. Its people are <see cref="ChatCallParticipant"/> rows.</summary>
public sealed class ChatCall : Entity, IMultiTenant
{
    public Guid TenantId { get; set; }

    public Guid ConversationId { get; set; }

    public Guid StartedBy { get; set; }

    public DateTimeOffset StartedAt { get; set; }

    /// <summary>Someone other than the one who started it joined: the call was answered.</summary>
    public DateTimeOffset? AnsweredAt { get; set; }

    public DateTimeOffset? EndedAt { get; set; }

    /// <summary>Started with the camera on.</summary>
    public bool Video { get; set; }
}

/// <summary>Someone in a call (joined, not left), who was in it (left), or who declined its ring.</summary>
public sealed class ChatCallParticipant : Entity, IMultiTenant
{
    public Guid TenantId { get; set; }

    public Guid CallId { get; set; }

    public Guid UserId { get; set; }

    /// <summary>The last time he joined; a rejoin after leaving sets it again.</summary>
    public DateTimeOffset? JoinedAt { get; set; }

    public DateTimeOffset? LeftAt { get; set; }

    public DateTimeOffset? DeclinedAt { get; set; }

    /// <summary>He did not want to be disturbed when the call started: it did not ring for him.</summary>
    public bool Busy { get; set; }

    public bool InCall => JoinedAt is not null && LeftAt is null;
}
