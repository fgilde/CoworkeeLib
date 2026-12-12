using System.Text.Json;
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

    /// <summary>The migrations without what the database says (<see cref="MigrationRow.Applied"/> null), newest first.</summary>
    public static IReadOnlyList<MigrationRow> Rows(string root, string app) => [.. Names(root, app).Reverse().Select(id => new MigrationRow(id, Short(id), null))];

    /// <summary>
    /// The output of <c>dotnet ef migrations list --json</c>: an array of { id, name, applied }; the build lines before it are skipped. Null when there is no array.
    /// </summary>
    public static IReadOnlyList<MigrationRow>? ParseEf(string output)
    {
        // the array starts on a line of its own; a "[" inside a build line (a project path in brackets) is no start
        for (var index = output.IndexOf('[', StringComparison.Ordinal); index >= 0; index = output.IndexOf('[', index + 1))
        {
            if (index > 0 && output[index - 1] != '\n')
            {
                continue;
            }

            try
            {
                using var json = JsonDocument.Parse(output[index..]);
                return [.. json.RootElement.EnumerateArray().Select(m => new MigrationRow(
                    m.GetProperty("id").GetString()!,
                    m.TryGetProperty("name", out var name) ? name.GetString() ?? Short(m.GetProperty("id").GetString()!) : Short(m.GetProperty("id").GetString()!),
                    m.TryGetProperty("applied", out var applied) && applied.ValueKind is JsonValueKind.True or JsonValueKind.False ? applied.GetBoolean() : null)).Reverse()];
            }
            catch (Exception exception) when (exception is JsonException or InvalidOperationException or KeyNotFoundException)
            {
                // not this bracket
            }
        }

        return null;
    }

    /// <summary>The name part of an id: AddOrders of 20261212101010_AddOrders.</summary>
    public static string Short(string id) => id.Length > 15 && id[14] == '_' ? id[15..] : id;

    [GeneratedRegex(@"^\d{14}_\w+\.cs$")]
    private static partial Regex MigrationFile();
}

/// <summary>A migration; <see cref="Applied"/> null when the database could not be asked.</summary>
public sealed record MigrationRow(string Id, string Name, bool? Applied);
