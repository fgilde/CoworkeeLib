using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Coworkee.Widgets.Build;

/// <summary>Prefixes a stylesheet with the widget root and turns rem into px, so it neither styles the host page nor scales with its font size.</summary>
public static class CssScoper
{
    public const string Root = ".cw-root";

    /// <summary>First in the bundle: cuts the widget off from inherited host styles, then restores the browser defaults for everything inside (SVG keeps its own).</summary>
    public const string Guard = ".cw-root{all:initial;display:block}.cw-root :where(:not(svg, svg *)){all:revert}";

    static readonly Regex Rem = new(@"(-?\d*\.?\d+)rem\b", RegexOptions.Compiled);
    // at-rules whose body is declarations or keyframe steps; every other block at-rule (@media, @supports, @container, @layer, @-moz-document ...) holds rules
    static readonly string[] Leaf = ["@keyframes", "@-webkit-keyframes", "@font-face", "@property", "@page", "@counter-style", "@font-feature-values", "@font-palette-values", "@viewport", "@position-try", "@view-transition"];

    public static string Scope(string css, string root = Root)
    {
        var sb = new StringBuilder(css.Length + css.Length / 4);
        var i = 0;
        while (true)
        {
            SkipSpace(css, ref i);
            if (i >= css.Length) return sb.ToString();
            var start = i;
            var end = Find(css, i, "{;");
            if (end < 0) { sb.Append(css, start, css.Length - start); return sb.ToString(); }
            var prelude = css.Substring(start, end - start).Trim();
            if (css[end] == ';') { sb.Append(prelude).Append(';'); i = end + 1; continue; }

            var close = Find(css, end + 1, "}");
            if (close < 0) close = css.Length;
            var body = css.Substring(end + 1, close - end - 1);
            i = close + 1;

            if (prelude[0] == '@')
            {
                var nests = !Leaf.Any(n => prelude.StartsWith(n, StringComparison.OrdinalIgnoreCase));
                sb.Append(prelude).Append('{').Append(nests ? Scope(body, root) : ToPx(body)).Append('}');
            }
            else
                sb.Append(string.Join(",", Split(prelude).Select(p => Prefix(p, root)))).Append('{').Append(ToPx(body)).Append('}');
        }
    }

    static string ToPx(string declarations) => Rem.Replace(declarations, m =>
        (double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) * 16).ToString("0.###", CultureInfo.InvariantCulture) + "px");

    // ponytail: only a bare html/body/:root or one followed by a space maps to the root; html.dark .x or body>.x get the root in front and match
    // nothing inside a widget (MudBlazor has none of them). Read compound and child forms when a stylesheet needs them.
    static string Prefix(string p, string root)
    {
        if (p is "html" or "body" or ":root") return root;
        foreach (var g in new[] { "html", "body", ":root" })
            if (p.StartsWith(g, StringComparison.Ordinal) && p.Length > g.Length && char.IsWhiteSpace(p[g.Length]))
                return root + " " + p.Substring(g.Length).TrimStart();
        return p.StartsWith(root, StringComparison.Ordinal) ? p : root + " " + p;
    }

    /// <summary>The top level comma parts of a selector list; commas inside (), [] and strings stay.</summary>
    static IEnumerable<string> Split(string list)
    {
        var from = 0;
        var i = 0;
        while (true)
        {
            var c = Find(list, i, ",");
            if (c < 0) { yield return list.Substring(from).Trim(); yield break; }
            yield return list.Substring(from, c - from).Trim();
            from = i = c + 1;
        }
    }

    static void SkipSpace(string s, ref int i)
    {
        while (i < s.Length)
        {
            if (char.IsWhiteSpace(s[i])) i++;
            else if (s[i] == '/' && i + 1 < s.Length && s[i + 1] == '*') i = SkipComment(s, i);
            else return;
        }
    }

    static int SkipComment(string s, int i)
    {
        var e = s.IndexOf("*/", i + 2, StringComparison.Ordinal);
        return e < 0 ? s.Length : e + 2;
    }

    /// <summary>Index of the first char of <paramref name="stops"/> outside strings, comments, () and []; for "}" nested braces are balanced.</summary>
    static int Find(string s, int i, string stops)
    {
        int paren = 0, braces = 0;
        for (; i < s.Length; i++)
        {
            var c = s[i];
            if (c == '"' || c == '\'')
            {
                for (i++; i < s.Length && s[i] != c; i++) if (s[i] == '\\') i++;
            }
            else if (c == '/' && i + 1 < s.Length && s[i + 1] == '*') i = SkipComment(s, i) - 1;
            else if (c == '(' || c == '[') paren++;
            else if (c == ')' || c == ']') paren--;
            else if (paren <= 0)
            {
                if (stops == "}")
                {
                    if (c == '{') braces++;
                    else if (c == '}' && braces-- == 0) return i;
                }
                else if (stops.IndexOf(c) >= 0) return i;
            }
        }
        return -1;
    }
}
