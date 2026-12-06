using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace Coworkee.Chat.Tests;

/// <summary>LiveKit's RoomService as the call sweep asks it: the identities in each room are what a test puts into <see cref="Rooms"/>.</summary>
public sealed class FakeLiveKit : HttpMessageHandler
{
    public const string Url = "wss://calls.livekit.test";
    public const string ApiKey = "APItestkey";
    public const string ApiSecret = "a-secret-the-browser-must-never-see-0123456789";

    public static readonly ConcurrentDictionary<string, string[]> Rooms = new();

    /// <summary>The bearer tokens the server sent, newest last.</summary>
    public static readonly ConcurrentQueue<string> Tokens = new();

    /// <summary>Answers 503 while set: LiveKit out of reach.</summary>
    public static bool Down { get; set; }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        request.RequestUri!.ToString().ShouldBe("https://calls.livekit.test/twirp/livekit.RoomService/ListParticipants");
        Tokens.Enqueue(request.Headers.Authorization!.Parameter!);
        if (Down)
        {
            return new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);
        }

        var room = (await request.Content!.ReadFromJsonAsync<JsonElement>(cancellationToken)).GetProperty("room").GetString()!;
        return Rooms.TryGetValue(room, out var identities)
            ? new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(new { participants = identities.Select(i => new { identity = i }) }) }
            : new HttpResponseMessage(HttpStatusCode.NotFound) { Content = JsonContent.Create(new { code = "not_found", msg = "requested room does not exist" }) };
    }
}
