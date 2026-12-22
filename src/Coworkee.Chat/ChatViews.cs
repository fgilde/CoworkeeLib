using Coworkee.Application.Authorization;
using Coworkee.Contracts.Chat;
using Coworkee.Contracts.Identity;
using Coworkee.Core.Security;
using Coworkee.Identity.Domain;
using Coworkee.Identity.Groups;
using Coworkee.Infrastructure.Persistence;
using Coworkee.Settings;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Coworkee.Chat;

/// <summary>Who is who in the chats of the current user, and how conversations and messages look to him.</summary>
internal sealed class ChatViews(CoworkeeDbContext db, ICurrentUser currentUser, ChatEntityAccess entities, IServiceProvider services)
{
    private bool? _subgroups;
    private IQueryable<User>? _people;
    private (bool Read, IReadOnlyList<Guid>? Ids) _restriction;

    public Guid Me => currentUser.UserId ?? throw new InvalidOperationException("Chat needs a signed-in user.");

    public Guid TenantId => currentUser.TenantId ?? throw new InvalidOperationException("Chat needs an organisation.");

    /// <summary>
    /// The people the current user finds and adds: everyone active in the organisation, or with <see cref="ChatSettings.PeopleOfMyGroupsOnly"/> those who
    /// share a group with him (<see cref="RelatedGroups"/>); holders of <c>Identity.Groups.ScopeAll</c> always find everyone.
    /// </summary>
    public async Task<IQueryable<User>> PeopleAsync(CancellationToken cancellationToken)
    {
        if (_people is not null)
        {
            return _people;
        }

        var people = db.Set<User>().Where(u => u.TenantId == currentUser.TenantId && u.IsActive);
        var restriction = await RestrictionAsync(cancellationToken);
        if (services.GetService<ISettingProvider>() is { } settings && await settings.GetAsync<bool>(ChatSettings.PeopleOfMyGroupsOnly, cancellationToken)
            && (restriction is not null || !await services.GetRequiredService<IPermissionChecker>().IsGrantedAsync(IdentityPermissions.Groups.ScopeAll, cancellationToken)))
        {
            var me = Me;
            var related = RelatedGroups(await SubgroupsAsync(cancellationToken));
            if (restriction is not null)
            {
                var only = restriction.ToList();
                related = related.Where(g => only.Contains(g.Id));
            }

            people = people.Where(u => u.Id == me || u.Groups.Any(m => related.Any(g => g.Id == m.GroupId)));
        }

        return _people = people;
    }

    /// <summary>
    /// Conversations the current user is in: direct and free group chats by his <see cref="ChatMember"/> row, chats of groups of the organisation by his
    /// membership in the group (<see cref="ChatGroupsAsync"/>), so leaving the group closes its chat at once.
    /// </summary>
    public async Task<IQueryable<ChatConversation>> MineAsync(CancellationToken cancellationToken)
    {
        var me = Me;
        var groups = await ChatGroupsAsync(cancellationToken);
        return db.Set<ChatConversation>().Where(c =>
            (c.GroupId == null && db.Set<ChatMember>().Any(m => m.ConversationId == c.Id && m.UserId == me))
            || (c.GroupId != null && groups.Any(g => g.Id == c.GroupId)));
    }

    /// <summary>
    /// The groups whose chat the current user is in: the groups he is a member of and, when a membership includes the sub-groups
    /// (<c>Groups.MembershipIncludesSubgroups</c>, as for data), all groups below them. Never the default group, which every new user joins:
    /// it is no unit of anyone, a membership there reaches nothing. <c>Identity.Groups.ScopeAll</c> reaches data, not chats.
    /// </summary>
    public async Task<IQueryable<UserGroup>> ChatGroupsAsync(CancellationToken cancellationToken)
    {
        var me = Me;
        var groups = db.Set<UserGroup>().Where(g => !g.IsDefault);
        var direct = groups.Where(g => g.Members.Any(m => m.UserId == me));
        var chats = await SubgroupsAsync(cancellationToken)
            ? groups.Where(g => direct.Any(d => d.Id == g.Id || (g.Code != null && d.Code != null && g.Code.StartsWith(d.Code + "."))))
            : direct;
        // an API key restricted to groups is in the chats of those groups only
        return await RestrictionAsync(cancellationToken) is { } restriction && restriction.ToList() is var only ? chats.Where(g => only.Contains(g.Id)) : chats;
    }

