using System.Xml.Linq;

namespace Coworkee.ArchitectureTests;

/// <summary>
/// A package the template pins lower than the library needs fails the restore of every new app (NU1605, a downgrade is an error),
/// so each package both files list has the same version in the template as in the library.
/// </summary>
public sealed class TemplatePackageVersionTests
{
    [Fact]
    public void The_template_pins_every_shared_package_to_the_version_of_the_library()
    {
        var root = Root();
        var library = Versions(Path.Combine(root, "Directory.Packages.props"));
        var template = Versions(Path.Combine(root, "templates", "Coworkee.Templates", "content", "CoworkeeApp", "Directory.Packages.props"));

        var different = template.Where(p => library.TryGetValue(p.Key, out var version) && version != p.Value)
            .Select(p => $"{p.Key}: template {p.Value}, library {library[p.Key]}").ToList();

        different.ShouldBeEmpty();
    }

    private static Dictionary<string, string> Versions(string file) =>
        XDocument.Load(file).Descendants("PackageVersion")
            .GroupBy(e => (string)e.Attribute("Include")!)
            .ToDictionary(g => g.Key, g => (string)g.First().Attribute("Version")!);

    private static string Root()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Coworkee.slnx"))) directory = directory.Parent;
        return directory?.FullName ?? throw new InvalidOperationException("Coworkee.slnx not found above the test output.");
    }
}
