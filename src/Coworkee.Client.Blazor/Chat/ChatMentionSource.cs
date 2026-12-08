using Coworkee.Client.Blazor.Search;
using Coworkee.Contracts.Chat;

namespace Coworkee.Client.Blazor.Chat;

/// <summary>
/// Suggestions of the chat editor: <c>@</c> the members of the chat (without the user; only they read the message and hear about the mention), or without a chat
/// the people <i>Chat with…</i> finds, best matches first, and the assistant; <c>#</c> records of the global search the user may see. The editor asks on every key: a search waits for a pause, and a newer one answers for the older ones still running,
/// so a slow answer to "@a" never replaces the list for "@anna".
/// </summary>
/// <param name="assistant">Whether the user may mention the assistant (<see cref="ChatAi.Mention"/>, offered first for <c>@</c>, <c>@a</c>, <c>@ai</c>); null offers it never.</param>
/// <param name="conversation">The chat written in and the user: its members are the people offered; null (or an empty chat id) offers the people of <i>Chat with…</i>.</param>
public sealed class ChatMentionSource(IChatApi chat, IGlobalSearchApi? search, Func<Task<bool>>? assistant = null, Func<(Guid Chat, Guid Me)>? conversation = null)
{
    public const int MaxSuggestions = 8;
    private const int MinRecordQuery = 2;
    private static readonly TimeSpan RecordTimeout = TimeSpan.FromSeconds(4);
    private Task<IEnumerable<ChatMentionItem>>? _newest;
    private int _asked;

    /// <summary>How long a search waits for the next key before it asks the server.</summary>
    public TimeSpan Pause { get; init; } = TimeSpan.FromMilliseconds(150);

    public async Task<IEnumerable<ChatMentionItem>> SearchAsync(char denotation, string term)
    {
        var search = _newest = LoadAsync(denotation, term.Trim());
        var found = await search;
        while (!ReferenceEquals(search, _newest))
        {
            search = _newest;
            found = await search;
        }

        return found;
    }

    private async Task<IEnumerable<ChatMentionItem>> LoadAsync(char denotation, string term)
    {
        var asked = ++_asked;
        if (Pause > TimeSpan.Zero)
        {
            await Task.Delay(Pause);
        }

        if (asked != _asked)
        {
            // a newer search runs and answers for this one
            return [];
        }

        try
        {
            return denotation == '@' ? await PeopleAsync(term) : await RecordsAsync(term);
        }
        catch (Exception exception) when (exception is Api.ApiException or HttpRequestException)
        {
            return [];
        }
    }

    private async Task<IEnumerable<ChatMentionItem>> PeopleAsync(string term)
    {
        var search = term.Length == 0 ? null : term;
        var people = conversation?.Invoke() is ({ } id, var me) && id != Guid.Empty
            ? (await chat.GetMembersAsync(id, search, 0, MaxSuggestions + 1)).Where(m => m.UserId != me).Take(MaxSuggestions)
                .Select(m => new ChatMentionItem(ChatMentionItem.User, m.UserId.ToString(), m.Name))
            : (await chat.FindPeopleAsync(search, MaxSuggestions)).Select(p => new ChatMentionItem(ChatMentionItem.User, p.UserId.ToString(), p.Name));
        return ChatAi.Mention.Label.StartsWith(term, StringComparison.OrdinalIgnoreCase) && assistant is not null && await assistant()
            ? [ChatAi.Mention, .. people.Take(MaxSuggestions - 1)]
            : people;
    }

    private async Task<IEnumerable<ChatMentionItem>> RecordsAsync(string term)
    {
        if (search is null || term.Length < MinRecordQuery)
        {
            return [];
        }

        using var timeout = new CancellationTokenSource(RecordTimeout);
        var found = new List<ChatMentionItem>();
        try
        {
            await foreach (var item in search.StreamAsync(term, null, 3, timeout.Token))
            {
                if (item.Hit is { Id: { Length: > 0 } id, Provider: not "chats" } hit)
                {
                    found.Add(new ChatMentionItem(ChatMentionItem.Entity, id, hit.Title, hit.Provider, hit.Url, hit.Icon));
                }

                if (found.Count == MaxSuggestions)
                {
                    break;
                }
            }
        }
        catch (OperationCanceledException)
        {
        }

        return found;
    }
}