    private async Task<IReadOnlyList<Guid>?> RestrictionAsync(CancellationToken cancellationToken)
    {
        if (!_restriction.Read)
        {
            _restriction = (true, services.GetService<Application.Groups.IGroupScope>() is { } scope ? await scope.RestrictionAsync(cancellationToken) : null);
        }

        return _restriction.Ids;
    }

    /// <summary>The groups of people who share a group chat with the current user: his groups and, with sub-groups included, those above and below them.</summary>
    private IQueryable<UserGroup> RelatedGroups(bool subgroups)
    {
        var me = Me;
        var groups = db.Set<UserGroup>().Where(g => !g.IsDefault);
        var direct = groups.Where(g => g.Members.Any(m => m.UserId == me));
        return subgroups
            ? groups.Where(g => direct.Any(d => d.Id == g.Id
                || (g.Code != null && d.Code != null && (g.Code.StartsWith(d.Code + ".") || d.Code.StartsWith(g.Code + ".")))))
            : direct;
    }

    /// <summary>
    /// The active members of a group's chat: the group's own members and, when a membership includes the sub-groups, the members of the groups above it
    /// (they work in it too). The mirror of <see cref="ChatGroupsAsync"/>.
    /// </summary>
    public async Task<IQueryable<User>> GroupMembersAsync(Guid groupId, CancellationToken cancellationToken)
    {
        var groups = db.Set<UserGroup>().Where(g => !g.IsDefault);
        var target = groups.Where(g => g.Id == groupId);
        var reaching = await SubgroupsAsync(cancellationToken)
            ? groups.Where(a => target.Any(g => g.Id == a.Id || (g.Code != null && a.Code != null && g.Code.StartsWith(a.Code + "."))))
            : target;
        return db.Set<User>().Where(u => u.IsActive && u.Groups.Any(m => reaching.Any(a => a.Id == m.GroupId)));
    }

    private async Task<bool> SubgroupsAsync(CancellationToken cancellationToken) =>
        _subgroups ??= services.GetService<ISubgroupMembershipSwitch>() is not { } subgroups || await subgroups.IsEnabledAsync(cancellationToken);

    /// <summary>The conversation when the current user is in it, tracked.</summary>
    public async Task<ChatConversation?> FindAsync(Guid conversationId, CancellationToken cancellationToken) =>
        await (await MineAsync(cancellationToken)).Where(c => c.Id == conversationId).SingleOrDefaultAsync(cancellationToken);

    /// <summary>Everyone in the chat: the rows of a direct or free group chat, the group's members for the chat of a group.</summary>
    public async Task<List<Guid>> MemberIdsAsync(Guid conversationId, CancellationToken cancellationToken) =>
        await db.Set<ChatConversation>().Where(c => c.Id == conversationId).Select(c => c.GroupId).SingleOrDefaultAsync(cancellationToken) is { } groupId
            ? await (await GroupMembersAsync(groupId, cancellationToken)).Select(u => u.Id).ToListAsync(cancellationToken)
            : await db.Set<ChatMember>().Where(m => m.ConversationId == conversationId).Select(m => m.UserId).ToListAsync(cancellationToken);

    /// <summary>The chats the current user took off his list (<see cref="ChatMember.HiddenAt"/>).</summary>
    public IQueryable<Guid> HiddenIds()
    {
        var me = Me;
        return db.Set<ChatMember>().Where(m => m.UserId == me && m.HiddenAt != null).Select(m => m.ConversationId);
    }

    /// <summary>The members who took the chat off their list.</summary>
    public async Task<HashSet<Guid>> HiddenMembersAsync(Guid conversationId, CancellationToken cancellationToken) =>
        [.. await db.Set<ChatMember>().Where(m => m.ConversationId == conversationId && m.HiddenAt != null).Select(m => m.UserId).ToListAsync(cancellationToken)];

