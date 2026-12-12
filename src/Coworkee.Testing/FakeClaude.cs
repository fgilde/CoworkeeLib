using System.Collections.Concurrent;
using System.Net;
using System.Text;
using System.Text.Json.Nodes;

namespace Coworkee.Testing;

/// <summary>
/// Stands in for the Claude API in tests: answers with queued messages (<see cref="Text"/>, <see cref="ToolUse"/>, <see cref="Refuse"/>), streamed
/// or not as the request asks, and keeps the request bodies (<see cref="Requests"/>). Hand it to the HTTP client of the Anthropic provider, e.g.
/// <c>services.AddHttpClient("anthropic").ConfigurePrimaryHttpMessageHandler(() => claude)</c>. No key, no network.
/// </summary>
public sealed class FakeClaude(string model = "claude-opus-5-5") : HttpMessageHandler
{
    private readonly ConcurrentQueue<string> _responses = new();

    public ConcurrentQueue<JsonObject> Requests { get; } = new();

    /// <summary>Address and headers of every request, model lists included.</summary>
    public ConcurrentQueue<(Uri Uri, Dictionary<string, string> Headers)> Calls { get; } = new();

    /// <summary>The answer to GET requests (model lists).</summary>
    public string Models { get; set; } = EmptyModels;

    private const string EmptyModels = "{\"data\":[]}";

    public void Reset()
    {
        _responses.Clear();
        Requests.Clear();
        Calls.Clear();
        Models = EmptyModels;
    }

    /// <summary>The <c>tool_result</c> blocks the request sent back (the answers of the tools the model called before).</summary>
    public static IReadOnlyList<JsonObject> ToolResults(JsonObject request) =>
    [
        .. request["messages"]!.AsArray().Select(m => m!["content"]).OfType<JsonArray>().SelectMany(c => c)
            .OfType<JsonObject>().Where(b => b["type"]?.GetValue<string>() == "tool_result"),
    ];

    public void Text(string text) => Enqueue("end_turn", new JsonObject { ["type"] = "text", ["text"] = text });

    /// <summary>The next request is refused as the API refuses what the model cannot take (400 invalid_request_error).</summary>
    public void Refuse(string message) => _responses.Enqueue(RefusedPrefix + message);

    private const string RefusedPrefix = "!refused:";

    public void ToolUse(params (string Name, JsonObject Input)[] uses) => ToolUseStopping("tool_use", uses);

    public void ToolUseStopping(string stopReason, params (string Name, JsonObject Input)[] uses) =>
        Enqueue(stopReason, [.. uses.Select((u, i) => new JsonObject
        {
            ["type"] = "tool_use",
            ["id"] = $"toolu_{Guid.NewGuid():N}",
            ["name"] = u.Name,
            ["input"] = u.Input,
            ["caller"] = new JsonObject { ["type"] = "direct" },
        })]);

    private void Enqueue(string stopReason, params JsonNode[] content) =>
        _responses.Enqueue(new JsonObject
        {
            ["id"] = $"msg_{Guid.NewGuid():N}",
            ["type"] = "message",
            ["role"] = "assistant",
            ["model"] = model,
            ["content"] = new JsonArray(content),
            ["stop_reason"] = stopReason,
            ["stop_sequence"] = null,
            ["usage"] = new JsonObject { ["input_tokens"] = 1, ["output_tokens"] = 1 },
        }.ToJsonString());

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Calls.Enqueue((request.RequestUri!, request.Headers.ToDictionary(h => h.Key, h => string.Join(",", h.Value), StringComparer.OrdinalIgnoreCase)));
        if (request.Method == HttpMethod.Get)
        {
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(Models, Encoding.UTF8, "application/json") };
        }

        var sent = JsonNode.Parse(await request.Content!.ReadAsStringAsync(cancellationToken))!.AsObject();
        Requests.Enqueue(sent);
        if (_responses.TryDequeue(out var refused) && refused.StartsWith(RefusedPrefix, StringComparison.Ordinal))
        {
            var error = new JsonObject { ["type"] = "error", ["error"] = new JsonObject { ["type"] = "invalid_request_error", ["message"] = refused[RefusedPrefix.Length..] } };
            return new HttpResponseMessage(HttpStatusCode.BadRequest) { Content = new StringContent(error.ToJsonString(), Encoding.UTF8, "application/json") };
        }

        var body = refused;
        if (body is null)
        {
            return new HttpResponseMessage(HttpStatusCode.InternalServerError) { Content = new StringContent("""{"type":"error","error":{"type":"api_error","message":"no answer queued"}}""") };
        }

        return sent["stream"]?.GetValue<bool>() == true
            ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(ServerSentEvents(JsonNode.Parse(body)!.AsObject()), Encoding.UTF8, "text/event-stream") }
            : new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
    }

    // the message as the streaming Messages API sends it: text in two deltas, tool input as JSON deltas
    private static string ServerSentEvents(JsonObject message)
    {
        var events = new StringBuilder();
        void Event(string type, JsonObject data)
        {
            data["type"] = type;
            events.Append("event: ").Append(type).Append("\ndata: ").Append(data.ToJsonString()).Append("\n\n");
        }

        var content = message["content"]!.AsArray().Select(c => c!.DeepClone().AsObject()).ToList();
        var start = message.DeepClone().AsObject();
        start["content"] = new JsonArray();
        start["stop_reason"] = null;
        Event("message_start", new JsonObject { ["message"] = start });
        for (var index = 0; index < content.Count; index++)
        {
            var block = content[index];
            if (block["type"]!.GetValue<string>() == "text")
            {
                var text = block["text"]!.GetValue<string>();
                Event("content_block_start", new JsonObject { ["index"] = index, ["content_block"] = new JsonObject { ["type"] = "text", ["text"] = "" } });
                foreach (var part in new[] { text[..(text.Length / 2)], text[(text.Length / 2)..] })
                {
                    Event("content_block_delta", new JsonObject { ["index"] = index, ["delta"] = new JsonObject { ["type"] = "text_delta", ["text"] = part } });
                }
            }
            else
            {
                var input = block["input"]!.ToJsonString();
                block["input"] = new JsonObject();
                Event("content_block_start", new JsonObject { ["index"] = index, ["content_block"] = block });
                Event("content_block_delta", new JsonObject { ["index"] = index, ["delta"] = new JsonObject { ["type"] = "input_json_delta", ["partial_json"] = input } });
            }

            Event("content_block_stop", new JsonObject { ["index"] = index });
        }

        Event("message_delta", new JsonObject
        {
            ["delta"] = new JsonObject { ["stop_reason"] = message["stop_reason"]!.DeepClone(), ["stop_sequence"] = null },
            ["usage"] = new JsonObject { ["output_tokens"] = 1 },
        });
        Event("message_stop", []);
        return events.ToString();
    }
}
