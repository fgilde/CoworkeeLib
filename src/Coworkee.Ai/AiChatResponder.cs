using Coworkee.Application.Ai;
using Coworkee.Contracts.Ai;
using Microsoft.Extensions.AI;

namespace Coworkee.Ai;

/// <summary>
/// The assistant mentioned in a chat of people: one turn of <see cref="AiChat"/> as the current user (the one who mentioned it) with the tools that
/// read only, as nobody in the chat could confirm a change for him. Everyone in the chat reads the answer.
/// </summary>
internal sealed class AiChatResponder(AiChat chat) : IAiChatResponder
{
    private const string Instructions =
        """


        ## A chat of people
        You were mentioned with @AI in a chat of people of the organisation; everyone in this chat reads your answer.
        Each user message starts with the name of the person who wrote it. Answer the last message, the one that mentions you, in its language.
        You act with the rights of the person who mentioned you, and others in the chat may have fewer: share only what the question needs.
        Here you can only read; when someone asks for a change, tell them to ask in an AI chat of their own, where they can confirm it.
        """;

    public async Task<bool> IsAvailableAsync(CancellationToken cancellationToken) => (await chat.ConnectAsync(cancellationToken)).IsSuccess;

    public async Task<AiChatReply> AnswerAsync(IReadOnlyList<AiChatTurn> history, Func<string, Task> onText, CancellationToken cancellationToken)
    {
        var connection = await chat.ConnectAsync(cancellationToken);
        if (connection.Error is { } unavailable)
        {
            return new AiChatReply(string.Empty, unavailable.Message);
        }

        // the model's own turns before the first question say nothing it needs
        List<ChatMessage> messages =
        [
            .. history.SkipWhile(t => t.FromAssistant).Select(t => t.FromAssistant
                ? new ChatMessage(ChatRole.Assistant, t.Text)
                : new ChatMessage(ChatRole.User, [new TextContent($"{t.Author}: {t.Text}"), .. AiFiles.Contents(t.Files, connection.Value)])),
        ];
        if (messages.Count == 0)
        {
            return new AiChatReply(string.Empty, "There is no question to answer.");
        }

        var turn = await chat.RunAsync(connection.Value, messages, null, e => e.Type == AiStreamEvent.Delta && e.Text is { Length: > 0 } delta ? onText(delta) : Task.CompletedTask,
            null, cancellationToken, options: new AiTurnOptions(Instructions, ReadOnly: true));
        return turn.Error is { } failed ? new AiChatReply(string.Empty, failed.Message) : new AiChatReply(turn.Value.Text);
    }
}
