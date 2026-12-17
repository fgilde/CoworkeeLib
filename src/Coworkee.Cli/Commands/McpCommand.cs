using System.CommandLine;
using System.Reflection;
using Coworkee.Cli.Mcp;
using Microsoft.Extensions.Hosting;
using ModelContextProtocol.Server;

namespace Coworkee.Cli.Commands;

internal static class McpCommand
{
    public const string Description = "Run an MCP server over stdio, so AI agents can create and extend Coworkee apps (coworkee mcp --help shows how to register it).";

    /// <summary>The tools as the server lists them, from their attributes.</summary>
    public static IReadOnlyList<string> Tools { get; } = typeof(CoworkeeMcpTools).GetMethods()
        .Select(m => m.GetCustomAttribute<McpServerToolAttribute>()?.Name).OfType<string>().ToList();

    /// <summary>The tools that write nothing: all that <c>coworkee mcp --read-only</c> offers.</summary>
    public static IReadOnlyList<string> ReadOnlyTools { get; } = typeof(CoworkeeMcpTools).GetMethods()
        .Select(m => m.GetCustomAttribute<McpServerToolAttribute>()).Where(a => a is { ReadOnly: true }).Select(a => a!.Name).OfType<string>().ToList();

    public const string ReadOnlyFlag = Spec.Assistant.AssistantInstructions.ReadOnlyFlag;

    private static readonly Option<bool> ReadOnly = new(ReadOnlyFlag)
    {
        Description = "Offer only the tools that change nothing (for a client that may not change the app).",
    };

    public static string Help => $"Tools: {string.Join(", ", Tools)}.{Environment.NewLine}With {ReadOnlyFlag} only: {string.Join(", ", ReadOnlyTools)}."
        + $"{Environment.NewLine}{Environment.NewLine}" + Registration;

    private const string Registration = """
        Claude Code:
          claude mcp add coworkee -- coworkee mcp

        Claude Desktop (claude_desktop_config.json) and other clients with mcpServers:
          { "mcpServers": { "coworkee": { "command": "coworkee", "args": ["mcp"] } } }

        VS Code (.vscode/mcp.json):
          { "servers": { "coworkee": { "type": "stdio", "command": "coworkee", "args": ["mcp"] } } }

        Docs: https://framework.coworkee.de/getting-started/mcp/
        """;

    public static Command Create() => new Command("mcp", Description) { ReadOnly }.Handle(async (result, cancellationToken) =>
    {
        await McpServerHost.Build(McpServerHost.RunSelfAsync, readOnly: result.GetValue(ReadOnly)).RunAsync(cancellationToken);
        return 0;
    });
}
