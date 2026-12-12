using System.Text.Encodings.Web;
using System.Text.Json;

namespace Coworkee.Ide;

/// <summary>
/// The stdio protocol, one JSON object per line. Host to IDE: <c>url</c>, <c>open</c>, <c>notify</c>, <c>reloadSolution</c>, <c>version</c>.
/// IDE to host: <c>theme</c> (with the colours and font) and <c>navigate</c> (an app-relative path).
/// </summary>
public static class IdeMessages
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public static string Url(string url) => Line(new UrlLine(url));

    /// <summary>Opens a file (absolute path) in the IDE's editor, at a line when given.</summary>
    public static string Open(string path, int? line) => Line(new OpenLine(path, line));

    /// <summary>A notification of the IDE; level info, warning or error.</summary>
    public static string Notify(string text, string level) => Line(new NotifyLine(text, level));

    /// <summary>Files changed outside the IDE's watch (projects, solution): the IDE reloads them.</summary>
    public static string ReloadSolution(IReadOnlyList<string> files) => Line(new ReloadLine(true, files));

    /// <summary>The app's Coworkee version and the newest one, for the IDE's status bar.</summary>
    public static string Version(string? version, string? latest) => Line(new VersionLine(version, latest));

    /// <summary>A line of the IDE; null for anything else (logged to stderr, never thrown).</summary>
    public static IdeInput? Parse(string line)
    {
        try
        {
            using var document = JsonDocument.Parse(line);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return Ignored(line);
            }

            var theme = Text(root, "theme") is { } mode
                ? new IdeTheme(mode != "light", Text(root, "accent"), Text(root, "background"), Text(root, "foreground"), Text(root, "font"),
                    root.TryGetProperty("fontSize", out var size) && size.ValueKind == JsonValueKind.Number ? size.GetDouble() : null)
                : null;
            var navigate = Text(root, "navigate") is { } path && IsAppPath(path) ? path : null;
            return theme is null && navigate is null ? Ignored(line) : new IdeInput(theme, navigate);
        }
        catch (JsonException)
        {
            return Ignored(line);
        }
    }

    /// <summary>Only paths of this app: "/texts", never "https://..." or "//host".</summary>
    private static bool IsAppPath(string path) => path.StartsWith('/') && !path.StartsWith("//", StringComparison.Ordinal) && !path.Contains('\\', StringComparison.Ordinal);

    private static string? Text(JsonElement root, string name) =>
        root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static IdeInput? Ignored(string line)
    {
        Console.Error.WriteLine($"coworkee ide: ignored input line: {(line.Length > 200 ? line[..200] : line)}");
        return null;
    }

    private static string Line<T>(T message) => JsonSerializer.Serialize(message, Json);

    private sealed record UrlLine(string Url);

    private sealed record OpenLine(string Open, int? Line);

    private sealed record NotifyLine(string Notify, string Level);

    private sealed record ReloadLine(bool ReloadSolution, IReadOnlyList<string> Files);

    private sealed record VersionLine(string? Version, string? Latest);
}

/// <summary>A line of the IDE: a theme change and/or a page to show.</summary>
public sealed record IdeInput(IdeTheme? Theme, string? Navigate);
