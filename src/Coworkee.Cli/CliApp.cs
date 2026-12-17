using System.CommandLine;
using System.CommandLine.Help;
using System.CommandLine.Invocation;
using System.Reflection;
using Coworkee.Cli.Commands;
using Coworkee.Cli.Spec.Assistant;

namespace Coworkee.Cli;

internal static class CliApp
{
    public static string Version { get; } =
        typeof(CliApp).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion.Split('+')[0];

    public const string Description = """
        Create, run and maintain Coworkee applications.

        Start with coworkee options (every switch of coworkee new) or coworkee spec example (an app as JSON for coworkee new --spec).
        coworkee ui opens Coworkee Studio, a desktop wizard for the same. coworkee mcp is an MCP server for AI agents:
          claude mcp add coworkee -- coworkee mcp
        coworkee assistant starts an installed AI coding tool (Claude Code, Codex, Gemini CLI) with that server attached.
        """;

    /// <summary>
    /// The CLI: bare <c>coworkee</c> at a terminal shows the logo and a menu; without a person at the terminal (redirected, CI) it stays the help as always.
    /// </summary>
    public static async Task<int> RunAsync(string[] args)
    {
        if (args.Length == 0 && Terminal.IsInteractive)
        {
            Terminal.WriteLogo();
            if (Menu.Ask(Console.In, Console.Out, AssistantTool.Detect()) is not { } chosen)
            {
                return 0;
            }

            args = chosen;
        }

        var parse = Build().Parse(args);
        // coworkee assistant hands the terminal and Ctrl+C to the tool: no termination timeout that ends this process under it
        return await parse.InvokeAsync(parse.CommandResult.Command.Name == "assistant" ? new InvocationConfiguration { ProcessTerminationTimeout = null } : null);
    }

    public static RootCommand Build()
    {
        var root = new RootCommand(Description)
        {
            NewCommand.Create(),
            OptionsCommand.Create(),
            SpecCommand.Create(),
            SpecsCommand.Create(),
            RunCommand.Create(),
            MigrationsCommand.Create(),
            SeedCommand.Create(),
            DbCommand.Create(),
            AddCommand.CreateAdd(),
            AddCommand.CreateRemove(),
            ModuleCommand.Create(),
            EntityCommand.Create(),
            TextsCommand.Create(),
            UpdateCommand.Create(),
            SelfUpdateCommand.Create(),
            DeployCommand.Create(),
            DoctorCommand.Create(),
            UiCommand.Create(),
            McpCommand.Create(),
            IdeCommand.Create(),
            AssistantCommand.Create(),
        };
        var help = root.Options.OfType<HelpOption>().Single();
        help.Action = new ExtendedHelp((SynchronousCommandLineAction)help.Action!);
        root.Options.OfType<VersionOption>().Single().Action = new PlainVersion();
        return root;
    }

    /// <summary>--version prints the version without the commit (+sha) the build adds: the IDE shells compare it (their output is redirected: no logo).</summary>
    private sealed class PlainVersion : SynchronousCommandLineAction
    {
        public override int Invoke(ParseResult parseResult)
        {
            WriteLogo(parseResult);
            parseResult.InvocationConfiguration.Output.WriteLine(Version);
            return 0;
        }
    }

    /// <summary>The help of coworkee mcp ends with how to register the server.</summary>
    private sealed class ExtendedHelp(SynchronousCommandLineAction help) : SynchronousCommandLineAction
    {
        public override int Invoke(ParseResult parseResult)
        {
            if (parseResult.CommandResult.Command is RootCommand)
            {
                WriteLogo(parseResult);
            }

            var exit = help.Invoke(parseResult);
            if (parseResult.CommandResult.Command.Name == "mcp")
            {
                Console.WriteLine(McpCommand.Help);
            }

            return exit;
        }
    }

    private static void WriteLogo(ParseResult parseResult)
    {
        if (Logo.Shows(parseResult.InvocationConfiguration.Output, [.. parseResult.Tokens.Select(t => t.Value)]))
        {
            Terminal.WriteLogo();
        }
    }
}
