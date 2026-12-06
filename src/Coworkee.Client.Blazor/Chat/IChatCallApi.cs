using Coworkee.Contracts.Chat;

namespace Coworkee.Client.Blazor.Chat;

/// <summary>The calls of the chat (<c>/api/v1/chat/calls</c>, <c>/api/v1/chat/chats/{id}/call</c>).</summary>
public interface IChatCallApi
{
    /// <summary>Whether the user can start calls: LiveKit configured, calls switched on, <c>Chat.Calls</c> granted.</summary>
    Task<ChatCallStatusDto> GetStatusAsync(CancellationToken cancellationToken = default);

    /// <summary>Starts the call of a chat or joins the running one; the token connects this browser to its room.</summary>
    Task<ChatCallTokenDto> JoinAsync(Guid conversationId, bool video, CancellationToken cancellationToken = default);

    Task LeaveAsync(Guid conversationId, CancellationToken cancellationToken = default);

    Task DeclineAsync(Guid conversationId, CancellationToken cancellationToken = default);
}

internal sealed class ChatCallApi(HttpClient http) : Api.ApiClientBase(http), IChatCallApi
{
    private const string Root = "api/v1/chat";

    public Task<ChatCallStatusDto> GetStatusAsync(CancellationToken cancellationToken = default) => GetAsync<ChatCallStatusDto>($"{Root}/calls/status", cancellationToken);

    public Task<ChatCallTokenDto> JoinAsync(Guid conversationId, bool video, CancellationToken cancellationToken = default) =>
        SendAsync<ChatCallTokenDto>(HttpMethod.Post, $"{Root}/chats/{conversationId}/call", new JoinChatCallRequest(video), cancellationToken);

    public Task LeaveAsync(Guid conversationId, CancellationToken cancellationToken = default) =>
        SendAsync(HttpMethod.Post, $"{Root}/chats/{conversationId}/call/leave", null, cancellationToken);

    public Task DeclineAsync(Guid conversationId, CancellationToken cancellationToken = default) =>
        SendAsync(HttpMethod.Post, $"{Root}/chats/{conversationId}/call/decline", null, cancellationToken);
}
