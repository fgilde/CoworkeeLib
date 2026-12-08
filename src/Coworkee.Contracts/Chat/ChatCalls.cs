namespace Coworkee.Contracts.Chat;

/// <summary>
/// A call of a chat: audio, video and screen sharing over LiveKit (<c>Coworkee:Chat:Calls</c>). One runs per chat at a time; it ends when the last
/// participant leaves. Sent as <see cref="ChatEvents.Call"/> on every change.
/// </summary>
/// <param name="Participants">Who is in the call now.</param>
/// <param name="Declined">Who declined the ring.</param>
/// <param name="Rings">The members get a ring (direct and free group chats); the chat of a group shows the running call only.</param>
/// <param name="EndedAt">Set once the call is over: the chat stops showing it.</param>
/// <param name="Busy">Members who did not want to be disturbed when it started: it does not ring for them (a direct call to such a member ends at once).</param>
/// <param name="Answered">Someone other than the one who started it joined.</param>
public sealed record ChatCallDto(
    Guid Id, Guid ConversationId, Guid StartedBy, DateTimeOffset StartedAt, bool Video, IReadOnlyList<Guid> Participants, IReadOnlyList<Guid> Declined, bool Rings,
    DateTimeOffset? EndedAt = null, IReadOnlyList<Guid>? Busy = null, bool Answered = false);

/// <summary>What the browser connects to the call with: the LiveKit address and an access token for the chat's room, valid for the current user only.</summary>
public sealed record ChatCallTokenDto(string Url, string Token, string Room, ChatCallDto Call);

/// <summary>The call a message of the chat reports (missed, or over with its duration); the message is from the one who started it.</summary>
public sealed record ChatCallMessageDto(Guid CallId, bool Missed, TimeSpan Duration, bool Video);

/// <summary>Calls can be started: configured on the server, switched on (<see cref="ChatSettings.CallsEnabled"/>) and granted (<see cref="ChatPermissions.Calls"/>).</summary>
/// <param name="RingTimeout">How long a call rings before it ends as missed (<c>Coworkee:Chat:Calls:RingTimeout</c>).</param>
public sealed record ChatCallStatusDto(bool Available, TimeSpan? RingTimeout = null);

/// <summary>Start a call (or join the running one) with the camera on or off.</summary>
public sealed record JoinChatCallRequest(bool Video = false);
