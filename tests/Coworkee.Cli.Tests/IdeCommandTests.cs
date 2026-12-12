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
    public void The_font_size_is_read_with_a_dot_in_every_culture()
    {
        var culture = System.Globalization.CultureInfo.CurrentCulture;
        try
        {
            System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo("de-DE");
            IdeCommand.Options(CliApp.Build().Parse(["ide", "--font-size", "9.8"])).Theme.FontSize.ShouldBe(9.8);
            CliApp.Build().Parse(["ide", "--font-size", "big"]).Errors.ShouldNotBeEmpty();
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentCulture = culture;
        }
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
