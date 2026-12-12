namespace Coworkee.VisualStudio.Core.Tests;

public sealed class CliCheckTests
{
    [Theory]
    [InlineData("0.1.57", "Ok")]
    [InlineData("0.1.56", "TooOld")]
    [InlineData("0.1.57-preview.1", "Ok")]
    [InlineData("1.0.0", "Ok")]
    [InlineData("0.1.56+04d191b2339dad09e36892349b5ad8f1b3219898", "TooOld")]
    [InlineData("0.2.0+abc", "Ok")]
    [InlineData("Welcome to .NET\r\n0.1.58\r\n", "Ok")]
    public void Versions_compare_with_the_minimum(string output, string state) =>
        CliCheck.Evaluate(true, 0, output).ToString().ShouldBe(state);

    [Fact]
    public void A_missing_tool_or_sdk_is_told_apart()
    {
        CliCheck.Evaluate(false, null, "").ShouldBe(CliState.NoSdk);
        CliCheck.Evaluate(true, null, "").ShouldBe(CliState.Missing);
        CliCheck.Evaluate(true, 1, "Could not execute because the specified command or file was not found.").ShouldBe(CliState.Missing);
        CliCheck.Evaluate(true, 0, "no version here").ShouldBe(CliState.Missing);
    }

    [Fact]
    public void The_last_version_line_counts()
    {
        CliCheck.ParseVersion("0.1.2\n0.3.4\nnot a version").ShouldBe(new Version(0, 3, 4));
        CliCheck.ParseVersion("").ShouldBeNull();
        CliCheck.ParseVersion("v0.1.57").ShouldBeNull();
    }

    [Fact]
    public void Install_and_update_use_the_dotnet_tool_commands()
    {
        CliCheck.DotnetArgs(CliState.Missing).ShouldBe(["tool", "install", "-g", "coworkee.cli"]);
        CliCheck.DotnetArgs(CliState.TooOld).ShouldBe(["tool", "update", "-g", "coworkee.cli"]);
        CliCheck.DotnetArgs(CliState.Ok).ShouldBeEmpty();
        CliCheck.DotnetArgs(CliState.NoSdk).ShouldBeEmpty();
    }
}
