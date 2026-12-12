using System.Text.RegularExpressions;

namespace Coworkee.Ide;

/// <summary>The migrations of the app: the files of the infrastructure project.</summary>
public static partial class MigrationList
{
    /// <summary>The ids of the migrations (20261212101010_AddOrders), oldest first; empty when there are none.</summary>
    public static IReadOnlyList<string> Names(string root, string app)
    {
        var project = Path.Combine(root, "src", app + ".Infrastructure");
        return Directory.Exists(project)
            ? [.. Directory.EnumerateFiles(project, "*.cs", SearchOption.AllDirectories)
                .Where(f => Path.GetFileName(Path.GetDirectoryName(f)) == "Migrations" && !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
                .Select(Path.GetFileName)
                .OfType<string>()
                .Where(f => MigrationFile().IsMatch(f))
                .Select(Path.GetFileNameWithoutExtension)
                .OfType<string>()
                .Order(StringComparer.Ordinal)]
            : [];
    }

    /// <summary>The name part of an id: AddOrders of 20261212101010_AddOrders.</summary>
    public static string Short(string id) => id.Length > 15 && id[14] == '_' ? id[15..] : id;

    [GeneratedRegex(@"^\d{14}_\w+\.cs$")]
    private static partial Regex MigrationFile();
}
