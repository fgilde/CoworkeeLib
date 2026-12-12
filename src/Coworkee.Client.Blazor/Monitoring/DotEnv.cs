using System.Text;

namespace Coworkee.Client.Blazor.Monitoring;

/// <summary>Variables as <c>.env</c> text: one line each, so values with spaces, quotes or line breaks stay one variable for a dotenv parser.</summary>
public static class DotEnv
{
    /// <summary>
    /// A Key Vault reference becomes a comment with its URL. A value with <c>$</c> is single-quoted, so neither dotenv nor Docker Compose expands it
    /// (<c>'</c> as <c>\'</c>, the form Docker Compose documents; the Node dotenv package keeps the backslash, and no form reads the same in both);
    /// one with whitespace, <c>#</c>, quotes or backslashes is double-quoted and escaped.
    /// </summary>
    public static string Format(IEnumerable<(string Name, string? Value, string? KeyVaultUrl)> variables)
    {
        var text = new StringBuilder();
        foreach (var (name, value, keyVaultUrl) in variables)
        {
            text.Append(keyVaultUrl is not null ? $"# {name}: Key Vault {keyVaultUrl}" : $"{name}={Quote(value ?? "")}").Append('\n');
        }

        return text.ToString();
    }

    private static string Quote(string value) =>
        value.Contains('$') ? "'" + value.Replace("'", "\\'") + "'"
        : value.Any(c => char.IsWhiteSpace(c) || c is '#' or '"' or '\'' or '\\')
            ? "\"" + value.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\n", "\\n").Replace("\r", "\\r") + "\""
            : value;
}
