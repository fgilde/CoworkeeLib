using Coworkee.Application.Messaging;
using Coworkee.Contracts.Chat;
using Coworkee.Core.Results;
using Coworkee.Identity.Domain;
using Coworkee.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Coworkee.Chat;

internal sealed class ChatConversationHandlers(CoworkeeDbContext db, ChatViews views, ChatBroadcast broadcast, TimeProvider clock, IServiceProvider services, Application.IDistributedLock locks)
    : IHandler<GetChatsQuery, Result<IReadOnlyList<ChatConversationDto>>>,
      IHandler<GetChatQuery, Result<ChatConversationDto>>,
      IHandler<GetChatMembersQuery, Result<IReadOnlyList<ChatMemberDto>>>,
      IHandler<GetChatGroupsQuery, Result<IReadOnlyList<ChatGroupDto>>>,
      IHandler<OpenDirectChatCommand, Result<ChatConversationDto>>,
      IHandler<OpenGroupChatCommand, Result<ChatConversationDto>>,
      IHandler<CreateChatGroupCommand, Result<ChatConversationDto>>,
      IHandler<RenameChatCommand, Result<ChatConversationDto>>,
      IHandler<AddChatMembersCommand, Result<ChatConversationDto>>,
      IHandler<SetChatOwnerCommand, Result<ChatConversationDto>>,
      IHandler<RemoveChatMemberCommand, Result>,
      IHandler<MarkChatReadByIdCommand, Result>,
      IHandler<HideChatCommand, Result>,
      IHandler<ChatTypingCommand, Result>,
      IHandler<GetChatUnreadCountQuery, Result<Contracts.Notifications.UnreadCountDto>>
{
    public async Task<Result<IReadOnlyList<ChatConversationDto>>> HandleAsync(GetChatsQuery query, CancellationToken cancellationToken)
    {
        var hidden = views.HiddenIds();
        return Result<IReadOnlyList<ChatConversationDto>>.Success(await views.ConversationsAsync(db.Set<ChatConversation>().Where(c => !hidden.Contains(c.Id)), cancellationToken));
    }

    public async Task<Result<ChatConversationDto>> HandleAsync(GetChatQuery query, CancellationToken cancellationToken) =>
        await views.FindAsync(query.ConversationId, cancellationToken) is null ? ChatErrors.NotFound : await views.ConversationAsync(query.ConversationId, cancellationToken);

    public async Task<Result<Contracts.Notifications.UnreadCountDto>> HandleAsync(GetChatUnreadCountQuery query, CancellationToken cancellationToken) =>
        new Contracts.Notifications.UnreadCountDto(await views.UnreadAsync(cancellationToken));

    public async Task<Result<IReadOnlyList<ChatMemberDto>>> HandleAsync(GetChatMembersQuery query, CancellationToken cancellationToken)
    {
        if (await views.FindAsync(query.ConversationId, cancellationToken) is not { } conversation)
        {
            return ChatErrors.NotFound;
        }

        var rows = db.Set<ChatMember>().Where(m => m.ConversationId == conversation.Id);
        var people = conversation.GroupId is { } groupId
            ? await views.GroupMembersAsync(groupId, cancellationToken)
            : db.Set<User>().Where(u => rows.Any(m => m.UserId == u.Id));
        var page = await ChatViews.ByName(ChatViews.Matching(people, query.Search)).Skip(query.Skip).Take(query.Take)
            .Select(u => new
            {
                u.Id, u.FirstName, u.LastName, u.Email,
                Row = rows.Where(m => m.UserId == u.Id).Select(m => new { m.LastReadAt, m.IsOwner }).FirstOrDefault(),
            })
            .ToListAsync(cancellationToken);
        return page.Select(u => new ChatMemberDto(u.Id, ChatViews.Name(u.FirstName, u.LastName, u.Email), u.Row?.LastReadAt, conversation.GroupId is null && u.Row?.IsOwner == true))
            .ToList();
    }

    public async Task<Result<IReadOnlyList<ChatGroupDto>>> HandleAsync(GetChatGroupsQuery query, CancellationToken cancellationToken)
    {
        var groups = await views.ChatGroupsAsync(cancellationToken);
        foreach (var word in (query.Search ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var lower = word.ToLower();
            groups = groups.Where(g => g.Name.ToLower().Contains(lower));
        }

        var chats = db.Set<ChatConversation>();
        return await groups.OrderBy(g => g.Name).ThenBy(g => g.Id).Skip(query.Skip).Take(query.Take)
            .Select(g => new ChatGroupDto(g.Id, g.Name, chats.Where(c => c.GroupId == g.Id).Select(c => (Guid?)c.Id).FirstOrDefault()))
            .ToListAsync(cancellationToken);
    }

    public async Task<Result<ChatConversationDto>> HandleAsync(OpenDirectChatCommand command, CancellationToken cancellationToken)
    {
        var opened = await OpenDirectAsync(command.UserId, cancellationToken);
        return opened.IsSuccess ? await ShowAsync(opened.Value.Id, cancellationToken) : opened.Error!;
    }

    /// <summary>The direct chat of the current user with a person, created on first use; an existing one stays open whoever may be found now.</summary>
    public async Task<Result<ChatConversation>> OpenDirectAsync(Guid userId, CancellationToken cancellationToken)
    {
        var me = views.Me;
        var key = ChatConversation.KeyOf(me, userId);
        if (userId != me && await db.Set<ChatConversation>().SingleOrDefaultAsync(c => c.DirectKey == key, cancellationToken) is { } existing)
        {
            return existing;
        }

        if (userId == me || !await (await views.PeopleAsync(cancellationToken)).AnyAsync(u => u.Id == userId, cancellationToken))
        {
            return ChatErrors.UnknownPerson;
        }

        var now = clock.GetUtcNow();
        var conversation = new ChatConversation { TenantId = views.TenantId, DirectKey = key, CreatedBy = me, CreatedAt = now };
        db.Add(conversation);
        db.AddRange(Member(conversation, me, now, false), Member(conversation, userId, now, false));
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            // the other person opened it at the same moment
            db.ChangeTracker.Clear();
            return await db.Set<ChatConversation>().SingleAsync(c => c.DirectKey == key, cancellationToken);
        }

        return conversation;
    }

    /// <summary>The chat of a group, created when its first member opens it: everyone in the group sees it appear.</summary>
    public async Task<Result<ChatConversationDto>> HandleAsync(OpenGroupChatCommand command, CancellationToken cancellationToken)
    {
        if (!await (await views.ChatGroupsAsync(cancellationToken)).AnyAsync(g => g.Id == command.GroupId, cancellationToken))
        {
            return ChatErrors.UnknownGroup;
        }

        if (await db.Set<ChatConversation>().AsNoTracking().SingleOrDefaultAsync(c => c.GroupId == command.GroupId, cancellationToken) is { } existing)
        {
            return await ShowAsync(existing.Id, cancellationToken);
        }

        var conversation = new ChatConversation { TenantId = views.TenantId, IsGroup = true, GroupId = command.GroupId, CreatedBy = views.Me, CreatedAt = clock.GetUtcNow() };
        db.Add(conversation);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            // another member opened it at the same moment
            db.ChangeTracker.Clear();
            return await views.ConversationAsync(
                await db.Set<ChatConversation>().Where(c => c.GroupId == command.GroupId).Select(c => c.Id).SingleAsync(cancellationToken), cancellationToken);
        }

        return await PublishAsync(conversation.Id, [], cancellationToken);
    }

    public async Task<Result<ChatConversationDto>> HandleAsync(CreateChatGroupCommand command, CancellationToken cancellationToken)
    {
        var me = views.Me;
        var people = await KnownAsync(command.MemberIds, cancellationToken);
        if (people.Count != command.MemberIds.Distinct().Count(id => id != me))
        {
            return ChatErrors.UnknownPerson;
        }

        var now = clock.GetUtcNow();
        var conversation = new ChatConversation { TenantId = views.TenantId, IsGroup = true, Name = command.Name.Trim(), CreatedBy = me, CreatedAt = now };
        db.Add(conversation);
        db.Add(Member(conversation, me, now, true));
        db.AddRange(people.Select(id => Member(conversation, id, now, false)));
        await db.SaveChangesAsync(cancellationToken);
        return await PublishAsync(conversation.Id, [], cancellationToken);
    }

    public async Task<Result<ChatConversationDto>> HandleAsync(RenameChatCommand command, CancellationToken cancellationToken)
    {
        var (conversation, error) = await AdministeredAsync(command.ConversationId, cancellationToken);
        if (error is not null)
        {
            return error;
        }

        conversation!.Name = command.Name.Trim();
        await db.SaveChangesAsync(cancellationToken);
        return await PublishAsync(conversation.Id, [], cancellationToken);
    }

    public async Task<Result<ChatConversationDto>> HandleAsync(AddChatMembersCommand command, CancellationToken cancellationToken)
    {
        var (conversation, error) = await AdministeredAsync(command.ConversationId, cancellationToken);
        if (error is not null)
        {
            return error;
        }

        var people = await KnownAsync(command.UserIds, cancellationToken);
        if (people.Count != command.UserIds.Distinct().Count(id => id != views.Me))
        {
            return ChatErrors.UnknownPerson;
        }

        var present = await views.MemberIdsAsync(conversation!.Id, cancellationToken);
        var joining = people.Except(present).ToList();
        if (present.Count + joining.Count > ChatLimits.MaxMembers)
        {
            return ChatErrors.TooManyMembers;
        }

        var now = clock.GetUtcNow();
        db.AddRange(joining.Select(id => Member(conversation, id, now, false)));
        await db.SaveChangesAsync(cancellationToken);
        return await PublishAsync(conversation.Id, [], cancellationToken);
    }

    public async Task<Result<ChatConversationDto>> HandleAsync(SetChatOwnerCommand command, CancellationToken cancellationToken)
    {
        var (conversation, error) = await AdministeredAsync(command.ConversationId, cancellationToken);
        if (error is not null)
        {
            return error;
        }

        var members = await db.Set<ChatMember>().Where(m => m.ConversationId == conversation!.Id).ToListAsync(cancellationToken);
        if (members.SingleOrDefault(m => m.UserId == command.UserId) is not { } member)
        {
            return ChatErrors.UnknownPerson;
        }

        if (!command.IsOwner && member.IsOwner && members.Count(m => m.IsOwner) == 1)
        {
            return ChatErrors.LastOwner;
        }

        member.IsOwner = command.IsOwner;
        await db.SaveChangesAsync(cancellationToken);
        return await PublishAsync(conversation!.Id, [], cancellationToken);
    }

    public async Task<Result> HandleAsync(RemoveChatMemberCommand command, CancellationToken cancellationToken)
    {
        if (await views.FindAsync(command.ConversationId, cancellationToken) is not { } conversation)
        {
            return ChatErrors.NotFound;
        }

        if (conversation.GroupId is not null)
        {
            return ChatErrors.FollowsGroup;
        }

        if (!conversation.IsGroup)
        {
            return ChatErrors.NotAGroup;
        }

        var members = await db.Set<ChatMember>().Where(m => m.ConversationId == conversation.Id).ToListAsync(cancellationToken);
        if (command.UserId != views.Me && !members.Any(m => m.UserId == views.Me && m.IsOwner))
        {
            return ChatErrors.NotOwner;
        }

        if (members.SingleOrDefault(m => m.UserId == command.UserId) is not { } leaving)
        {
            return Result.Success();
        }

        db.Remove(leaving);
        var staying = members.Where(m => m != leaving).ToList();
        // the group never stays without an admin: the longest member takes over
        if (leaving.IsOwner && staying.Count > 0 && !staying.Any(m => m.IsOwner))
        {
            staying.MinBy(m => m.JoinedAt)!.IsOwner = true;
        }

        await db.SaveChangesAsync(cancellationToken);
        await LeaveCallAsync(conversation, command.UserId, cancellationToken);
        // also when the last one leaves: his other tabs drop the chat
        await PublishAsync(conversation.Id, [command.UserId], cancellationToken);
        return Result.Success();
    }

    // who leaves the chat leaves its running call and is disconnected from the room; the lock busy: the sweep does it at its next run
    private async Task LeaveCallAsync(ChatConversation conversation, Guid userId, CancellationToken cancellationToken)
    {
        var calls = services.GetRequiredService<ChatCalls>();
        await using var held = await locks.AcquireAsync(ChatCalls.Lock(conversation.Id), TimeSpan.FromSeconds(10), cancellationToken);
        if (held is not null && await calls.RunningAsync(conversation.Id, cancellationToken) is { } call)
        {
            await calls.LeaveAsync(call, conversation, [userId], cancellationToken);
        }
    }

    public async Task<Result> HandleAsync(MarkChatReadByIdCommand command, CancellationToken cancellationToken) =>
        await MarkReadAsync(command.ConversationId, cancellationToken) ? Result.Success() : ChatErrors.NotFound;

    public async Task<Result> HandleAsync(HideChatCommand command, CancellationToken cancellationToken)
    {
        if (await views.FindAsync(command.ConversationId, cancellationToken) is not { } conversation)
        {
            return ChatErrors.NotFound;
        }

        // a free group chat is left: nothing would bring it back, it has no picker like people and groups
        if (conversation is { IsGroup: true, GroupId: null })
        {
            return ChatErrors.LeaveInstead;
        }

        var me = views.Me;
        var now = clock.GetUtcNow();
        var member = await db.Set<ChatMember>().SingleOrDefaultAsync(m => m.ConversationId == conversation.Id && m.UserId == me, cancellationToken)
                     ?? ReadMark(conversation, me, now);
        member.HiddenAt = now;
        member.LastReadAt = now;
        await db.SaveChangesAsync(cancellationToken);
        await broadcast.SendAsync([me], ChatEvents.Hidden, new ChatHiddenDto(conversation.Id), cancellationToken);
        return Result.Success();
    }

    /// <summary>The chat for the current user who opened it; a chat he had hidden is back on his list, also in his other tabs.</summary>
    private async Task<ChatConversationDto> ShowAsync(Guid conversationId, CancellationToken cancellationToken)
    {
        var me = views.Me;
        if (await db.Set<ChatMember>().SingleOrDefaultAsync(m => m.ConversationId == conversationId && m.UserId == me && m.HiddenAt != null, cancellationToken) is { } hidden)
        {
            hidden.HiddenAt = null;
            await db.SaveChangesAsync(cancellationToken);
            var dto = await views.ConversationAsync(conversationId, cancellationToken);
            await broadcast.SendAsync([me], ChatEvents.Conversation, dto, cancellationToken);
            return dto;
        }

        return await views.ConversationAsync(conversationId, cancellationToken);
    }

    /// <summary>Moves the read mark of the current user to now when someone else wrote since; false when he is not in the chat.</summary>
    public async Task<bool> MarkReadAsync(Guid conversationId, CancellationToken cancellationToken)
    {
        if (await views.FindAsync(conversationId, cancellationToken) is not { } conversation)
        {
            return false;
        }

        var me = views.Me;
        var member = await db.Set<ChatMember>().SingleOrDefaultAsync(m => m.ConversationId == conversationId && m.UserId == me, cancellationToken);
        var readAt = member?.LastReadAt;
        var unread = await db.Set<ChatMessage>().AnyAsync(m => m.ConversationId == conversationId && m.FromUserId != me && (readAt == null || m.SentAt > readAt), cancellationToken);
        if (unread)
        {
            var now = clock.GetUtcNow();
            (member ?? ReadMark(conversation, me, now)).LastReadAt = now;
            await db.SaveChangesAsync(cancellationToken);
            // in the chat of a group nobody sees the others' read marks: only the reader's own tabs follow, not thousands of members
            var members = conversation.GroupId is null ? await views.MemberIdsAsync(conversationId, cancellationToken) : [me];
            var sender = conversation.IsGroup ? Guid.Empty : members.FirstOrDefault(id => id != me);
            await broadcast.SendAsync(members, ChatEvents.Read, new ChatReadDto(me, sender, now) { ConversationId = conversationId }, cancellationToken);
        }

        return true;
    }

    /// <summary>The read mark of a member of the chat of a group, added the first time he reads or writes there; it grants nothing.</summary>
    public ChatMember ReadMark(ChatConversation conversation, Guid userId, DateTimeOffset now)
    {
        var member = Member(conversation, userId, now, false);
        db.Add(member);
        return member;
    }

    public async Task<Result> HandleAsync(ChatTypingCommand command, CancellationToken cancellationToken)
    {
        if (await views.FindAsync(command.ConversationId, cancellationToken) is null)
        {
            return ChatErrors.NotFound;
        }

        var members = await views.MemberIdsAsync(command.ConversationId, cancellationToken);
        await broadcast.SendAsync(members.Where(id => id != views.Me), ChatEvents.Typing, new ChatTypingDto(command.ConversationId, views.Me), cancellationToken);
        return Result.Success();
    }

    /// <summary>A free group chat of the current user that he administers; otherwise the error that says why not.</summary>
    private async Task<(ChatConversation? Conversation, Error? Error)> AdministeredAsync(Guid conversationId, CancellationToken cancellationToken)
    {
        if (await views.FindAsync(conversationId, cancellationToken) is not { } conversation)
        {
            return (null, ChatErrors.NotFound);
        }

        if (conversation.GroupId is not null)
        {
            return (null, ChatErrors.FollowsGroup);
        }

        if (!conversation.IsGroup)
        {
            return (null, ChatErrors.NotAGroup);
        }

        var me = views.Me;
        return await db.Set<ChatMember>().AnyAsync(m => m.ConversationId == conversation.Id && m.UserId == me && m.IsOwner, cancellationToken)
            ? (conversation, null)
            : (null, ChatErrors.NotOwner);
    }

    private async Task<List<Guid>> KnownAsync(IEnumerable<Guid> userIds, CancellationToken cancellationToken)
    {
        var ids = userIds.Where(id => id != views.Me).Distinct().ToList();
        return await (await views.PeopleAsync(cancellationToken)).Where(u => ids.Contains(u.Id)).Select(u => u.Id).ToListAsync(cancellationToken);
    }

    private async Task<ChatConversationDto> PublishAsync(Guid conversationId, IReadOnlyList<Guid> alsoTo, CancellationToken cancellationToken)
    {
        var dto = await views.ConversationAsync(conversationId, cancellationToken, onlyMine: false);
        var members = dto.GroupId is null ? dto.Members.Select(m => m.UserId) : await views.MemberIdsAsync(conversationId, cancellationToken);
        await broadcast.SendAsync(members.Concat(alsoTo), ChatEvents.Conversation, dto, cancellationToken);
        return dto;
    }

    private static ChatMember Member(ChatConversation conversation, Guid userId, DateTimeOffset now, bool owner) =>
        new() { TenantId = conversation.TenantId, ConversationId = conversation.Id, UserId = userId, JoinedAt = now, LastReadAt = now, IsOwner = owner };
}
