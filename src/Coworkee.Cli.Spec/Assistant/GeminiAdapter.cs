using System.Text.Json;
using System.Text.Json.Nodes;
using static Coworkee.Cli.Spec.Assistant.ClaudeAdapter;

namespace Coworkee.Cli.Spec.Assistant;

/// <summary>
/// Gemini CLI (https://geminicli.com/docs/cli/headless/, /docs/cli/cli-reference/, /docs/reference/configuration/): headless with the prompt on
/// standard input and <c>--output-format stream-json</c>, <c>--resume &lt;session id&gt;</c> for the next turn. The CLI takes MCP servers only from
/// settings files, so this run points <c>GEMINI_CLI_SYSTEM_SETTINGS_PATH</c> at a copy of the machine's system settings plus the Coworkee server
/// (nothing in the user's files changes, the administrator's settings stay); <c>--allowed-mcp-server-names</c> keeps it the only server.
/// Approval mode <c>default</c> (headless: only reading and the trusted Coworkee tools), with changes <c>auto_edit</c>; never <c>yolo</c>.
/// Gemini CLI has no flag for instructions: they lead the first prompt.
/// </summary>
public sealed class GeminiAdapter : IAssistantAdapter
{
    public const string SettingsVariable = "GEMINI_CLI_SYSTEM_SETTINGS_PATH";

    /// <summary>The system settings file of this machine (tests use another).</summary>
    public string SystemSettings { get; init; } = Environment.GetEnvironmentVariable(SettingsVariable) is { Length: > 0 } path ? path
        : OperatingSystem.IsWindows() ? @"C:\ProgramData\gemini-cli\settings.json"
        : OperatingSystem.IsMacOS() ? "/Library/Application Support/GeminiCli/settings.json"
        : "/etc/gemini-cli/settings.json";

    public AssistantLaunch Headless(AssistantRequest request, string temp)
    {
        string[] args =
        [
            "--output-format", "stream-json", "--allowed-mcp-server-names", AssistantInstructions.Server,
            "--approval-mode", request.AllowChanges ? "auto_edit" : "default",
            .. request.SessionId is { } session ? new[] { "--resume", session } : [],
        ];
        var prompt = request.SessionId is null ? request.Instructions + "\n\n" + request.Prompt : request.Prompt;
        return WithSettings(new AssistantLaunch(args, prompt), request.McpServer, temp);
    }

    public AssistantLaunch Interactive(IReadOnlyList<string> mcpServer, string temp) => WithSettings(new AssistantLaunch([]), mcpServer, temp);

    private AssistantLaunch WithSettings(AssistantLaunch launch, IReadOnlyList<string> server, string temp)
    {
        var file = Path.Combine(temp, "settings.json");
        return launch with
        {
            Files = new Dictionary<string, string> { [file] = Settings(server, File.Exists(SystemSettings) ? File.ReadAllText(SystemSettings) : null) },
            Environment = new Dictionary<string, string> { [SettingsVariable] = file },
        };
    }

    /// <summary>The system settings (JSON with comments) with the Coworkee server added; its tools are trusted (no confirmation).</summary>
    public static string Settings(IReadOnlyList<string> server, string? systemSettings)
    {
        var settings = systemSettings is null ? new JsonObject()
            : JsonNode.Parse(systemSettings, documentOptions: new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true }) as JsonObject
              ?? new JsonObject();
        if (settings["mcpServers"] is not JsonObject servers)
        {
            settings["mcpServers"] = servers = [];
        }

        servers[AssistantInstructions.Server] = new JsonObject
        {
            ["command"] = server[0],
            ["args"] = new JsonArray([.. server.Skip(1).Select(a => (JsonNode)a)]),
            ["trust"] = true,
            // create_app and add_migration take minutes
            ["timeout"] = 900_000,
        };
        return settings.ToJsonString();
    }

    public IEnumerable<AssistantEvent> Parse(string line)
    {
        if (Json(line) is not { } message)
        {
            yield break;
        }

        switch (Text(message["type"]))
        {
            case "init" when Text(message["session_id"]) is { } session:
                yield return new AssistantEvent(AssistantEventKind.Session, session);
                break;
            case "message" when Text(message["role"]) == "assistant" && Text(message["content"]) is { } text:
                yield return new AssistantEvent(AssistantEventKind.Text, text);
                break;
            case "tool_use":
                yield return new AssistantEvent(AssistantEventKind.Action, AssistantInstructions.ToolName(Text(message["tool_name"]) ?? Text(message["name"]) ?? "?"),
                    AssistantInstructions.Detail(message["parameters"] ?? message["args"]));
                break;
            case "error" when Text(message["severity"]) != "warning" && Text(message["message"]) is { } error:
                yield return new AssistantEvent(AssistantEventKind.Error, error);
                break;
            case "result" when Text(message["status"]) == "error":
                yield return new AssistantEvent(AssistantEventKind.Error, Text(message["error"]?["message"]) ?? "The turn failed.");
                break;
        }
    }
}
