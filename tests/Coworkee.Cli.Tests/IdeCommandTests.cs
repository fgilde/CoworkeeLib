using Coworkee.Cli.Commands;
using Coworkee.Ide;

namespace Coworkee.Cli.Tests;

public sealed class IdeCommandTests
{
    [Fact]
    public void Ide_parses_its_options()
    {
        var result = CliApp.Build().Parse(["ide", "--solution", "C:/x", "--parent", "42", "--theme", "light", "--accent", "#112233", "--font", "Segoe UI", "--font-size", "12", "--lang", "de"]);

        result.Errors.ShouldBeEmpty();
        IdeCommand.Options(result).ShouldBe(new IdeOptions("C:/x", 42, new IdeTheme(false, "#112233", null, null, "Segoe UI", 12), "de"));
    }

    [Fact]
    public void Ide_defaults_to_dark_and_rejects_other_modes()
    {
        IdeCommand.Options(CliApp.Build().Parse(["ide"])).Theme.Dark.ShouldBeTrue();
        CliApp.Build().Parse(["ide", "--theme", "blue"]).Errors.ShouldNotBeEmpty();
    }

    [Fact]
    public async Task Ide_without_a_solution_folder_fails_without_a_url_line()
    {
        using var empty = new TempFolder();
        var protocol = new StringWriter();

        (await IdeCommand.RunAsync(new IdeOptions(empty.Path, null, new IdeTheme(true), "en"), new StringReader(""), protocol, TestContext.Current.CancellationToken)).ShouldBe(1);

        protocol.ToString().ShouldBeEmpty();
    }
}
