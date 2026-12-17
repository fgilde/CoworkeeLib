using System.CommandLine;
using Coworkee.Cli.Spec.Assistant;

namespace Coworkee.Cli.Tests;

/// <summary>The logo only for a person at a terminal; whatever a program reads stays as it was.</summary>
public sealed class LogoTests
{
    [Fact]
    public void Wide_terminals_get_the_large_logo_narrow_ones_the_small_one()
    {
        var wide = Lines(Logo.Render(80, color: false, "1.2.3"));
        var narrow = Lines(Logo.Render(40, color: false, "1.2.3"));

        wide.Length.ShouldBe(10);
        narrow.Length.ShouldBe(5);
        wide.ShouldContain(l => l.Contains("CLI 1.2.3", StringComparison.Ordinal));
        narrow.ShouldContain(l => l.Contains("CLI 1.2.3", StringComparison.Ordinal));
        narrow.Max(l => l.Length).ShouldBeLessThan(Logo.NarrowWidth);
        wide.Max(l => l.Length).ShouldBeLessThanOrEqualTo(Logo.NarrowWidth + 10);
    }

    [Fact]
    public void Without_color_there_is_no_escape_sequence_with_color_the_icon_colors()
    {
        Logo.Render(80, color: false, "1.2.3").ShouldNotContain("\e");
        Logo.Render(80, color: true, "1.2.3").ShouldContain("\e[38;2;249;228;71m");
    }

    [Fact]
    public void The_logo_never_goes_to_a_writer_that_is_not_the_terminal_nor_with_mcp_or_json()
    {
        Logo.Shows(new StringWriter(), []).ShouldBeFalse();
        // test runs have their output redirected anyway; these must hold also at a terminal
        Logo.Shows(Console.Out, ["mcp"]).ShouldBeFalse();
        Logo.Shows(Console.Out, ["options", "--json"]).ShouldBeFalse();
    }

    [Theory]
    [InlineData]
    [InlineData("--help")]
    [InlineData("--version")]
    [InlineData("mcp", "--help")]
    [InlineData("options", "--json")]
    public void Redirected_output_has_no_logo(params string[] args)
    {
        var (_, output, _) = Invoke(args);

        output.ShouldNotContain("\e");
        output.ShouldNotContain("▀");
        output.ShouldNotContain("▄");
    }

    [Fact]
    public void Bare_coworkee_without_a_terminal_prints_the_help_and_fails_as_before()
    {
        var (exit, output, error) = Invoke([]);

        exit.ShouldBe(1);
        // "Required command was not provided." in the language of the machine
        error.Trim().Split(Environment.NewLine).Length.ShouldBe(1);
        output.ShouldBe(Invoke(["--help"]).Output);
        output.ShouldStartWith("Description:");
    }

    [Fact]
    public void Version_stays_one_plain_line()
    {
        Invoke(["--version"]).Output.ShouldBe(CliApp.Version + Environment.NewLine);
    }

    [Fact]
    public void The_menu_lists_the_assistant_first_and_runs_the_chosen_command()
    {
        var output = new StringWriter();

        Menu.Ask(new StringReader("1\n"), output, [new InstalledTool(AssistantTool.Claude, "claude")]).ShouldBe(["assistant"]);
        Menu.Ask(new StringReader("2\nShop\n"), new StringWriter(), []).ShouldBe(["new", "Shop"]);
        Menu.Ask(new StringReader("4\n"), new StringWriter(), []).ShouldBe(["ui"]);
        Menu.Ask(new StringReader("\n"), new StringWriter(), []).ShouldBeNull();

        Lines(output.ToString()).First(l => l.Length > 0).ShouldBe("  1  Assistant with Claude Code");
        Menu.Entries([]).Select(e => e.Text).ShouldBe(["Assistant (no AI coding tool installed yet)", "New app", "Run the app in this folder", "Coworkee Studio", "Help"]);
    }

    private static string[] Lines(string text) => text.TrimEnd('\r', '\n').Split(Environment.NewLine);

    private static (int Exit, string Output, string Error) Invoke(string[] args)
    {
        var output = new StringWriter();
        var error = new StringWriter();
        var exit = CliApp.Build().Parse(args).Invoke(new InvocationConfiguration { Output = output, Error = error });
        return (exit, output.ToString(), error.ToString());
    }
}
