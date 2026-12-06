using Coworkee.Application.Messaging;
using Coworkee.Contracts.Chat;
using Coworkee.Core.Results;
using Coworkee.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Coworkee.Chat;

/// <summary>The direct chat API by person (the first chat API, still used by the AirWorks chat app and the assistant), on top of the conversations.</summary>
internal sealed class ChatHandlers(CoworkeeDbContext db, ChatViews views, ChatConversationHandlers conversations, ChatMessageHandlers messages)
    : IHandler<GetChatContactsQuery, Result<IReadOnlyList<ChatContactDto>>>,
      IHandler<FindChatPeopleQuery, Result<IReadOnlyList<ChatContactDto>>>,
      IHandler<GetChatConversationQuery, Result<IReadOnlyList<ChatMessageDto>>>,
      IHandler<SendChatMessageCommand, Result<ChatMessageDto>>,
      IHandler<MarkChatReadCommand, Result>
{
    // never the whole organisation: the people with a direct chat (as many as the user has chats) first, then a page of the others by name
    public async Task<Result<IReadOnlyList<ChatContactDto>>> HandleAsync(GetChatContactsQuery query, CancellationToken cancellationToken)
    {
        var me = views.Me;
        var people = ChatViews.Matching((await views.PeopleAsync(cancellationToken)).Where(u => u.Id != me), query.Search);
        var direct = (await views.ConversationsAsync(db.Set<ChatConversation>().Where(c => !c.IsGroup && c.LastMessageAt != null), cancellationToken))
            .Select(c => (Chat: c, UserId: c.Members.FirstOrDefault(m => m.UserId != me)?.UserId ?? Guid.Empty))
            .ToList();
        var partnerIds = direct.Select(d => d.UserId).ToList();
        var partners = await people.Where(u => partnerIds.Contains(u.Id)).Select(u => u.Id).ToListAsync(cancellationToken);
        var recent = direct.Where(d => partners.Contains(d.UserId))
            .Select(d => new ChatContactDto(d.UserId, d.Chat.Name, d.Chat.LastMessage, d.Chat.LastAt, d.Chat.Unread))
            .OrderByDescending(c => c.LastAt).ThenBy(c => c.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
        var page = recent.Skip(query.Skip).Take(query.Take).ToList();
        if (page.Count < query.Take)
        {
            var others = await ChatViews.ByName(people.Where(u => !partners.Contains(u.Id)))
                .Skip(Math.Max(0, query.Skip - recent.Count)).Take(query.Take - page.Count)
                .Select(u => new { u.Id, u.FirstName, u.LastName, u.Email }).ToListAsync(cancellationToken);
            page.AddRange(others.Select(u => new ChatContactDto(u.Id, ChatViews.Name(u.FirstName, u.LastName, u.Email), null, null, 0)));
        }

        return page;
    }

    // the people of GetChatContacts, best matches first: a recent chat partner whose email merely contains the word must not push the person named so out of the few
    public async Task<Result<IReadOnlyList<ChatContactDto>>> HandleAsync(FindChatPeopleQuery query, CancellationToken cancellationToken)
    {
        if ((query.Search ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries) is not [var word, ..])
        {
            return await HandleAsync(new GetChatContactsQuery(null, 0, query.Take), cancellationToken);
        }

        var me = views.Me;
        var first = word.ToLower();
        var people = ChatViews.Matching((await views.PeopleAsync(cancellationToken)).Where(u => u.Id != me), query.Search);
        var found = await people
            .OrderBy(u => (u.FirstName != null && u.FirstName.ToLower().StartsWith(first)) || (u.LastName != null && u.LastName.ToLower().StartsWith(first)) ? 0
                : (u.FirstName != null && u.FirstName.ToLower().Contains(first)) || (u.LastName != null && u.LastName.ToLower().Contains(first)) ? 1 : 2)
            .ThenBy(u => u.FirstName ?? u.Email).ThenBy(u => u.LastName).ThenBy(u => u.Id)
            .Take(query.Take)
            .Select(u => new { u.Id, u.FirstName, u.LastName, u.Email }).ToListAsync(cancellationToken);
        return found.Select(u => new ChatContactDto(u.Id, ChatViews.Name(u.FirstName, u.LastName, u.Email), null, null, 0)).ToList();
    }

    public async Task<Result<IReadOnlyList<ChatMessageDto>>> HandleAsync(GetChatConversationQuery query, CancellationToken cancellationToken)
    {
        var key = ChatConversation.KeyOf(views.Me, query.UserId);
        var conversation = await db.Set<ChatConversation>().AsNoTracking().SingleOrDefaultAsync(c => c.DirectKey == key, cancellationToken);
        return conversation is null
            ? Result<IReadOnlyList<ChatMessageDto>>.Success([])
            : await messages.HandleAsync(new GetChatMessagesQuery(conversation.Id, query.Before, null, query.Take), cancellationToken);
    }

    public async Task<Result<ChatMessageDto>> HandleAsync(SendChatMessageCommand command, CancellationToken cancellationToken)
    {
        var conversation = await conversations.OpenDirectAsync(command.ToUserId, cancellationToken);
        return conversation.IsSuccess
            ? await messages.PostAsync(conversation.Value, ChatHtml.Parse(ChatHtml.FromText(command.Text)), null, [], cancellationToken)
            : conversation.Error!;
    }

    public async Task<Result> HandleAsync(MarkChatReadCommand command, CancellationToken cancellationToken)
    {
        var key = ChatConversation.KeyOf(views.Me, command.UserId);
        if (await db.Set<ChatConversation>().AsNoTracking().SingleOrDefaultAsync(c => c.DirectKey == key, cancellationToken) is { } conversation)
        {
            await conversations.MarkReadAsync(conversation.Id, cancellationToken);
        }

        return Result.Success();
    }
}
