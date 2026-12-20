namespace Coworkee.Application.Ai;

/// <summary>
/// The assistant answering in a chat of people (a message that mentions <c>@AI</c>), for the chat module without depending on the AI module.
/// It acts as the current user: his permission to use the assistant, his rights in every tool it calls; it only reads, never changes data.
/// </summary>
public interface IAiChatResponder
{
    /// <summary>Whether the current user may ask the assistant: it is configured and switched on, and he may use it.</summary>
    Task<bool> IsAvailableAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Answers the last turn of <paramref name="history"/> (oldest first). <paramref name="onText"/> gets the text as it arrives.
    /// Expected failures (switched off, not allowed, busy, the provider failing) come back as <see cref="AiChatReply.Error"/>, never as exception.
    /// </summary>
    Task<AiChatReply> AnswerAsync(IReadOnlyList<AiChatTurn> history, Func<string, Task> onText, CancellationToken cancellationToken);
}

/// <param name="Author">The name of the person who wrote it; ignored for the assistant's own turns.</param>
/// <param name="Files">Files of the turn: pictures and PDFs go to the model where the provider takes them, text files as text, others as a note.</param>
public sealed record AiChatTurn(string Author, string Text, bool FromAssistant = false, IReadOnlyList<AiChatFile>? Files = null);

/// <param name="Content">Empty for a file above <see cref="MaxBytes"/>: the model gets a note naming it.</param>
/// <param name="Label">A text the model reads right before the file, e.g. what an example picture shows.</param>
public sealed record AiChatFile(string Name, string ContentType, ReadOnlyMemory<byte> Content, string? Label = null)
{
    /// <summary>The largest file passed to the model.</summary>
    public const int MaxBytes = 10 * 1024 * 1024;
}

/// <param name="Error">Why there is no answer, as a text for the people in the chat; null when <paramref name="Text"/> is the answer.</param>
public sealed record AiChatReply(string Text, string? Error = null);
