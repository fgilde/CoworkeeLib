namespace Coworkee.VisualStudio.Core.Tests;

public sealed class CoworkeeSolutionTests
{
    [Fact]
    public void An_app_json_marks_a_coworkee_solution()
    {
        using var temp = new TempFolder();
        temp.Write(".coworkee/app.json", "{}");

        CoworkeeSolution.IsCoworkee(temp.Path).ShouldBeTrue();
    }

    [Fact]
    public void A_packages_props_with_CoworkeeVersion_marks_it()
    {
        using var temp = new TempFolder();
        temp.Write("Directory.Packages.props", "<Project><PropertyGroup><CoworkeeVersion>0.1.56</CoworkeeVersion></PropertyGroup></Project>");

        CoworkeeSolution.IsCoworkee(temp.Path).ShouldBeTrue();
    }

    [Fact]
    public void A_packages_props_with_Coworkee_packages_marks_it()
    {
        using var temp = new TempFolder();
        temp.Write("Directory.Packages.props", "<Project><ItemGroup><PackageVersion Include=\"Coworkee.Core\" Version=\"1.0\" /></ItemGroup></Project>");

        CoworkeeSolution.IsCoworkee(temp.Path).ShouldBeTrue();
    }

    [Fact]
    public void The_props_file_above_the_solution_counts()
    {
        using var temp = new TempFolder();
        temp.Write("Directory.Packages.props", "<Project><PropertyGroup><CoworkeeVersion>0.1.56</CoworkeeVersion></PropertyGroup></Project>");

        CoworkeeSolution.IsCoworkee(temp.Folder("apps/Shop")).ShouldBeTrue();
    }

    [Fact]
    public void Other_solutions_stay_silent()
    {
        using var temp = new TempFolder();
        var other = temp.Folder("other");
        temp.Write("other/Directory.Packages.props", "<Project><ItemGroup><PackageVersion Include=\"MudBlazor\" Version=\"9.0\" /></ItemGroup></Project>");

        CoworkeeSolution.IsCoworkee(other).ShouldBeFalse();
        CoworkeeSolution.IsCoworkee(temp.Folder("plain")).ShouldBeFalse();
        CoworkeeSolution.IsCoworkee("").ShouldBeFalse();
    }
}
