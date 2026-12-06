namespace Coworkee.Contracts.Ai;

/// <param name="Id">For a new conversation: the id the client chose, e.g. for a draft that is shown before its first message creates it.</param>
public sealed record AiSessionRequest(string? Title, Guid? Id = null);
