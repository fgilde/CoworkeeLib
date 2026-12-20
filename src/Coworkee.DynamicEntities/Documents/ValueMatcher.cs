using System.Globalization;
using System.Text;

namespace Coworkee.DynamicEntities.Documents;

/// <summary>A value of a list as the import matches it: its label, its aliases and the texts of its match-key attributes.</summary>
internal sealed record MatchCandidate(Guid Id, string Label, IReadOnlyList<string> Aliases, IReadOnlyList<string> Keys);

/// <summary>
/// Finds the list value an extracted text means: the label, then an alias, then a match key (all after <see cref="Normalize"/>), then the most
/// similar label or alias when it is at least <see cref="Threshold"/> similar and no other one is as similar. A match key is never matched fuzzily:
/// it is a code.
/// </summary>
internal static class ValueMatcher
{
    public const double Threshold = 0.8;

    /// <summary>The longest text compared for similarity.</summary>
    public const int MostCompared = 200;

    public static Guid? Match(string? text, IReadOnlyList<MatchCandidate> candidates)
    {
        var wanted = Normalize(text);
        if (wanted.Length == 0)
        {
            return null;
        }

        foreach (var texts in new Func<MatchCandidate, IEnumerable<string>>[] { c => [c.Label], c => c.Aliases, c => c.Keys })
        {
            var exact = candidates.Where(c => texts(c).Any(t => Normalize(t) == wanted)).Select(c => c.Id).Distinct().ToList();
            if (exact.Count == 1)
            {
                return exact[0];
            }
        }

        // a paragraph is no value of a list: the similarity costs its length times each label's
        if (wanted.Length > MostCompared)
        {
            return null;
        }

        var scored = candidates
            .Select(c => (c.Id, Score: c.Aliases.Prepend(c.Label).Max(t => Similarity(wanted, Normalize(t)))))
            .Where(s => s.Score >= Threshold)
            .OrderByDescending(s => s.Score)
            .ToList();
        return scored.Count == 1 || (scored.Count > 1 && scored[0].Score > scored[1].Score) ? scored[0].Id : null;
    }

    /// <summary>Lower case, umlauts and ß spelled out, other accents dropped, everything but letters and digits a single space.</summary>
    public static string Normalize(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return string.Empty;
        }

        var spelled = text.ToLowerInvariant().Replace("ä", "ae", StringComparison.Ordinal).Replace("ö", "oe", StringComparison.Ordinal)
            .Replace("ü", "ue", StringComparison.Ordinal).Replace("ß", "ss", StringComparison.Ordinal);
        var result = new StringBuilder(spelled.Length);
        foreach (var c in spelled.Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark)
            {
                continue;
            }

            if (char.IsLetterOrDigit(c))
            {
                result.Append(c);
            }
            else if (result.Length > 0 && result[^1] != ' ')
            {
                result.Append(' ');
            }
        }

        return result.ToString().TrimEnd();
    }

    /// <summary>1 minus the edit distance over the longer length; a text of five or more characters inside the other one scores at least 0.85.</summary>
    public static double Similarity(string a, string b)
    {
        if (a.Length == 0 || b.Length == 0)
        {
            return 0;
        }

        var score = 1.0 - (double)Distance(a, b) / Math.Max(a.Length, b.Length);
        var (shorter, longer) = a.Length <= b.Length ? (a, b) : (b, a);
        return shorter.Length >= 5 && longer.Contains(shorter, StringComparison.Ordinal) ? Math.Max(score, 0.85) : score;
    }

    private static int Distance(string a, string b)
    {
        var previous = new int[b.Length + 1];
        var current = new int[b.Length + 1];
        for (var j = 0; j <= b.Length; j++)
        {
            previous[j] = j;
        }

        for (var i = 1; i <= a.Length; i++)
        {
            current[0] = i;
            for (var j = 1; j <= b.Length; j++)
            {
                current[j] = Math.Min(Math.Min(current[j - 1] + 1, previous[j] + 1), previous[j - 1] + (a[i - 1] == b[j - 1] ? 0 : 1));
            }

            (previous, current) = (current, previous);
        }

        return previous[b.Length];
    }
}
