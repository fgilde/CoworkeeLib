using System.Text.Json;
using Coworkee.Client.Blazor.Api;
using Coworkee.Client.Blazor.Chat;
using Coworkee.Client.Blazor.Components.Data;
using Coworkee.Client.Blazor.Localization;
using Coworkee.Client.Blazor.Realtime;
using Coworkee.Client.Blazor.Security;
using Coworkee.Contracts.Chat;
using Coworkee.Contracts.Realtime;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.JSInterop;
using MudBlazor;

namespace Coworkee.Client.Blazor.Components.Chat;

/// <summary>
/// The messages of one chat with its composer, live: new, changed and deleted messages, reactions, read marks and who is writing.
/// Used by the chat page and the mini chats; marks the chat read while it shows.
/// </summary>
public partial class ChatThread : IAsyncDisposable
{
    private const int PageSize = 50;
    private static readonly TimeSpan TypingShows = TimeSpan.FromSeconds(5);

    private readonly Dictionary<Guid, DateTimeOffset> _typing = [];
    private readonly Dictionary<Guid, string> _names = [];
    // the answers the assistant works on, by the message it answers
    private readonly Dictionary<Guid, ChatAiStateDto> _ai = [];
    private List<ChatMessageDto> _messages = [];
    private ChatConversationDto? _conversation;
    private ChatMessageDto? _replyTo;
    private ChatMessageDto? _editing;
    private ElementReference _list;
    private IAsyncDisposable? _subscription;
    private Guid _me;
    private Guid _loaded;
    private string? _searched;
    private bool _more;
    private bool _scroll;
    private bool _shown = true;

    [Inject] private IChatApi Api { get; set; } = null!;

    [Inject] private RealtimeClient Realtime { get; set; } = null!;

    [Inject] private ISnackbar Snackbar { get; set; } = null!;

    [Inject] private IDialogService Dialogs { get; set; } = null!;

    [Inject] private IJSRuntime JS { get; set; } = null!;

    [Inject] private CoworkeeLocalizer L { get; set; } = null!;

    [Inject] private People.UserCards Cards { get; set; } = null!;

    [CascadingParameter] private Task<AuthenticationState>? AuthenticationState { get; set; }

    [Parameter, EditorRequired] public Guid ConversationId { get; set; }

    /// <summary>The narrow form of a mini chat.</summary>
    [Parameter] public bool Compact { get; set; }

    /// <summary>Shows only the messages containing every word.</summary>
    [Parameter] public string? Search { get; set; }

    [Parameter] public string? Height { get; set; }

    /// <summary>False while the chat is in a tab behind another: new messages stay unread until it shows again.</summary>
    [Parameter] public bool Visible { get; set; } = true;

    public ChatConversationDto? Conversation => _conversation;

    private List<string> Typing =>
        [.. _typing.Where(t => DateTimeOffset.UtcNow - t.Value < TypingShows).Select(t => _conversation?.Members.FirstOrDefault(m => m.UserId == t.Key)?.Name ?? _names.GetValueOrDefault(t.Key, string.Empty))];

    protected override async Task OnInitializedAsync()
    {
        var user = AuthenticationState is null ? null : (await AuthenticationState).User;
        if (ClientUser.From(user).TryGetUserId(out _me))
        {
            _subscription = await Realtime.SubscribeAsync(RealtimeTopics.User(_me), envelope => InvokeAsync(() => ReceiveAsync(envelope)));
        }

        Realtime.Reconnected += ReconnectedAsync;
    }

    protected override async Task OnParametersSetAsync()
    {
        if (_loaded != ConversationId || _searched != Search)
        {
            _loaded = ConversationId;
            _searched = Search;
            _replyTo = null;
            _editing = null;
            _typing.Clear();
            _ai.Clear();
            await Snackbar.RunAsync(LoadAsync);
        }
        else if (Visible && !_shown)
        {
            // back in front: what came meanwhile is read now
            await MarkReadAsync();
        }

        _shown = Visible;
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (_scroll)
        {
            _scroll = false;
            try
            {
                var module = await JS.InvokeAsync<IJSObjectReference>("import", "./_content/Coworkee.Client.Blazor/chat.js");
                await module.InvokeVoidAsync("scrollToEnd", _list);
            }
            catch (JSException)
            {
            }
        }
    }

    public async ValueTask DisposeAsync()
    {
        Realtime.Reconnected -= ReconnectedAsync;
        if (_subscription is not null)
        {
            await _subscription.DisposeAsync();
        }
    }

    // messages of the time without connection are missing, and an answer of the assistant the server stopped writing (a restart) never says it is
    // done: the chat loads again, where the answer or the note to ask again is
    private Task ReconnectedAsync() => InvokeAsync(async () =>
    {
        await Snackbar.RunAsync(LoadAsync);
        StateHasChanged();
    });

