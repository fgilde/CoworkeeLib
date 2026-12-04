namespace Coworkee.Contracts.Chat;

/// <summary>A group (organisation unit) of the signed-in user whose chat he may open; <paramref name="ConversationId"/> once someone opened it.</summary>
public sealed record ChatGroupDto(Guid GroupId, string Name, Guid? ConversationId);
