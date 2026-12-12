namespace Coworkee.Ide.Tests;

/// <summary>A folder with a Coworkee solution's marker files (Shop.slnx, CoworkeeVersion 0.1.56); deleted on dispose.</summary>
internal sealed class TempApp : IDisposable
{
    public string Path { get; } = Directory.CreateTempSubdirectory("coworkee-ide-").FullName;

    public TempApp()
    {
        File.WriteAllText(System.IO.Path.Combine(Path, "Shop.slnx"), "<Solution />\n");
        File.WriteAllText(System.IO.Path.Combine(Path, "Directory.Packages.props"), "<Project>\n  <PropertyGroup>\n    <CoworkeeVersion>0.1.56</CoworkeeVersion>\n  </PropertyGroup>\n</Project>\n");
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(Path, true);
        }
        catch (IOException)
        {
        }
    }
}