    public async Task<Dictionary<Guid, string>> NamesAsync(IEnumerable<Guid> userIds, CancellationToken cancellationToken)
    {
        var ids = userIds.Distinct().ToList();
        return (await db.Set<User>().AsNoTracking().Where(u => ids.Contains(u.Id) && u.TenantId == currentUser.TenantId)
                .Select(u => new { u.Id, u.FirstName, u.LastName, u.Email }).ToListAsync(cancellationToken))
            .ToDictionary(u => u.Id, u => Name(u.FirstName, u.LastName, u.Email));
    }

    public static string Name(string? firstName, string? lastName, string? email) =>
        string.Join(' ', new[] { firstName, lastName }.Where(n => !string.IsNullOrWhiteSpace(n))) is { Length: > 0 } name ? name : email ?? string.Empty;

    /// <summary>People whose first name, last name or email contains every word of <paramref name="search"/>, case-insensitive.</summary>
    public static IQueryable<User> Matching(IQueryable<User> people, string? search)
    {
        foreach (var word in (search ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var lower = word.ToLower();
            people = people.Where(u => (u.FirstName != null && u.FirstName.ToLower().Contains(lower)) || (u.LastName != null && u.LastName.ToLower().Contains(lower))
                                       || (u.Email != null && u.Email.ToLower().Contains(lower)));
        }

        return people;
    }

    public static IOrderedQueryable<User> ByName(IQueryable<User> people) =>
        people.OrderBy(u => u.FirstName ?? u.Email).ThenBy(u => u.LastName).ThenBy(u => u.Id);

    public async Task<ChatConversationDto> ConversationAsync(Guid conversationId, CancellationToken cancellationToken, bool onlyMine = true) =>
        (await ConversationsAsync(db.Set<ChatConversation>().Where(c => c.Id == conversationId), cancellationToken, onlyMine)).Single();

    /// <summary>
    /// The conversations among <paramref name="which"/> the current user is in (any with <paramref name="onlyMine"/> false), newest first. Members are
    /// listed for direct and free group chats only; the chat of a group shows the group's name and member count.
    /// </summary>
    public async Task<IReadOnlyList<ChatConversationDto>> ConversationsAsync(IQueryable<ChatConversation> which, CancellationToken cancellationToken, bool onlyMine = true)
    {
        var me = Me;
        if (onlyMine)
        {
            var mine = await MineAsync(cancellationToken);
            which = which.Where(c => mine.Any(x => x.Id == c.Id));
        }

        var conversations = await which.AsNoTracking().ToListAsync(cancellationToken);
        var ids = conversations.Select(c => c.Id).ToList();
        var listed = conversations.Where(c => c.GroupId is null).Select(c => c.Id).ToList();
        var members = await db.Set<ChatMember>().AsNoTracking().Where(m => listed.Contains(m.ConversationId)).ToListAsync(cancellationToken);
        var names = await NamesAsync(members.Select(m => m.UserId), cancellationToken);
        var groupIds = conversations.Where(c => c.GroupId is not null).Select(c => c.GroupId!.Value).ToList();
        var groupNames = await db.Set<UserGroup>().AsNoTracking().Where(g => groupIds.Contains(g.Id)).ToDictionaryAsync(g => g.Id, g => g.Name, cancellationToken);
        // for the reader only: a message to all members leaves it out
        var ownGroups = onlyMine && groupIds.Count > 0
            ? await db.Set<UserGroupMember>().Where(m => groupIds.Contains(m.GroupId) && m.UserId == me && m.IsOwner).Select(m => m.GroupId).ToListAsync(cancellationToken)
            : [];
        // ponytail: one count per group chat in the list; a grouped query when people sit in hundreds of group chats
        var groupSizes = new Dictionary<Guid, int>();
        foreach (var groupId in groupIds)
        {
            groupSizes[groupId] = await (await GroupMembersAsync(groupId, cancellationToken)).CountAsync(cancellationToken);
        }

        var last = await db.Set<ChatMessage>().AsNoTracking().Where(m => ids.Contains(m.ConversationId))
            .GroupBy(m => m.ConversationId)
            .Select(g => g.OrderByDescending(m => m.SentAt).Select(m => new { m.ConversationId, m.Text, m.SentAt, m.DeletedAt, m.CallId }).First())
            .ToDictionaryAsync(m => m.ConversationId, cancellationToken);
        var callIds = last.Values.Where(m => m.CallId is not null).Select(m => m.CallId!.Value).ToList();
        var calls = await db.Set<ChatCall>().AsNoTracking().Where(c => (ids.Contains(c.ConversationId) && c.EndedAt == null) || callIds.Contains(c.Id)).ToListAsync(cancellationToken);
        var runningIds = calls.Where(c => c.EndedAt is null).Select(c => c.Id).ToList();
        var inCalls = await db.Set<ChatCallParticipant>().AsNoTracking().Where(p => runningIds.Contains(p.CallId)).ToListAsync(cancellationToken);
        var unread = await Unread(db.Set<ChatMessage>().Where(m => ids.Contains(m.ConversationId)), me)
            .GroupBy(m => m.ConversationId).Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(g => g.Key, g => g.Count, cancellationToken);
        return conversations
            .Select(c =>
            {
                var people = members.Where(m => m.ConversationId == c.Id)
                    .Select(m => new ChatMemberDto(m.UserId, names.GetValueOrDefault(m.UserId, string.Empty), m.LastReadAt, m.IsOwner))
                    .OrderBy(m => m.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
                var name = c.GroupId is { } groupId ? groupNames.GetValueOrDefault(groupId, string.Empty)
                    : c.IsGroup ? c.Name ?? string.Empty
                    : people.FirstOrDefault(p => p.UserId != me)?.Name ?? string.Empty;
                var lastMessage = last.GetValueOrDefault(c.Id);
                return new ChatConversationDto(c.Id, c.IsGroup, name, people, lastMessage?.DeletedAt is null ? lastMessage?.Text : null, lastMessage?.SentAt,
                    unread.GetValueOrDefault(c.Id))
                {
                    GroupId = c.GroupId,
                    MemberCount = c.GroupId is { } id ? groupSizes.GetValueOrDefault(id) : people.Count,
                    OwnsGroup = c.GroupId is { } owned && ownGroups.Contains(owned),
                    Call = calls.FirstOrDefault(x => x.ConversationId == c.Id && x.EndedAt is null) is { } call
                        ? ChatCalls.ToDto(call, inCalls.Where(p => p.CallId == call.Id), ChatCalls.Rings(c))
                        : null,
                    LastCall = lastMessage is { DeletedAt: null, CallId: { } lastCall } && calls.FirstOrDefault(x => x.Id == lastCall) is { } ended ? ChatCalls.Summary(ended) : null,
                };
            })
            .OrderByDescending(c => c.LastAt ?? DateTimeOffset.MinValue)
            .ToList();
    }

    public async Task<int> UnreadAsync(CancellationToken cancellationToken)
    {
        var mine = await MineAsync(cancellationToken);
        return await Unread(db.Set<ChatMessage>().Where(m => mine.Any(c => c.Id == m.ConversationId)), Me).CountAsync(cancellationToken);
    }

    // a message of someone else past the reader's read mark; without a mark (the chat of a group he never opened) every message counts; nothing of a hidden chat
    private IQueryable<ChatMessage> Unread(IQueryable<ChatMessage> messages, Guid me) =>
        messages.Where(message => message.FromUserId != me && message.DeletedAt == null
            && !db.Set<ChatMember>().Any(m => m.ConversationId == message.ConversationId && m.UserId == me
                                              && (m.HiddenAt != null || (m.LastReadAt != null && message.SentAt <= m.LastReadAt))));

    /// <param name="resolveEntities">False for realtime events: records show as restricted until the reader loads the message.</param>
    public async Task<List<ChatMessageDto>> MessagesAsync(IReadOnlyList<ChatMessage> messages, bool resolveEntities, CancellationToken cancellationToken)
    {
        if (messages.Count == 0)
        {
            return [];
        }

        var me = Me;
        var ids = messages.Select(m => m.Id).ToList();
        var conversationIds = messages.Select(m => m.ConversationId).Distinct().ToList();
        var conversations = await db.Set<ChatConversation>().AsNoTracking().Where(c => conversationIds.Contains(c.Id)).ToDictionaryAsync(c => c.Id, cancellationToken);
        var members = await db.Set<ChatMember>().AsNoTracking().Where(m => conversationIds.Contains(m.ConversationId)).ToListAsync(cancellationToken);
        var reactions = await db.Set<ChatReaction>().AsNoTracking().Where(r => ids.Contains(r.MessageId)).ToListAsync(cancellationToken);
        var attachments = await db.Set<ChatAttachment>().AsNoTracking().Where(a => a.MessageId != null && ids.Contains(a.MessageId.Value)).ToListAsync(cancellationToken);
        var replyIds = messages.Where(m => m.ReplyToId is not null).Select(m => m.ReplyToId!.Value).Distinct().ToList();
        var replies = await db.Set<ChatMessage>().AsNoTracking().Where(m => replyIds.Contains(m.Id))
            .Select(m => new { m.Id, m.FromUserId, m.Text, m.DeletedAt }).ToDictionaryAsync(m => m.Id, cancellationToken);
        var mentions = messages.Where(m => m.DeletedAt is null).ToDictionary(m => m.Id, m => ChatHtml.Mentions(m.Html));
        var names = await NamesAsync(mentions.Values.SelectMany(l => l).Where(m => m.Kind == ChatMentionItem.User).Select(m => Guid.Parse(m.Id)), cancellationToken);
        var visible = resolveEntities ? await entities.CheckAsync(mentions.Values.SelectMany(l => l), cancellationToken) : null;
        var callIds = messages.Where(m => m.CallId is not null).Select(m => m.CallId!.Value).ToList();
        Dictionary<Guid, ChatCall> calls = callIds.Count == 0 ? [] : await db.Set<ChatCall>().AsNoTracking().Where(c => callIds.Contains(c.Id)).ToDictionaryAsync(c => c.Id, cancellationToken);

        return
        [
            .. messages.Select(m =>
            {
                var conversation = conversations.GetValueOrDefault(m.ConversationId);
                var other = conversation is { IsGroup: false } ? members.FirstOrDefault(x => x.ConversationId == m.ConversationId && x.UserId != m.FromUserId) : null;
                var dto = new ChatMessageDto(m.Id, m.FromUserId, other?.UserId,
                    m.DeletedAt is null ? m.Text : string.Empty, m.SentAt, other?.LastReadAt >= m.SentAt ? other.LastReadAt : null)
                {
                    ConversationId = m.ConversationId,
                    EditedAt = m.EditedAt,
                    Deleted = m.DeletedAt is not null,
                };
                if (m.DeletedAt is not null)
                {
                    return dto;
                }

                var own = mentions[m.Id];
                return dto with
                {
                    Html = ChatHtml.Render(m.Html, m.Text, id => names.GetValueOrDefault(id), visible),
                    Source = m.FromUserId == me ? m.Html ?? ChatHtml.FromText(m.Text) : null,
                    HasEntityMentions = own.Any(x => x.Kind == ChatMentionItem.Entity),
                    ReplyTo = m.ReplyToId is { } replyId && replies.GetValueOrDefault(replyId) is { } reply
                        ? new ChatReplyDto(reply.Id, reply.FromUserId, reply.DeletedAt is null ? reply.Text : string.Empty)
                        : null,
                    Reactions = [.. reactions.Where(r => r.MessageId == m.Id).GroupBy(r => r.Emoji).Select(g => new ChatReactionDto(g.Key, [.. g.Select(r => r.UserId)]))],
                    Attachments = [.. attachments.Where(a => a.MessageId == m.Id).OrderBy(a => a.UploadedAt).Select(ToDto)],
                    Call = m.CallId is { } callId && calls.GetValueOrDefault(callId) is { } call ? ChatCalls.Summary(call) : null,
                };
            }),
        ];
    }

    public async Task<ChatMessageDto> MessageAsync(ChatMessage message, bool resolveEntities, CancellationToken cancellationToken) =>
        (await MessagesAsync([message], resolveEntities, cancellationToken)).Single();

    public static ChatAttachmentDto ToDto(ChatAttachment attachment) =>
        new(attachment.Id, attachment.Name, attachment.ContentType, attachment.Size) { HasThumbnail = attachment.ThumbnailKey is not null };
}
