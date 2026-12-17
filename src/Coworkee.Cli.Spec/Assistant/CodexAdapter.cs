using System.Text.Json.Nodes;
using static Coworkee.Cli.Spec.Assistant.ClaudeAdapter;

namespace Coworkee.Cli.Spec.Assistant;

/// <summary>
/// OpenAI Codex CLI (https://developers.openai.com/codex/noninteractive, /codex/config-reference, /codex/mcp): <c>codex exec --json</c> with the prompt
/// on standard input (<c>-</c>), the sandbox <c>read-only</c> (with changes <c>workspace-write</c>), the MCP server and the instructions as
/// <c>-c</c> overrides (TOML literal strings) for this run only, <c>codex exec resume &lt;id&gt;</c> for the next turn.
/// Never <c>danger-full-access</c> or <c>--dangerously-bypass-approvals-and-sandbox</c>.
/// </summary>
public sealed class CodexAdapter : IAssistantAdapter
{
    public AssistantLaunch Headless(AssistantRequest request, string temp)
    {
        string[] args =
        [
            "exec", "--json", "--skip-git-repo-check", "--sandbox", request.AllowChanges ? "workspace-write" : "read-only",
            .. Overrides(request.Server, request.Instructions),
            .. request.SessionId is { } session ? new[] { "resume", session } : [],
            "-",
        ];
        return new AssistantLaunch(args, request.Prompt);
    }

    public AssistantLaunch Interactive(IReadOnlyList<string> mcpServer, string temp) => new([.. Overrides(mcpServer, AssistantInstructions.Base)]);

    /// <summary>The Coworkee MCP server (its tools approved: they only run the coworkee CLI) and the instructions, for this run only.</summary>
    public static IEnumerable<string> Overrides(IReadOnlyList<string> server, string instructions)
    {
        var key = "mcp_servers." + AssistantInstructions.Server;
        return
        [
            "-c", $"{key}.command={Literal(server[0])}",
            "-c", $"{key}.args=[{string.Join(", ", server.Skip(1).Select(Literal))}]",
            "-c", $"{key}.default_tools_approval_mode={Literal("approve")}",
            // create_app and add_migration take minutes
            "-c", $"{key}.tool_timeout_sec=900",
            "-c", $"developer_instructions={Literal(instructions)}",
        ];
    }

    /// <summary>
    /// A TOML literal string: no escapes, so Windows paths stay as they are and no quote is needed (an npm install runs through cmd.exe, which
    /// refuses quotes, see <see cref="AssistantRunner.CmdQuote"/>). A text with an apostrophe or a line break (<c>C:\Users\O'Neil</c>) becomes a
    /// multi-line literal string (<c>'''…'''</c>), which takes up to two apostrophes in a row; three, or a line break at the start, can not be passed.
    /// </summary>
    public static string Literal(string value) =>
        value.Contains("'''", StringComparison.Ordinal) || value.StartsWith('\n') || value.StartsWith('\r')
            ? throw new ArgumentException($"{value} can not be passed to codex.", nameof(value))
            : value.Contains('\'', StringComparison.Ordinal) || value.Contains('\n', StringComparison.Ordinal) ? $"'''{value}'''" : $"'{value}'";

    public IEnumerable<AssistantEvent> Parse(string line)
    {
        if (Json(line) is not { } message)
        {
            yield break;
        }

        var item = message["item"] as JsonObject;
        switch (Text(message["type"]))
        {
            case "thread.started" when Text(message["thread_id"]) is { } thread:
                yield return new AssistantEvent(AssistantEventKind.Session, thread);
                break;
            case "item.started" when Text(item?["type"]) == "mcp_tool_call":
                yield return new AssistantEvent(AssistantEventKind.Action, AssistantInstructions.ToolName(Text(item!["tool"]) ?? "?"), AssistantInstructions.Detail(item["arguments"]));
                break;
            case "item.started" when Text(item?["type"]) == "command_execution":
                yield return new AssistantEvent(AssistantEventKind.Action, "command", AssistantInstructions.Detail(item!["command"]));
                break;
            case "item.started" when Text(item?["type"]) == "web_search":
                yield return new AssistantEvent(AssistantEventKind.Action, "web_search", AssistantInstructions.Detail(item!["query"]));
                break;
            case "item.completed" when Text(item?["type"]) == "file_change":
                foreach (var change in (item!["changes"] as JsonArray ?? []).OfType<JsonObject>())
                {
                    yield return new AssistantEvent(AssistantEventKind.Action, Text(change["kind"]) ?? "change", Text(change["path"]));
                }

                break;
            case "item.completed" when Text(item?["type"]) == "agent_message" && Text(item!["text"]) is { } text:
                yield return new AssistantEvent(AssistantEventKind.Text, text + "\n\n");
                break;
            case "turn.failed":
                yield return new AssistantEvent(AssistantEventKind.Error, Text(message["error"]?["message"]) ?? "The turn failed.");
                break;
            case "error" when Text(message["message"]) is { } error:
                yield return new AssistantEvent(AssistantEventKind.Error, error);
                break;
        }
    }
}
