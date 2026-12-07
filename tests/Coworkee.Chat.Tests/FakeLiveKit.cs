using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace Coworkee.Chat.Tests;

/// <summary>
/// LiveKit's RoomService as the server calls it: the identities in each room are what a test puts into <see cref="Rooms"/>; removed participants and
/// deleted rooms leave them and are recorded.
/// </summary>
public sealed class FakeLiveKit : HttpMessageHandler
{
    public const string Url = "wss://calls.livekit.test";
    public const string ApiKey = "APItestkey";
    public const string ApiSecret = "a-secret-the-browser-must-never-see-0123456789";

    public static readonly ConcurrentDictionary<string, string[]> Rooms = new();

    /// <summary>The bearer tokens the server sent, newest last.</summary>
    public static readonly ConcurrentQueue<string> Tokens = new();

    /// <summary>RemoveParticipant calls as <c>room/identity</c>.</summary>
    public static readonly ConcurrentQueue<string> Removed = new();

    /// <summary>DeleteRoom calls.</summary>
    public static readonly ConcurrentQueue<string> Deleted = new();

    /// <summary>Answers 503 while set: LiveKit out of reach.</summary>
    public static bool Down { get; set; }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var uri = request.RequestUri!.ToString();
        uri.ShouldStartWith("https://calls.livekit.test/twirp/livekit.RoomService/");
        Tokens.Enqueue(request.Headers.Authorization!.Parameter!);
        if (Down)
        {
            return new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);
        }

        var body = await request.Content!.ReadFromJsonAsync<JsonElement>(cancellationToken);
        var room = body.GetProperty("room").GetString()!;
        var notFound = new HttpResponseMessage(HttpStatusCode.NotFound) { Content = JsonContent.Create(new { code = "not_found", msg = "not found" }) };
        switch (uri[(uri.LastIndexOf('/') + 1)..])
        {
            case "ListParticipants":
                return Rooms.TryGetValue(room, out var identities)
                    ? new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(new { participants = identities.Select(i => new { identity = i }) }) }
                    : notFound;
            case "RemoveParticipant":
                var identity = body.GetProperty("identity").GetString()!;
                Removed.Enqueue($"{room}/{identity}");
                if (!Rooms.TryGetValue(room, out var inRoom) || !inRoom.Contains(identity))
                {
                    return notFound;
                }

                Rooms[room] = [.. inRoom.Where(i => i != identity)];
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(new { }) };
            case "DeleteRoom":
                Deleted.Enqueue(room);
                return Rooms.TryRemove(room, out _) ? new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(new { }) } : notFound;
            default:
                throw new InvalidOperationException(uri);
        }
    }
}
