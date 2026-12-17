using Coworkee.Cli.Commands;
using Coworkee.Cli.Spec.Assistant;

namespace Coworkee.Cli.Tests;

/// <summary>
/// The bare command and <c>coworkee assistant</c> as a terminal shows them, with ANSI colors: with CLI_SCREENSHOTS=folder the transcripts are written there
/// (the website renders them to images), without it the same text is only checked.
/// </summary>
public sealed class TerminalTranscriptTests
{
    private static readonly string? Folder = Environment.GetEnvironmentVariable("CLI_SCREENSHOTS");

    [Theory]
    [InlineData("cli-menu-wide", 100)]
    [InlineData("cli-menu-narrow", 50)]
    public void The_bare_command_shows_the_logo_and_the_menu(string name, int width)
    {
        var text = new StringWriter();
        text.WriteLine("~/Shop $ coworkee");
        text.Write(Logo.Render(width, color: true, CliApp.Version));
        Menu.Ask(new StringReader("\n"), text, [new InstalledTool(AssistantTool.Claude, "claude")]);
        text.WriteLine();

        text.ToString().ShouldContain("Assistant with Claude Code");
        text.ToString().ShouldContain("Choose a number");
        Save(name, text.ToString());
    }

    [Fact]
    public void The_assistant_without_a_tool_says_where_to_get_one()
    {
        var text = new StringWriter();
        text.WriteLine("~/Shop $ coworkee assistant");
        AssistantCommand.Choose(null, [], null, text).ShouldBeNull();

        text.ToString().ShouldContain("No AI coding tool is installed");
        text.ToString().ShouldContain("claude");
        Save("cli-assistant-none", text.ToString());
    }

    private static void Save(string name, string text)
    {
        if (Folder is not null)
        {
            Directory.CreateDirectory(Folder);
            File.WriteAllText(Path.Combine(Folder, name + ".ansi"), text);
        }
    }
}
