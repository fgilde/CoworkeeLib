using System.Diagnostics;
using System.Text;
using Coworkee.Application.Ai;
using Coworkee.Contracts.Chat;
using Coworkee.Core.Security;
using Coworkee.Infrastructure.Persistence;
using Coworkee.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Coworkee.Chat;

/// <summary>
/// The assistant's answers to messages that mention it (<see cref="ChatAi"/>). The answer runs after the message is saved, beside the request, as the
/// person who mentioned it (his permission to use the assistant, his rights in every tool it reads with) and goes to every member of the chat: thinking
/// and writing live (<see cref="ChatEvents.Ai"/>), then as message of <see cref="ChatAi.UserId"/> answering the mention. Failures become such a message too.
/// </summary>
internal sealed class ChatAiAnswers(
    IServiceScopeFactory scopes, ICurrentUser currentUser, ChatViews views, ChatBroadcast broadcast, CoworkeeDbContext db, IBlobStorage storage, IServiceProvider services,
    ChatMessageHandlers messages, ILogger<ChatAiAnswers> logger)
{
    /// <summary>The most messages before the mention (and including it) the assistant reads.</summary>
    public const int MaxHistory = 30;

    /// <summary>The most characters of those messages.</summary>
    public const int MaxHistoryLength = 20_000;

    /// <summary>How often the text so far goes out while the answer is written.</summary>
    internal static TimeSpan WritingEvery { get; set; } = TimeSpan.FromMilliseconds(400);

    /// <summary>Starts the answer to <paramref name="mention"/> as the current user; returns at once.</summary>
    public void Start(ChatMessage mention)
    {
        var asker = CurrentUserScope.Capture(currentUser);
        var (conversationId, messageId) = (mention.ConversationId, mention.Id);
        // ponytail: in process, like the assistant window's turns; an answer running while the server stops is lost (the mention stays unanswered)
        _ = Task.Run(async () =>
        {
            using var acting = CurrentUserScope.Begin(asker);
            await using var scope = scopes.CreateAsyncScope();
            try
            {
                await scope.ServiceProvider.GetRequiredService<ChatAiAnswers>().AnswerAsync(conversationId, messageId, CancellationToken.None);
            }
            catch (Exception exception)
            {
                logger.LogError(exception, "The assistant could not answer message {MessageId} in chat {ConversationId}", messageId, conversationId);
            }
        });
    }

    private async Task AnswerAsync(Guid conversationId, Guid messageId, CancellationToken cancellationToken)
    {
        // he may have left the chat meanwhile
        if (await views.FindAsync(conversationId, cancellationToken) is not { } conversation
            || await db.Set<ChatMessage>().AsNoTracking().SingleOrDefaultAsync(m => m.Id == messageId && m.ConversationId == conversationId, cancellationToken) is not { } mention)
        {
            return;
        }

        var asker = views.Me;
        await StateAsync(new ChatAiStateDto(conversationId, messageId, asker, string.Empty, false), cancellationToken);
        AiChatReply reply;
        try
        {
            reply = services.GetService<IAiChatResponder>() is { } responder
                ? await AskAsync(responder, conversation, mention, cancellationToken)
                : new AiChatReply(string.Empty, "The assistant is not part of this app.");
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogWarning(exception, "The assistant failed on message {MessageId}", messageId);
            reply = new AiChatReply(string.Empty, "Something went wrong.");
        }

        var content = reply is { Error: null, Text.Length: > 0 }
            ? ChatHtml.FromMarkdown(reply.Text)
            : ChatHtml.Parse(ChatHtml.FromText(ChatAi.FailurePrefix + "The assistant could not answer. " + (reply.Error ?? "It gave no answer.")));
        try
        {
            await messages.PostFromAiAsync(conversation, content, messageId, cancellationToken);
        }
        finally
        {
            await StateAsync(new ChatAiStateDto(conversationId, messageId, asker, string.Empty, true), cancellationToken);
        }
    }

    private async Task<AiChatReply> AskAsync(IAiChatResponder responder, ChatConversation conversation, ChatMessage mention, CancellationToken cancellationToken)
    {
        var history = await HistoryAsync(conversation.Id, mention, cancellationToken);
        var text = new StringBuilder();
        var sent = Stopwatch.GetTimestamp();
        return await responder.AnswerAsync(history, async delta =>
        {
            text.Append(delta);
            if (Stopwatch.GetElapsedTime(sent) >= WritingEvery)
            {
                sent = Stopwatch.GetTimestamp();
                await StateAsync(new ChatAiStateDto(conversation.Id, mention.Id, views.Me, text.ToString(), false), cancellationToken);
            }
        }, cancellationToken);
    }

    /// <summary>The newest messages up to the mention that fit the limits, oldest first; the files of the mention go with it.</summary>
    private async Task<List<AiChatTurn>> HistoryAsync(Guid conversationId, ChatMessage mention, CancellationToken cancellationToken)
    {
        var recent = await db.Set<ChatMessage>().AsNoTracking()
            .Where(m => m.ConversationId == conversationId && m.DeletedAt == null && m.SentAt <= mention.SentAt && m.Id != mention.Id)
            .OrderByDescending(m => m.SentAt).Take(MaxHistory - 1).ToListAsync(cancellationToken);
        var names = await views.NamesAsync(recent.Select(m => m.FromUserId).Append(mention.FromUserId), cancellationToken);
        var turns = new List<AiChatTurn> { new(names.GetValueOrDefault(mention.FromUserId, "?"), mention.Text, Files: await FilesAsync(mention.Id, cancellationToken)) };
        var length = mention.Text.Length;
        foreach (var message in recent)
        {
            length += message.Text.Length;
            if (length > MaxHistoryLength)
            {
                break;
            }

            turns.Insert(0, new AiChatTurn(names.GetValueOrDefault(message.FromUserId, "?"), message.Text, message.FromUserId == ChatAi.UserId));
        }

        return turns;
    }

    // the files of the mention, as far as the model reads them; uploaded within the chat's size limit, members only
    private async Task<List<AiChatFile>> FilesAsync(Guid messageId, CancellationToken cancellationToken)
    {
        var files = new List<AiChatFile>();
        foreach (var attachment in await db.Set<ChatAttachment>().AsNoTracking().Where(a => a.MessageId == messageId).OrderBy(a => a.UploadedAt).ToListAsync(cancellationToken))
        {
            await using var stream = attachment.Size <= AiChatFile.MaxBytes ? await storage.OpenReadAsync(attachment.BlobKey, cancellationToken) : null;
            if (stream is null)
            {
                files.Add(new AiChatFile(attachment.Name, attachment.ContentType, ReadOnlyMemory<byte>.Empty));
                continue;
            }

            using var copy = new MemoryStream();
            await stream.CopyToAsync(copy, cancellationToken);
            files.Add(new AiChatFile(attachment.Name, attachment.ContentType, copy.ToArray()));
        }

        return files;
    }

    private Task StateAsync(ChatAiStateDto state, CancellationToken cancellationToken) => broadcast.ToMembersAsync(state.ConversationId, ChatEvents.Ai, state, cancellationToken);
}
