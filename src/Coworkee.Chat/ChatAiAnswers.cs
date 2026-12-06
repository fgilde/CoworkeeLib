using System.Diagnostics;
using System.Text;
using Coworkee.Application;
using Coworkee.Application.Ai;
using Coworkee.AspNetCore.RateLimiting;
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
    ChatMessageHandlers messages, IDistributedLock locks, ILogger<ChatAiAnswers> logger)
{
    /// <summary>The most messages before the mention (and including it) the assistant reads.</summary>
    public const int MaxHistory = 30;

    /// <summary>The most characters of those messages.</summary>
    public const int MaxHistoryLength = 20_000;

    /// <summary>How often the text so far goes out while the answer is written.</summary>
    internal static TimeSpan WritingEvery { get; set; } = TimeSpan.FromMilliseconds(400);

    /// <summary>The lock of the answer to <paramref name="messageId"/>, held across all instances while it is written.</summary>
    internal static string Lock(Guid messageId) => $"coworkee:chat:ai:{messageId:N}";

    /// <summary>
    /// Starts the answer to <paramref name="mention"/> as the current user and returns at once. One answer per message across all instances: an edit
    /// that adds @AI again while the answer runs (here or on another instance), or after it came, starts no second one.
    /// </summary>
    public void Start(ChatMessage mention)
    {
        var (conversationId, messageId) = (mention.ConversationId, mention.Id);
        var asker = CurrentUserScope.Capture(currentUser);
        // the answer runs in this process: one that runs while its instance stops is lost, the next start of any instance says so (ChatAiAborted)
        _ = Task.Run(async () =>
        {
            using var acting = CurrentUserScope.Begin(asker);
            await using var scope = scopes.CreateAsyncScope();
            try
            {
                await using var held = await locks.AcquireAsync(Lock(messageId), TimeSpan.Zero);
                var answers = scope.ServiceProvider.GetRequiredService<ChatAiAnswers>();
                if (held is not null && !await answers.AnsweredAsync(messageId, CancellationToken.None))
                {
                    await answers.AnswerAsync(conversationId, messageId, CancellationToken.None);
                }
            }
            catch (Exception exception)
            {
                logger.LogError(exception, "The assistant could not answer message {MessageId} in chat {ConversationId}", messageId, conversationId);
            }
        });
    }

    /// <summary>Whether the assistant answered <paramref name="messageId"/> already (also with a failure, also when the answer was deleted since).</summary>
    public Task<bool> AnsweredAsync(Guid messageId, CancellationToken cancellationToken) =>
        db.Set<ChatMessage>().AnyAsync(m => m.ReplyToId == messageId && m.FromUserId == ChatAi.UserId, cancellationToken);

    /// <summary>The answer to a mention whose answer was lost when the server stopped: a note to ask again, as the current user (the one who asked).</summary>
    public async Task AbortedAsync(Guid conversationId, Guid messageId, CancellationToken cancellationToken)
    {
        // held: another instance writes the answer right now; answered: it came meanwhile
        await using var held = await locks.AcquireAsync(Lock(messageId), TimeSpan.Zero, cancellationToken);
        if (held is null || await AnsweredAsync(messageId, cancellationToken))
        {
            return;
        }

        // he may have left the chat since: the note goes there all the same
        if (await db.Set<ChatConversation>().SingleOrDefaultAsync(c => c.Id == conversationId, cancellationToken) is not { } conversation)
        {
            return;
        }

        await messages.PostFromAiAsync(conversation, Failure(ChatAi.Aborted), messageId, cancellationToken);
        await StateAsync(new ChatAiStateDto(conversationId, messageId, views.Me, string.Empty, true), cancellationToken);
    }

    private async Task AnswerAsync(Guid conversationId, Guid messageId, CancellationToken cancellationToken)
    {
        // he may have left the chat or deleted the message meanwhile
        if (await views.FindAsync(conversationId, cancellationToken) is not { } conversation
            || await db.Set<ChatMessage>().AsNoTracking().SingleOrDefaultAsync(m => m.Id == messageId && m.ConversationId == conversationId && m.DeletedAt == null, cancellationToken)
                is not { } mention)
        {
            return;
        }

        var asker = views.Me;
        ChatContent content;
        try
        {
            // the assistant's quota: @AI counts like a message in the assistant window
            if (await RateLimitPolicyCounter.AcquireAsync(services, CoworkeeRateLimitOptions.Ai, currentUser, cancellationToken) is not null)
            {
                content = Failure(ChatAi.TooMany);
            }
            else
            {
                await StateAsync(new ChatAiStateDto(conversationId, messageId, asker, string.Empty, false), cancellationToken);
                content = await ReplyAsync(conversation, mention, cancellationToken);
            }

            await messages.PostFromAiAsync(conversation, content, messageId, cancellationToken);
        }
        finally
        {
            await StateAsync(new ChatAiStateDto(conversationId, messageId, asker, string.Empty, true), cancellationToken);
        }
    }

    private async Task<ChatContent> ReplyAsync(ChatConversation conversation, ChatMessage mention, CancellationToken cancellationToken)
    {
        AiChatReply reply;
        try
        {
            reply = services.GetService<IAiChatResponder>() is { } responder
                ? await AskAsync(responder, conversation, mention, cancellationToken)
                : new AiChatReply(string.Empty, "The assistant is not part of this app.");
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogWarning(exception, "The assistant failed on message {MessageId}", mention.Id);
            reply = new AiChatReply(string.Empty, "Something went wrong.");
        }

        return reply is { Error: null, Text.Length: > 0 }
            ? ChatHtml.FromMarkdown(reply.Text)
            : Failure("The assistant could not answer. " + (reply.Error ?? "It gave no answer."));
    }

    private static ChatContent Failure(string why) => ChatHtml.Parse(ChatHtml.FromText(ChatAi.FailurePrefix + why));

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
