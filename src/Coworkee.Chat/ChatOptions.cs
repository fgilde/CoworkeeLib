namespace Coworkee.Chat;

public sealed class ChatOptions
{
    public const string Section = "Coworkee:Chat";

    /// <summary>How long an uploaded file waits for its message; after that the cleanup deletes it.</summary>
    public TimeSpan UnsentAttachmentLifetime { get; set; } = TimeSpan.FromHours(24);

    /// <summary>The LiveKit server of the calls (<c>Coworkee:Chat:Calls</c>); without <see cref="ChatCallOptions.Url"/>, key and secret there are no calls.</summary>
    public ChatCallOptions Calls { get; set; } = new();
}

/// <summary>
/// The LiveKit server the calls run on: the app's own (UseChatCalls in the app host: a container locally, an Azure Container Instance on Azure) or any other. Key and secret stay on the
/// server: the browser gets only the access token of its call.
/// </summary>
public sealed class ChatCallOptions
{
    /// <summary>The address browsers connect to, e.g. <c>wss://livekit.example.com</c> or <c>ws://localhost:7880</c>.</summary>
    public string? Url { get; set; }

    public string? ApiKey { get; set; }

    public string? ApiSecret { get; set; }

    /// <summary>
    /// How long an access token admits its user to the room; LiveKit renews it for connected participants. Short, because leaving does not revoke it: the
    /// server disconnects who left, declined or is no member any more, and a token that leaks is of no use for long.
    /// </summary>
    public TimeSpan TokenLifetime { get; set; } = TimeSpan.FromMinutes(5);

    /// <summary>
    /// How long a call rings: when nobody answered by then it ends as missed (the chat message "Missed call", a notification to those rung who did not
    /// decline). A job ends it on the server, also when the caller closed his window.
    /// </summary>
    public TimeSpan RingTimeout { get; set; } = TimeSpan.FromSeconds(45);

    /// <summary>How long someone who got a token may take to connect before the sweep counts him as gone.</summary>
    public TimeSpan JoinGrace { get; set; } = TimeSpan.FromSeconds(45);

    public bool IsConfigured => !string.IsNullOrWhiteSpace(Url) && !string.IsNullOrWhiteSpace(ApiKey) && !string.IsNullOrWhiteSpace(ApiSecret);
}
