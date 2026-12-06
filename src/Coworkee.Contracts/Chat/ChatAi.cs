namespace Coworkee.Contracts.Chat;

/// <summary>
/// The assistant in a chat of people: a message that mentions it (<see cref="ChatMentionItem.Ai"/>) gets its answer as a message of
/// <see cref="UserId"/>, a reply to the mentioning message, while <see cref="ChatEvents.Ai"/> shows it thinking and writing.
/// </summary>
public static class ChatAi
{
    /// <summary>The sender (<see cref="ChatMessageDto.FromUserId"/>) of the assistant's messages; no user has this id.</summary>
    public static readonly Guid UserId = new("00000000-0000-0000-0000-0000000000a1");

    /// <summary>What the editor inserts for the assistant.</summary>
    public static readonly ChatMentionItem Mention = new(ChatMentionItem.Ai, "ai", "AI");

    /// <summary>The start of a message of the assistant that says why there is no answer.</summary>
    public const string FailurePrefix = "⚠️ ";

    /// <summary>After <see cref="FailurePrefix"/>: the server stopped while the answer was written (a restart).</summary>
    public const string Aborted = "Answer aborted, please ask again.";

    /// <summary>After <see cref="FailurePrefix"/>: the person who asked is over the assistant's rate limit.</summary>
    public const string TooMany = "Too many questions to the assistant in a short time. Please wait a moment and ask again.";
}

/// <summary>The assistant works on an answer to <see cref="ReplyToId"/>, asked by <see cref="AskedBy"/>.</summary>
/// <param name="Text">The answer so far (empty while it thinks).</param>
/// <param name="Done">The answer is there (as <see cref="ChatEvents.Message"/>) or failed: the chat stops showing it working.</param>
public sealed record ChatAiStateDto(Guid ConversationId, Guid ReplyToId, Guid AskedBy, string Text, bool Done);
