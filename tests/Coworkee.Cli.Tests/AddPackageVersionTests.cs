using Coworkee.Cli.Apps;

namespace Coworkee.Cli.Tests;

public sealed class AddPackageVersionTests
{
    [Fact]
    public void A_package_the_merged_projects_reference_gets_the_templates_version_once()
    {
        using var folder = new TempFolder();
        string Put(string path, string text)
        {
            var file = folder.File(path);
            File.WriteAllText(file, text);
            return file;
        }

        // the app's own props (central package management, its own packages) do not merge with the template's, the Api project did
        var props = Put("app/Directory.Packages.props",
            "<Project>\r\n  <PropertyGroup>\r\n    <CoworkeeVersion>0.1.25</CoworkeeVersion>\r\n  </PropertyGroup>\r\n  <ItemGroup>\r\n"
            + "    <PackageVersion Include=\"Coworkee.Core\" Version=\"$(CoworkeeVersion)\" />\r\n    <PackageVersion Include=\"Own.Package\" Version=\"1.0.0\" />\r\n  </ItemGroup>\r\n</Project>\r\n");
        Put("app/src/Shop.Api/Shop.Api.csproj",
            "<Project><ItemGroup><CoworkeePackage Include=\"Coworkee.Core\" /><CoworkeePackage Include=\"Coworkee.Developer\" /><PackageReference Include=\"Nextended.Aspire.Hosting.Midway\" /><PackageReference Include=\"Not.In.Template\" /></ItemGroup></Project>");
        Put("app/src/Shop.Api/obj/Old.csproj", "<Project><ItemGroup><PackageReference Include=\"Coworkee.Stale\" /></ItemGroup></Project>");
        Put("template/Directory.Packages.props",
            "<Project>\n  <ItemGroup>\n    <PackageVersion Include=\"Coworkee.Core\" Version=\"$(CoworkeeVersion)\" />\n    <PackageVersion Include=\"Coworkee.Developer\" Version=\"$(CoworkeeVersion)\" />\n"
            + "    <PackageVersion Include=\"Coworkee.Stale\" Version=\"$(CoworkeeVersion)\" />\n    <PackageVersion Include=\"Nextended.Aspire.Hosting.Midway\" Version=\"10.1.73\" />\n  </ItemGroup>\n</Project>\n");
        var app = Path.Combine(folder.Path, "app");
        var template = Path.Combine(folder.Path, "template");

        OptionApplier.AddPackageVersions(app, template).ShouldBe(["Coworkee.Developer", "Nextended.Aspire.Hosting.Midway"]);
        OptionApplier.AddPackageVersions(app, template).ShouldBeEmpty();

        File.ReadAllText(props).ShouldBe(
            "<Project>\r\n  <PropertyGroup>\r\n    <CoworkeeVersion>0.1.25</CoworkeeVersion>\r\n  </PropertyGroup>\r\n  <ItemGroup>\r\n"
            + "    <PackageVersion Include=\"Coworkee.Core\" Version=\"$(CoworkeeVersion)\" />\r\n    <PackageVersion Include=\"Own.Package\" Version=\"1.0.0\" />\r\n"
            + "    <PackageVersion Include=\"Coworkee.Developer\" Version=\"$(CoworkeeVersion)\" />\r\n    <PackageVersion Include=\"Nextended.Aspire.Hosting.Midway\" Version=\"10.1.73\" />\r\n  </ItemGroup>\r\n</Project>\r\n");
    }

    [Fact]
    public void The_generated_password_comes_from_LOGIN_md_when_the_app_set_its_own_in_DemoUsers()
    {
        using var folder = new TempFolder();
        File.WriteAllText(folder.File("src/Shop.Migrations/DemoUsers.cs"), "new(\"admin@shop.local\", \"Administrator\", null, \"123Pa$$word!\", IsAdmin: true),");
        File.WriteAllText(folder.File("LOGIN.md"), "| `admin@shop.local` | `Cw1!9848A69DBB09463784F7D71B2FC39A53` | Administrator |");

        OptionApplier.AdminPassword(folder.Path).ShouldBe("Cw1!9848A69DBB09463784F7D71B2FC39A53");

        File.WriteAllText(Path.Combine(folder.Path, "src/Shop.Migrations/DemoUsers.cs"), "\"Cw1!0123456789abcdef0123456789abcdef\"");
        OptionApplier.AdminPassword(folder.Path).ShouldBe("Cw1!0123456789abcdef0123456789abcdef");
    }
}
