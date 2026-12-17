using System.Text.Json;
using System.Text.Json.Nodes;

namespace Coworkee.Cli.Spec.Assistant;

/// <summary>
/// Claude Code (https://code.claude.com/docs/en/headless): <c>claude -p</c> with <c>--output-format stream-json --verbose --include-partial-messages</c>,
/// the prompt on standard input, the MCP server from a file (<c>--mcp-config</c>, only it with <c>--strict-mcp-config</c>), the instructions with
/// <c>--append-system-prompt</c> and the allowed tools with <c>--allowedTools</c>: the Coworkee tools and reading; with changes also editing and
/// <c>dotnet</c>/<c>coworkee</c> commands. Never <c>--dangerously-skip-permissions</c> or <c>bypassPermissions</c>.
/// </summary>
public sealed class ClaudeAdapter : IAssistantAdapter
{
    public static IReadOnlyList<string> ReadTools { get; } = [$"mcp__{AssistantInstructions.Server}", "Read", "Glob", "Grep"];

    public static IReadOnlyList<string> ChangeTools { get; } = ["Edit", "Write", "Bash(dotnet *)", "Bash(coworkee *)"];

    public AssistantLaunch Headless(AssistantRequest request, string temp)
    {
        var config = Path.Combine(temp, "mcp.json");
        string[] args =
        [
            "-p", "--output-format", "stream-json", "--verbose", "--include-partial-messages",
            "--mcp-config", config, "--strict-mcp-config",
            "--append-system-prompt", request.Instructions,
            "--allowedTools", string.Join(',', request.AllowChanges ? [.. ReadTools, .. ChangeTools] : ReadTools),
            // anything else is denied, nobody can answer a question in a headless run
            "--permission-mode", request.AllowChanges ? "acceptEdits" : "dontAsk",
            .. request.SessionId is { } session ? new[] { "--resume", session } : [],
        ];
        return new AssistantLaunch(args, request.Prompt) { Files = new Dictionary<string, string> { [config] = Config(request.McpServer) } };
    }

    public AssistantLaunch Interactive(IReadOnlyList<string> mcpServer, string temp)
    {
        var config = Path.Combine(temp, "mcp.json");
        return new AssistantLaunch(["--mcp-config", config, "--append-system-prompt", AssistantInstructions.Base])
        {
            Files = new Dictionary<string, string> { [config] = Config(mcpServer) },
        };
    }

    public static string Config(IReadOnlyList<string> server) => new JsonObject
    {
        ["mcpServers"] = new JsonObject
        {
            [AssistantInstructions.Server] = new JsonObject
            {
                ["type"] = "stdio",
                ["command"] = server[0],
                ["args"] = new JsonArray([.. server.Skip(1).Select(a => (JsonNode)a)]),
            },
        },
    }.ToJsonString();

    public IEnumerable<AssistantEvent> Parse(string line)
    {
        if (Json(line) is not { } message)
        {
            yield break;
        }

        var delta = (message["event"] as JsonObject)?["delta"] as JsonObject;
        var content = (message["message"] as JsonObject)?["content"] as JsonArray;
        switch (Text(message["type"]))
        {
            case "system" when Text(message["subtype"]) == "init" && Text(message["session_id"]) is { } session:
                yield return new AssistantEvent(AssistantEventKind.Session, session);
                break;
            case "stream_event" when Text(delta?["type"]) == "text_delta" && Text(delta!["text"]) is { } text:
                yield return new AssistantEvent(AssistantEventKind.Text, text);
                break;
            // a subagent's calls carry the id of the call that started it: only the main conversation's are listed
            case "assistant" when content is not null && message["parent_tool_use_id"] is null:
                // ToolSearch only loads the definitions of deferred tools (the MCP tools among them): no action of its own
                foreach (var block in content.OfType<JsonObject>().Where(b => Text(b["type"]) == "tool_use" && Text(b["name"]) != "ToolSearch"))
                {
                    yield return new AssistantEvent(AssistantEventKind.Action, AssistantInstructions.ToolName(Text(block["name"]) ?? "?"), AssistantInstructions.Detail(block["input"]));
                }

                break;
            case "result":
                foreach (var denied in (message["permission_denials"] as JsonArray ?? []).OfType<JsonObject>())
                {
                    yield return new AssistantEvent(AssistantEventKind.Error, "Not allowed: " + AssistantInstructions.ToolName(Text(denied["tool_name"]) ?? "?"), AssistantInstructions.Detail(denied["tool_input"]));
                }

                if (message["is_error"]?.GetValueKind() == JsonValueKind.True)
                {
                    yield return new AssistantEvent(AssistantEventKind.Error, Text(message["result"]) is { Length: > 0 } result ? result : Text(message["subtype"]) ?? "error");
                }

                break;
        }
    }

    internal static JsonObject? Json(string line)
    {
        if (!line.StartsWith('{'))
        {
            return null;
        }

        try
        {
            return JsonNode.Parse(line) as JsonObject;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    internal static string? Text(JsonNode? node) => node is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;
}
