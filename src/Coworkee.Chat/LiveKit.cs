using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Options;

namespace Coworkee.Chat;

/// <summary>
/// The two things the server needs of LiveKit: access tokens (a JWT signed with HS256 by the API secret, as LiveKit's server SDKs make them) and the
/// participants of a room (RoomService over Twirp). No SDK: both are a few lines.
/// </summary>
internal sealed class LiveKit(HttpClient http, IOptions<ChatOptions> options, TimeProvider clock)
{
    public const string HttpClientName = "coworkee-livekit";

    private ChatCallOptions Calls => options.Value.Calls;

    /// <summary>The room of a chat's calls: every call of the chat meets there, so a call never splits over two rooms.</summary>
    public static string Room(Guid conversationId) => $"chat-{conversationId:N}";

    /// <summary>A token that admits <paramref name="identity"/> to <paramref name="room"/> to publish and subscribe.</summary>
    public string JoinToken(string room, Guid identity, string name) =>
        Sign(new Claims
        {
            Sub = identity.ToString(),
            Name = name,
            Video = new Grant { Room = room, RoomJoin = true, CanPublish = true, CanSubscribe = true, CanPublishData = true },
        }, Calls.TokenLifetime);

    /// <summary>The identities in <paramref name="room"/>; empty when the room does not exist (nobody joined, or LiveKit closed it after the last left).</summary>
    public async Task<IReadOnlyList<string>> ParticipantsAsync(string room, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(HttpBase(Calls.Url!), "twirp/livekit.RoomService/ListParticipants"))
        {
            Content = JsonContent.Create(new { room }),
        };
        request.Headers.Authorization = new("Bearer", Sign(new Claims { Video = new Grant { Room = room, RoomAdmin = true } }, TimeSpan.FromMinutes(1)));
        using var response = await http.SendAsync(request, cancellationToken);
        if (response.StatusCode == System.Net.HttpStatusCode.NotFound)
        {
            return [];
        }

        response.EnsureSuccessStatusCode();
        var list = await response.Content.ReadFromJsonAsync<ParticipantList>(cancellationToken);
        return [.. list?.Participants?.Select(p => p.Identity).OfType<string>() ?? []];
    }

    // LiveKit serves its API on the address of its signal connection, over http(s) instead of ws(s)
    internal static Uri HttpBase(string url)
    {
        var builder = new UriBuilder(url.TrimEnd('/') + "/");
        builder.Scheme = builder.Scheme switch { "wss" => "https", "ws" => "http", var other => other };
        builder.Port = builder.Uri.IsDefaultPort ? -1 : builder.Port;
        return builder.Uri;
    }

    private string Sign(Claims claims, TimeSpan lifetime)
    {
        var now = clock.GetUtcNow().ToUnixTimeSeconds();
        claims.Iss = Calls.ApiKey;
        claims.Nbf = now - 10;
        claims.Exp = now + (long)lifetime.TotalSeconds;
        var header = Base64Url(JsonSerializer.SerializeToUtf8Bytes(new { alg = "HS256", typ = "JWT" }));
        var payload = Base64Url(JsonSerializer.SerializeToUtf8Bytes(claims, Json));
        var signature = Base64Url(HMACSHA256.HashData(Encoding.UTF8.GetBytes(Calls.ApiSecret!), Encoding.ASCII.GetBytes($"{header}.{payload}")));
        return $"{header}.{payload}.{signature}";
    }

    private static string Base64Url(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingDefault };

    private sealed class Claims
    {
        [JsonPropertyName("iss")] public string? Iss { get; set; }

        [JsonPropertyName("sub")] public string? Sub { get; set; }

        [JsonPropertyName("name")] public string? Name { get; set; }

        [JsonPropertyName("nbf")] public long Nbf { get; set; }

        [JsonPropertyName("exp")] public long Exp { get; set; }

        [JsonPropertyName("video")] public Grant? Video { get; set; }
    }

    private sealed class Grant
    {
        public string? Room { get; set; }

        public bool RoomJoin { get; set; }

        public bool RoomAdmin { get; set; }

        public bool CanPublish { get; set; }

        public bool CanSubscribe { get; set; }

        public bool CanPublishData { get; set; }
    }

    private sealed record ParticipantList(IReadOnlyList<ParticipantInfo>? Participants);

    private sealed record ParticipantInfo(string? Identity);
}
