namespace Coworkee.VisualStudio.Core.Tests;

public sealed class CommandLineTests
{
    [Theory]
    [InlineData("plain", "plain")]
    [InlineData("Segoe UI", "\"Segoe UI\"")]
    [InlineData("", "\"\"")]
    [InlineData("say \"hi\"", "\"say \\\"hi\\\"\"")]
    public void Arguments_are_quoted_when_needed(string argument, string quoted) => CommandLine.Quote(argument).ShouldBe(quoted);

    [Fact]
    public void A_folder_with_spaces_and_a_trailing_backslash_reads_back_whole()
    {
        // C:\My Apps\ -> "C:\My Apps\\": the last backslash must not escape the closing quote
        var folder = @"C:\My Apps\";

        CommandLine.Quote(folder).ShouldBe(@"""C:\My Apps\\""");
        CommandLine.Quote(@"C:\a b\x").ShouldBe(@"""C:\a b\x""");
        CommandLine.Join(["ide", "--solution", folder]).ShouldBe(@"ide --solution ""C:\My Apps\\""");
    }
}
