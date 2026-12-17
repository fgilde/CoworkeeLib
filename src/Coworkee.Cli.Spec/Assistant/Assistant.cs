namespace Coworkee.Cli.Spec.Assistant;

/// <summary>
/// One turn of the assistant: <paramref name="Prompt"/> goes to the tool, which runs in <paramref name="WorkingDirectory"/> with
/// <paramref name="McpServer"/> (the command of <c>coworkee mcp</c>) as its only MCP server. Without <paramref name="AllowChanges"/> the tool may
/// only read files and call the reading Coworkee tools (the server runs with <c>--read-only</c>); <paramref name="SessionId"/> continues an earlier conversation; <paramref name="Context"/> is added to the instructions.
/// </summary>
public sealed record AssistantRequest(
    string Prompt, string WorkingDirectory, IReadOnlyList<string> McpServer, bool AllowChanges = false, string? SessionId = null, string? Context = null)
{
    public string Instructions => AssistantInstructions.Text(Context);

    /// <summary>The MCP server as the tool starts it: without changes <c>coworkee mcp --read-only</c>, which offers no tool that writes.</summary>
    public IReadOnlyList<string> Server => AllowChanges ? McpServer : [.. McpServer, AssistantInstructions.ReadOnlyFlag];
}

/// <summary>
/// How a tool is started: its arguments, what goes to its standard input, files written before the start (and deleted after it; full path, content)
/// and environment variables. No secret ever goes in here.
/// </summary>
public sealed record AssistantLaunch(IReadOnlyList<string> Arguments, string? Input = null)
{
    public IReadOnlyDictionary<string, string> Files { get; init; } = new Dictionary<string, string>();

    public IReadOnlyDictionary<string, string> Environment { get; init; } = new Dictionary<string, string>();
}

public enum AssistantEventKind
{
    /// <summary>Answer text, streamed in pieces.</summary>
    Text,

    /// <summary>A tool call of the assistant (a Coworkee MCP tool, a file read, a command): name and a short detail.</summary>
    Action,

    /// <summary>The id of the conversation, for the next turn.</summary>
    Session,

    Error,
}

public sealed record AssistantEvent(AssistantEventKind Kind, string Text, string? Detail = null);

/// <summary>What differs between the tools: their arguments and their streamed output.</summary>
public interface IAssistantAdapter
{
    /// <summary>A headless turn with streamed output; <paramref name="temp"/> is an empty folder for configuration files.</summary>
    AssistantLaunch Headless(AssistantRequest request, string temp);

    /// <summary>The tool's own interactive terminal UI with the Coworkee MCP server and the instructions.</summary>
    AssistantLaunch Interactive(IReadOnlyList<string> mcpServer, string temp);

    /// <summary>The events of one line of the tool's output; nothing for lines it does not know.</summary>
    IEnumerable<AssistantEvent> Parse(string line);
}

/// <summary>Runs one turn of a tool (<see cref="AssistantRunner.RunAsync"/> or a fake in tests); the result is the exit code.</summary>
public delegate Task<int> AssistantRun(InstalledTool tool, AssistantRequest request, Action<AssistantEvent> onEvent, CancellationToken cancellationToken);

public static class AssistantInstructions
{
    /// <summary>The name the tools know the Coworkee MCP server by.</summary>
    public const string Server = "coworkee";

    /// <summary>The option of <c>coworkee mcp</c> that offers only the tools that write nothing.</summary>
    public const string ReadOnlyFlag = "--read-only";

    // no quotes, percent signs or other characters a shell or TOML would read: the text goes into arguments
    public const string Base =
        "You work on a Coworkee app: a .NET 10 application built on the Coworkee library (Aspire, Blazor WebAssembly, EF Core, feature modules with entities). "
        + "The coworkee MCP server is connected. Prefer its tools for changes (add_module, add_entity, add_property, add_option, add_migration and the others) "
        + "over editing generated files by hand, and use its search_docs tool for questions about the library. Read the AGENTS.md of the app when there is one. "
        + "Answer briefly, in the language of the user.";

    /// <summary>Context of Studio while a new app is designed: the spec is a file of the working folder, changes come back as a json block.</summary>
    public const string Design =
        "No app exists yet: the user designs one in Coworkee Studio. The current app spec is spec.json in the working folder. "
        + "Use list_options, get_spec_schema and validate_spec. To change the design, end the answer with the complete changed spec as one json code block; "
        + "Studio loads it. Do not call create_app.";

    public static string Text(string? context) => context is { Length: > 0 } ? Base + " " + context : Base;

    /// <summary>The short name of a tool call: <c>mcp__coworkee__list_options</c> and <c>mcp_coworkee_list_options</c> become <c>list_options</c>.</summary>
    public static string ToolName(string name)
    {
        foreach (var prefix in (string[])[$"mcp__{Server}__", $"mcp_{Server}_", $"{Server}__", $"{Server}."])
        {
            if (name.StartsWith(prefix, StringComparison.Ordinal))
            {
                return name[prefix.Length..];
            }
        }

        return name;
    }

    /// <summary>A short detail of a tool call's input: the first text value (path, command, query), cut at 80 characters.</summary>
    public static string? Detail(System.Text.Json.Nodes.JsonNode? input)
    {
        var value = input switch
        {
            System.Text.Json.Nodes.JsonObject obj => obj.Select(p => p.Value).OfType<System.Text.Json.Nodes.JsonValue>()
                .Select(v => v.TryGetValue<string>(out var s) ? s : null).FirstOrDefault(s => !string.IsNullOrWhiteSpace(s)),
            System.Text.Json.Nodes.JsonValue v when v.TryGetValue<string>(out var s) => s,
            System.Text.Json.Nodes.JsonArray array => string.Join(' ', array.Select(a => a?.ToString())),
            _ => null,
        };
        if (value is null)
        {
            return null;
        }

        value = value.ReplaceLineEndings(" ").Trim();
        return value.Length > 80 ? value[..79] + "…" : value;
    }
}
