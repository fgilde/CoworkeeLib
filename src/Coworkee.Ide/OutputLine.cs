using System.Text.RegularExpressions;

namespace Coworkee.Ide;

/// <summary>How a line of the CLI's output shows: what a verb could not change as warning, failures as error, the echoed commands dimmed.</summary>
public static partial class OutputLine
{
    public static string Css(string line)
    {
        var text = line.TrimStart();
        return text.StartsWith("not changed", StringComparison.OrdinalIgnoreCase) || text.StartsWith("warn", StringComparison.OrdinalIgnoreCase) || text.StartsWith("conflict", StringComparison.OrdinalIgnoreCase)
            ? "mud-warning-text"
            : Error().IsMatch(text) && !NoErrors().IsMatch(text) ? "mud-error-text"
            : text.StartsWith("> ", StringComparison.Ordinal) || text.StartsWith("==> ", StringComparison.Ordinal) ? "ide-log-step"
            : string.Empty;
    }

    [GeneratedRegex(@"^(fail|unhandled)|\berror\b|\bexception\b|\bfailed\b", RegexOptions.IgnoreCase)]
    private static partial Regex Error();

    [GeneratedRegex(@"\b0 Error\(s\)|\b0 errors?\b", RegexOptions.IgnoreCase)]
    private static partial Regex NoErrors();
}
