namespace Coworkee.Contracts.Chat;

/// <summary>The user took a chat off his list (<see cref="ChatEvents.Hidden"/>).</summary>
public sealed record ChatHiddenDto(Guid ConversationId);
