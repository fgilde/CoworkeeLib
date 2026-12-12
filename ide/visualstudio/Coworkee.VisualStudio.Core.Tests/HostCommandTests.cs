namespace Coworkee.VisualStudio.Core.Tests;

public sealed class HostCommandTests
{
    [Fact]
    public void Resolve_prefers_the_environment_variable()
    {
        using var temp = new TempFolder();
        var own = temp.Write("own/coworkee.exe", "");
        temp.Write("path/coworkee.exe", "");

        HostCommand.Resolve(own, temp.Folder("path"), temp.Path, windows: true).ShouldBe(own);
        HostCommand.Resolve(Path.Combine(temp.Path, "missing.exe"), temp.Folder("path"), temp.Path, windows: true).ShouldBe(Path.Combine(temp.Path, "path", "coworkee.exe"));
    }

    [Fact]
    public void Resolve_finds_the_tool_in_the_dotnet_tools_folder_without_path()
    {
        using var temp = new TempFolder();
        var tool = temp.Write(".dotnet/tools/coworkee.exe", "");

        HostCommand.Resolve(null, null, temp.Path, windows: true).ShouldBe(tool);
    }

    [Fact]
    public void Resolve_falls_back_to_the_bare_command()
    {
        using var temp = new TempFolder();

        HostCommand.Resolve(null, "C:\\nowhere;\"bad|path\"", temp.Path, windows: true).ShouldBe("coworkee");
    }

    [Fact]
    public void Args_pass_solution_parent_theme_and_language()
    {
        var theme = new ThemeInfo { Dark = true, Accent = "#0078d4", Background = "#1e1e1e", Foreground = "#f1f1f1", Font = "Segoe UI", FontSize = 12 };

        HostCommand.Args("C:/apps/Shop", 42, theme, "de").ShouldBe(
        [
            "ide", "--solution", "C:/apps/Shop", "--parent", "42", "--theme", "dark", "--accent", "#0078d4", "--background", "#1e1e1e",
            "--foreground", "#f1f1f1", "--font", "Segoe UI", "--font-size", "12", "--lang", "de",
        ]);
    }

    [Fact]
    public void The_solution_hash_is_stable_and_case_insensitive()
    {
        var hash = SolutionHash.Of("C:\\Apps\\Shop");

        hash.Length.ShouldBe(16);
        hash.ShouldMatch("^[0-9a-f]{16}$");
        SolutionHash.Of("c:\\apps\\shop\\").ShouldBe(hash);
        SolutionHash.Of("C:\\Apps\\Other").ShouldNotBe(hash);
    }
}
