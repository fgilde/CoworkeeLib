using Coworkee.Application.Messaging;
using Coworkee.Contracts.Chat;
using Coworkee.Core.Results;
using Coworkee.Identity.Domain;
using Coworkee.Infrastructure.Persistence;
using Coworkee.Notifications;
using Coworkee.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Coworkee.Chat;

internal sealed class ChatMessageHandlers(
    CoworkeeDbContext db, ChatViews views, ChatBroadcast broadcast, ChatEntityAccess entities, IBlobStorage storage, IServiceProvider services, TimeProvider clock,
    ChatConversationHandlers conversations)
    : IHandler<GetChatMessagesQuery, Result<IReadOnlyList<ChatMessageDto>>>,
      IHandler<GetChatMessageQuery, Result<ChatMessageDto>>,
      IHandler<PostChatMessageCommand, Result<ChatMessageDto>>,
      IHandler<EditChatMessageCommand, Result<ChatMessageDto>>,
      IHandler<DeleteChatMessageCommand, Result>,
      IHandler<ToggleChatReactionCommand, Result<ChatMessageDto>>
{
    private static readonly Error UnknownRecord = Error.Validation("chat.unknown_record", "A mentioned record does not exist or is not yours to see.");
    private static readonly Error UnknownReply = Error.Validation("chat.unknown_reply", "The answered message is not in this chat.");

    public async Task<Result<IReadOnlyList<ChatMessageDto>>> HandleAsync(GetChatMessagesQuery query, CancellationToken cancellationToken)
    {
        if (await views.FindAsync(query.ConversationId, cancellationToken) is null)
        {
            return ChatErrors.NotFound;
        }

        var messages = db.Set<ChatMessage>().AsNoTracking().Where(m => m.ConversationId == query.ConversationId && (query.Before == null || m.SentAt < query.Before));
        foreach (var word in (query.Search ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var lower = word.ToLower();
            messages = messages.Where(m => m.DeletedAt == null && m.Text.ToLower().Contains(lower));
        }

        var page = await messages.OrderByDescending(m => m.SentAt).Take(query.Take).ToListAsync(cancellationToken);
        page.Reverse();
        return await views.MessagesAsync(page, true, cancellationToken);
    }

    public async Task<Result<ChatMessageDto>> HandleAsync(GetChatMessageQuery query, CancellationToken cancellationToken) =>
        await FindAsync(query.MessageId, cancellationToken) is { } message ? await views.MessageAsync(message, true, cancellationToken) : ChatErrors.MessageNotFound;

    public async Task<Result<ChatMessageDto>> HandleAsync(PostChatMessageCommand command, CancellationToken cancellationToken)
    {
        if (await views.FindAsync(command.ConversationId, cancellationToken) is not { } conversation)
        {
            return ChatErrors.NotFound;
        }

        return await PostAsync(conversation, await ReadAsync(command.Html, cancellationToken), command.ReplyToId, command.AttachmentIds ?? [], cancellationToken);
    }

    // what the editor sent; @AI typed without taking it from the list asks the assistant too, where the writer may ask it (else it stays text)
    private async Task<ChatContent> ReadAsync(string html, CancellationToken cancellationToken)
    {
        var content = ChatHtml.Parse(html);
        return ChatHtml.TypesAssistant(content) && services.GetService<Application.Ai.IAiChatResponder>() is { } assistant
            && await assistant.IsAvailableAsync(cancellationToken)
            ? ChatHtml.MentionTypedAssistant(content)
            : content;
    }

    /// <summary>Sends parsed content to a chat the current user is in.</summary>
    public async Task<Result<ChatMessageDto>> PostAsync(
        ChatConversation conversation, ChatContent content, Guid? replyToId, IReadOnlyList<Guid> attachmentIds, CancellationToken cancellationToken)
    {
        var me = views.Me;
        var ids = attachmentIds.Distinct().ToList();
        var attachments = ids.Count == 0 ? [] : await db.Set<ChatAttachment>()
            .Where(a => ids.Contains(a.Id) && a.ConversationId == conversation.Id && a.UploadedBy == me && a.MessageId == null).ToListAsync(cancellationToken);
        if (attachments.Count != ids.Count)
        {
            return ChatErrors.NotFound;
        }

        if (content.Text.Length == 0 && attachments.Count == 0)
        {
            return ChatErrors.Empty;
        }

        if (replyToId is { } reply && !await db.Set<ChatMessage>().AnyAsync(m => m.Id == reply && m.ConversationId == conversation.Id, cancellationToken))
        {
            return UnknownReply;
        }

        if (!await MayMentionAsync(content, cancellationToken))
        {
            return UnknownRecord;
        }

        var now = clock.GetUtcNow();
        var message = new ChatMessage
        {
            TenantId = conversation.TenantId,
            ConversationId = conversation.Id,
            FromUserId = me,
            Html = content.Html,
            Text = TextOf(content, attachments),
            ReplyToId = replyToId,
            SentAt = now,
        };
        db.Add(message);
        attachments.ForEach(a => a.MessageId = message.Id);
        conversation.LastMessageAt = now;
        // the own message counts as read; the chat of a group gets the writer's read mark on his first message there
        (await db.Set<ChatMember>().SingleOrDefaultAsync(m => m.ConversationId == conversation.Id && m.UserId == me, cancellationToken)
            ?? conversations.ReadMark(conversation, me, now)).LastReadAt = now;
        await ShowAgainAsync(conversation, content, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        await PublishAsync(message, cancellationToken);
        await NotifyMentionedAsync(message, content, cancellationToken);
        if (content.Mentions.Any(m => m.Kind == ChatMentionItem.Ai))
        {
            services.GetRequiredService<ChatAiAnswers>().Start(message);
        }

        return await views.MessageAsync(message, true, cancellationToken);
    }

    /// <summary>The assistant's answer to <paramref name="replyToId"/>, from <see cref="ChatAi.UserId"/>; it brings a hidden direct chat back like any message.</summary>
    public async Task PostFromAiAsync(ChatConversation conversation, ChatContent content, Guid replyToId, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var message = new ChatMessage
        {
            TenantId = conversation.TenantId,
            ConversationId = conversation.Id,
            FromUserId = ChatAi.UserId,
            Html = content.Html,
            Text = content.Text,
            ReplyToId = replyToId,
            SentAt = now,
        };
        db.Add(message);
        conversation.LastMessageAt = now;
        await ShowAgainAsync(conversation, content, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        await PublishAsync(message, cancellationToken);
    }

    /// <summary>
    /// The message of a call that ended, from the one who started it (<see cref="ChatMessage.CallId"/>); a missed call brings a hidden direct chat back
    /// like any message. Nobody edits or deletes it.
    /// </summary>
    public async Task PostCallAsync(ChatConversation conversation, ChatCall call, string text, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var message = new ChatMessage
        {
            TenantId = conversation.TenantId,
            ConversationId = conversation.Id,
            FromUserId = call.StartedBy,
            Text = text,
            CallId = call.Id,
            SentAt = now,
        };
        db.Add(message);
        conversation.LastMessageAt = now;
        await ShowAgainAsync(conversation, new ChatContent(string.Empty, text, []), cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        await PublishAsync(message, cancellationToken);
    }

    public async Task<Result<ChatMessageDto>> HandleAsync(EditChatMessageCommand command, CancellationToken cancellationToken)
    {
        if (await OwnAsync(command.MessageId, cancellationToken) is not { } message)
        {
            return await FindAsync(command.MessageId, cancellationToken) is null ? ChatErrors.MessageNotFound : ChatErrors.NotYours;
        }

        var content = await ReadAsync(command.Html, cancellationToken);
        var attachments = await db.Set<ChatAttachment>().Where(a => a.MessageId == message.Id).ToListAsync(cancellationToken);
        if (content.Text.Length == 0 && attachments.Count == 0)
        {
            return ChatErrors.Empty;
        }

        if (!await MayMentionAsync(content, cancellationToken))
        {
            return UnknownRecord;
        }

        message.Html = content.Html;
        message.Text = TextOf(content, attachments);
        message.EditedAt = clock.GetUtcNow();
        await db.SaveChangesAsync(cancellationToken);
        await PublishAsync(message, cancellationToken);
        // @AI added by the edit: one answer per message, never a second one for an edit of an answered (or still answering) mention
        if (content.Mentions.Any(m => m.Kind == ChatMentionItem.Ai) && services.GetRequiredService<ChatAiAnswers>() is var answers
            && !await answers.AnsweredAsync(message.Id, cancellationToken))
        {
            answers.Start(message);
        }

        return await views.MessageAsync(message, true, cancellationToken);
    }

    public async Task<Result> HandleAsync(DeleteChatMessageCommand command, CancellationToken cancellationToken)
    {
        if (await FindAsync(command.MessageId, cancellationToken) is not { DeletedAt: null } message)
        {
            return ChatErrors.MessageNotFound;
        }

        if (message.FromUserId == ChatAi.UserId && !await MayDeleteAnswerAsync(message, cancellationToken))
        {
            return ChatErrors.NotYourAnswer;
        }

        if ((message.FromUserId != ChatAi.UserId && message.FromUserId != views.Me) || message.CallId is not null)
        {
            return ChatErrors.NotYours;
        }

        var attachments = await db.Set<ChatAttachment>().Where(a => a.MessageId == message.Id).ToListAsync(cancellationToken);
        message.DeletedAt = clock.GetUtcNow();
        message.Html = null;
        message.Text = string.Empty;
        db.RemoveRange(attachments);
        await db.Set<ChatReaction>().Where(r => r.MessageId == message.Id).ExecuteDeleteAsync(cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        foreach (var attachment in attachments)
        {
            await ChatAttachmentBlobs.DeleteAsync(storage, attachment.BlobKey, attachment.ThumbnailKey, cancellationToken);
        }

        await PublishAsync(message, cancellationToken);
        return Result.Success();
    }

    public async Task<Result<ChatMessageDto>> HandleAsync(ToggleChatReactionCommand command, CancellationToken cancellationToken)
    {
        if (await FindAsync(command.MessageId, cancellationToken) is not { DeletedAt: null } message)
        {
            return ChatErrors.MessageNotFound;
        }

        var me = views.Me;
        if (await db.Set<ChatReaction>().SingleOrDefaultAsync(r => r.MessageId == message.Id && r.UserId == me && r.Emoji == command.Emoji, cancellationToken) is { } existing)
        {
            db.Remove(existing);
        }
        else
        {
            db.Add(new ChatReaction { TenantId = message.TenantId, MessageId = message.Id, UserId = me, Emoji = command.Emoji });
        }

        await db.SaveChangesAsync(cancellationToken);
        await PublishAsync(message, cancellationToken);
        return await views.MessageAsync(message, true, cancellationToken);
    }

    /// <summary>A message of a chat the current user is in, tracked.</summary>
    private async Task<ChatMessage?> FindAsync(Guid messageId, CancellationToken cancellationToken)
    {
        var mine = await views.MineAsync(cancellationToken);
        return await db.Set<ChatMessage>().Where(m => m.Id == messageId && mine.Any(c => c.Id == m.ConversationId)).SingleOrDefaultAsync(cancellationToken);
    }

    // an answer of the assistant: the one who asked, the owners of a free group chat, the owners of the group of a group's chat
    private async Task<bool> MayDeleteAnswerAsync(ChatMessage answer, CancellationToken cancellationToken)
    {
        var me = views.Me;
        if (answer.ReplyToId is { } question && await db.Set<ChatMessage>().AnyAsync(m => m.Id == question && m.FromUserId == me, cancellationToken))
        {
            return true;
        }

        var conversation = await db.Set<ChatConversation>().AsNoTracking().SingleAsync(c => c.Id == answer.ConversationId, cancellationToken);
        return conversation.GroupId is { } groupId
            ? await db.Set<UserGroupMember>().AnyAsync(m => m.GroupId == groupId && m.UserId == me && m.IsOwner, cancellationToken)
            : conversation.IsGroup && await db.Set<ChatMember>().AnyAsync(m => m.ConversationId == conversation.Id && m.UserId == me && m.IsOwner, cancellationToken);
    }

    private async Task<ChatMessage?> OwnAsync(Guid messageId, CancellationToken cancellationToken) =>
        await FindAsync(messageId, cancellationToken) is { DeletedAt: null, CallId: null } message && message.FromUserId == views.Me ? message : null;

    // the sender must see every record he mentions; otherwise a forged mention would carry a label he made up
    private async Task<bool> MayMentionAsync(ChatContent content, CancellationToken cancellationToken)
    {
        var records = content.Mentions.Where(m => m.Kind == ChatMentionItem.Entity).ToList();
        if (records.Count == 0)
        {
            return true;
        }

        var visible = await entities.CheckAsync(records, cancellationToken);
        return records.All(visible);
    }

    // a hidden chat comes back for the writer, for the other person of a direct chat and for those a group message mentions; before the message goes out,
    // so they get it live
    private async Task ShowAgainAsync(ChatConversation conversation, ChatContent content, CancellationToken cancellationToken)
    {
        var me = views.Me;
        var named = content.Mentions.Where(m => m.Kind == ChatMentionItem.User).Select(m => Guid.Parse(m.Id)).ToList();
        var hidden = await db.Set<ChatMember>().Where(m => m.ConversationId == conversation.Id && m.HiddenAt != null).ToListAsync(cancellationToken);
        foreach (var member in hidden.Where(m => m.UserId == me || !conversation.IsGroup || named.Contains(m.UserId)))
        {
            member.HiddenAt = null;
        }
    }

    private static string TextOf(ChatContent content, IReadOnlyList<ChatAttachment> attachments) =>
        content.Text.Length > 0 || attachments.Count == 0 ? content.Text : "📎 " + string.Join(", ", attachments.Select(a => a.Name));

    private async Task PublishAsync(ChatMessage message, CancellationToken cancellationToken) =>
        await broadcast.ToMembersAsync(message.ConversationId, ChatEvents.Message, await views.MessageAsync(message, false, cancellationToken) with { Source = null }, cancellationToken);

    // only members hear about a mention: someone outside the chat could not read it anyway
    private async Task NotifyMentionedAsync(ChatMessage message, ChatContent content, CancellationToken cancellationToken)
    {
        if (services.GetService<INotifier>() is not { } notifier)
        {
            return;
        }

        var named = content.Mentions.Where(m => m.Kind == ChatMentionItem.User).Select(m => Guid.Parse(m.Id)).Where(id => id != message.FromUserId).Distinct().ToList();
        if (named.Count == 0)
        {
            return;
        }

        var members = await views.MemberIdsAsync(message.ConversationId, cancellationToken);
        var mentioned = named.Where(members.Contains).ToList();
        if (mentioned.Count == 0)
        {
            return;
        }

        var sender = (await views.NamesAsync([message.FromUserId], cancellationToken)).GetValueOrDefault(message.FromUserId, string.Empty);
        await notifier.NotifyLocalizedAsync(mentioned, ChatNotificationTypes.Mention, "{0} mentioned you in the chat", "{1}", [sender, message.Text],
            $"/chat?c={message.ConversationId}", cancellationToken);
    }
}