    private async Task LoadAsync()
    {
        _conversation = await Api.GetChatAsync(ConversationId);
        var page = await Api.GetMessagesAsync(ConversationId, null, string.IsNullOrWhiteSpace(Search) ? null : Search);
        _messages = [.. page];
        // answers that are there now
        foreach (var answered in _messages.Where(m => m.FromUserId == ChatAi.UserId && m.ReplyTo is not null).Select(m => m.ReplyTo!.Id))
        {
            _ai.Remove(answered);
        }

        _more = page.Count >= PageSize;
        _scroll = true;
        await MarkReadAsync();
    }

    private Task OlderAsync() => Snackbar.RunAsync(async () =>
    {
        var page = await Api.GetMessagesAsync(ConversationId, _messages.FirstOrDefault()?.SentAt);
        _messages.InsertRange(0, page.Where(m => _messages.All(x => x.Id != m.Id)));
        _more = page.Count >= PageSize;
    });

    private void Arrived(ChatMessageDto message)
    {
        Upsert(message);
        _scroll = true;
    }

    private void Upsert(ChatMessageDto message)
    {
        var index = _messages.FindIndex(m => m.Id == message.Id);
        if (index >= 0)
        {
            _messages[index] = message;
        }
        else if (string.IsNullOrWhiteSpace(Search))
        {
            _messages.Add(message);
            _scroll = true;
        }
    }

    private async Task DeleteAsync(ChatMessageDto message)
    {
        if (await Dialogs.ConfirmAsync(L["Delete message"], L["Delete this message for everyone?"], L["Delete"], L["Cancel"], Icons.Material.Outlined.Delete))
        {
            await Snackbar.RunAsync(() => Api.DeleteAsync(message.Id));
        }
    }

    private Task ReactAsync(ChatMessageDto message, string emoji) => Snackbar.RunAsync(async () => Upsert(await Api.ReactAsync(message.Id, emoji)));

    private async Task ReceiveAsync(RealtimeEnvelope envelope)
    {
        switch (envelope.Type)
        {
            case ChatEvents.Message when envelope.Payload.Deserialize<ChatMessageDto>(JsonSerializerOptions.Web) is { } message && message.ConversationId == ConversationId:
                // records are only resolved with the reader's rights: such a message is loaded again
                Upsert(message.HasEntityMentions && !message.Deleted ? await Api.GetMessageAsync(message.Id) : message);
                _typing.Remove(message.FromUserId);
                if (message.FromUserId == ChatAi.UserId && message.ReplyTo is { } answered)
                {
                    _ai.Remove(answered.Id);
                }

                if (message.FromUserId != _me)
                {
                    await MarkReadAsync();
                }

                break;
            case ChatEvents.Read when envelope.Payload.Deserialize<ChatReadDto>(JsonSerializerOptions.Web) is { } read && read.ConversationId == ConversationId && _conversation is not null:
                _conversation = _conversation with
                {
                    Members = [.. _conversation.Members.Select(m => m.UserId == read.ReaderId ? m with { LastReadAt = read.ReadAt } : m)],
                };
                break;
            case ChatEvents.Typing when envelope.Payload.Deserialize<ChatTypingDto>(JsonSerializerOptions.Web) is { } typing && typing.ConversationId == ConversationId:
                _typing[typing.UserId] = DateTimeOffset.UtcNow;
                // the chat of a group lists no members: the name comes from the user cards
                if (_conversation?.Members.All(m => m.UserId != typing.UserId) == true && !_names.ContainsKey(typing.UserId))
                {
                    _names[typing.UserId] = (await Cards.GetAsync(typing.UserId))?.Name ?? string.Empty;
                }

                _ = ForgetTypingAsync();
                break;
            case ChatEvents.Ai when envelope.Payload.Deserialize<ChatAiStateDto>(JsonSerializerOptions.Web) is { } working && working.ConversationId == ConversationId:
                if (working.Done)
                {
                    _ai.Remove(working.ReplyToId);
                }
                else
                {
                    _ai[working.ReplyToId] = working;
                    _scroll = true;
                }

                break;
            case ChatEvents.Conversation when envelope.Payload.Deserialize<ChatConversationDto>(JsonSerializerOptions.Web) is { } conversation && conversation.Id == ConversationId:
                // the owner of the group is the reader's own: a message to all members does not carry it
                _conversation = conversation.GroupId is not null || conversation.Members.Any(m => m.UserId == _me)
                    ? conversation with { Unread = 0, OwnsGroup = _conversation?.OwnsGroup == true }
                    : _conversation;
                break;
            default:
                return;
        }

        StateHasChanged();
    }

    private async Task ForgetTypingAsync()
    {
        await Task.Delay(TypingShows);
        await InvokeAsync(StateHasChanged);
    }

    private async Task MarkReadAsync()
    {
        try
        {
            if (Visible && string.IsNullOrWhiteSpace(Search) && _messages.Any(m => m.FromUserId != _me))
            {
                await Api.MarkChatReadAsync(ConversationId);
            }
        }
        catch (Exception exception) when (exception is ApiException or HttpRequestException)
        {
        }
    }
}
