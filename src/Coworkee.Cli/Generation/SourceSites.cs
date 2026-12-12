using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Coworkee.Cli.Generation;

/// <summary>
/// Where a property lives in a generated file: whole lines (members, statements, markup elements) or elements of one list
/// (parameters, arguments, array and initializer elements). <see cref="Reason"/> is set when the place is missing or not unique.
/// </summary>
internal record Spot(string? Reason)
{
    public static Spot Fail(string reason) => new(reason);
}

/// <summary>The line ranges of a property (each from a line start to the start of the line after it) and where new lines go.</summary>
/// <param name="Between">Members separated by one empty line, none after the last (a request class): new lines get an empty line before them.</param>
internal sealed record Lines(IReadOnlyList<(int Start, int End)> Found, int Insert, bool Between = false) : Spot((string?)null);

/// <summary>The elements of a list, which of them belong to the property, and where the first element of an empty list goes.</summary>
// After: the index of the element a new one follows (-1: it goes first); without it a new element goes last
internal sealed record Elements(IReadOnlyList<(int Start, int End)> All, IReadOnlyList<int> Found, int Insert, string Separator = ", ", int? After = null) : Spot((string?)null);

/// <summary>
/// Roslyn (syntax only) finds the places the generator wrote; <see cref="Apply"/> adds, replaces or removes the text of one property there.
/// A place that is missing or not unique is reported and left alone, never guessed.
/// </summary>
internal static class SourceSites
{
    public const string NotFound = "not found";

    public const string Missing = "file is missing";

    public static string Times(int count) => $"found {count} times";

    public static CompilationUnitSyntax Parse(string text) => CSharpSyntaxTree.ParseText(text).GetCompilationUnitRoot();

    /// <summary>The one class or record with this name.</summary>
    public static (TypeDeclarationSyntax? Type, string? Reason) Type(SyntaxNode root, string name) =>
        One(root.DescendantNodes().OfType<TypeDeclarationSyntax>().Where(t => t.Identifier.Text == name));

    /// <summary>The one method or constructor with this name in the type; with <paramref name="parameterType"/> the one whose first parameter has it.</summary>
    public static (BaseMethodDeclarationSyntax? Method, string? Reason) Method(SyntaxNode root, string type, string name, string? parameterType = null)
    {
        var (declaration, reason) = Type(root, type);
        return declaration is null ? (null, reason) : One(declaration.Members.OfType<BaseMethodDeclarationSyntax>()
            .Where(m => m switch { MethodDeclarationSyntax method => method.Identifier.Text, ConstructorDeclarationSyntax ctor => ctor.Identifier.Text, _ => null } == name)
            .Where(m => parameterType is null || m.ParameterList.Parameters.FirstOrDefault()?.Type?.ToString() == parameterType));
    }

    public static (T? Node, string? Reason) One<T>(IEnumerable<T> nodes)
        where T : class
    {
        var list = nodes.ToList();
        return list.Count == 1 ? (list[0], null) : (null, list.Count == 0 ? NotFound : Times(list.Count));
    }

    /// <summary>
    /// Statements of a block that belong to the property. New statements go after the last one <paramref name="after"/> matches, else before the
    /// one <paramref name="before"/> matches, else after the last statement. Two equal statements make the block ambiguous.
    /// </summary>
    public static Spot Statements(string text, BlockSyntax? block, Func<StatementSyntax, bool> match, Func<StatementSyntax, bool>? before = null, bool emptyLineAfter = false, Func<StatementSyntax, bool>? after = null)
    {
        if (block is null)
        {
            return Spot.Fail(NotFound);
        }

        if (Repeated(block.Statements.Select(s => s.ToString())) is { } times)
        {
            return Spot.Fail(Times(times));
        }

        var insert = block.Statements.Count > 0 ? LineAfter(text, block.Statements[^1].Span.End) : LineStart(text, block.CloseBraceToken.SpanStart);
        if (after is not null && block.Statements.LastOrDefault(after) is { } last)
        {
            insert = LineAfter(text, last.Span.End);
        }
        else if (before is not null)
        {
            var (anchor, reason) = One(block.Statements.Where(before));
            if (anchor is null)
            {
                return Spot.Fail(reason!);
            }

            insert = LineStart(text, anchor.SpanStart);
        }

        return new Lines([.. block.Statements.Where(match).Select(s => Range(text, s, emptyLineAfter))], insert);
    }

    /// <summary>The elements of a list that belong to the property; two equal elements make it ambiguous.</summary>
    public static Spot List<T>(SeparatedSyntaxList<T> list, Func<T, bool> match, int insert, string separator = ", ", Func<T, bool>? after = null)
        where T : SyntaxNode =>
        Repeated(list.Select(e => e.ToString())) is { } times ? Spot.Fail(Times(times))
            : new Elements([.. list.Select(e => (e.SpanStart, e.Span.End))], [.. list.Select((e, i) => (e, i)).Where(x => match(x.e)).Select(x => x.i)], insert, separator,
                after is null ? null : list.Select((e, i) => (Element: e, Index: i)).Where(x => after(x.Element)).Select(x => x.Index).DefaultIfEmpty(-1).Last());

    /// <summary>How often the most repeated text occurs, when one does.</summary>
    public static int? Repeated(IEnumerable<string> texts) =>
        texts.Select(t => string.Concat(t.Where(c => !char.IsWhiteSpace(c)))).GroupBy(t => t).Select(g => g.Count()).Where(c => c > 1).Select(c => (int?)c).Max();

    /// <summary>Lines from the start of the node's first line to the start of the line after it (and after one empty line, when asked).</summary>
    public static (int Start, int End) Range(string text, SyntaxNode node, bool emptyLineAfter = false) => Range(text, node.SpanStart, node.Span.End, emptyLineAfter);

    public static (int Start, int End) Range(string text, int start, int end, bool emptyLineAfter = false)
    {
        var after = LineAfter(text, end);
        if (emptyLineAfter && after < text.Length && text[after] == '\n')
        {
            after++;
        }

        return (LineStart(text, start), after);
    }

    public static int LineStart(string text, int position) => position == 0 ? 0 : text.LastIndexOf('\n', position - 1) + 1;

    public static int LineAfter(string text, int position)
    {
        var end = text.IndexOf('\n', position);
        return end < 0 ? text.Length : end + 1;
    }

    /// <summary>
    /// Puts <paramref name="snippet"/> where the property was (replacing it), adds it where the property had nothing, or removes the property's
    /// text when <paramref name="snippet"/> is null. <paramref name="expected"/>: the property has text there (else a missing one is fine).
    /// </summary>
    public static SiteEdit Apply(string path, string site, string? text, Func<string, Spot> locate, string? snippet, bool expected)
    {
        if (text is null)
        {
            return SiteEdit.NotChanged(path, site, Missing);
        }

        // snippets come from raw string literals, whose line ends are those of the generator's source file
        snippet = snippet?.ReplaceLineEndings("\n");
        var spot = locate(text);
        if (spot.Reason is { } reason)
        {
            return SiteEdit.NotChanged(path, site, reason);
        }

        var (found, result) = spot switch
        {
            Lines lines => (lines.Found.Count, ApplyLines(text, lines, snippet)),
            Elements elements => (elements.Found.Count, ApplyElements(text, elements, snippet)),
            _ => throw new InvalidOperationException(spot.GetType().Name),
        };
        return found == 0 && expected ? SiteEdit.NotChanged(path, site, NotFound)
            : result is null ? SiteEdit.NotChanged(path, site, Times(found))
            : SiteEdit.Changed(path, site, result);
    }

    // the property's lines are one block (else it is ambiguous): replaced as a whole, or removed with the empty line that separated them
    private static string? ApplyLines(string text, Lines lines, string? snippet)
    {
        if (lines.Found.Count == 0)
        {
            return snippet is null ? text : text.Insert(lines.Insert, lines.Between ? "\n" + snippet : snippet);
        }

        var ranges = lines.Found.OrderBy(r => r.Start).ToList();
        if (ranges.Zip(ranges.Skip(1)).Any(p => p.First.End != p.Second.Start))
        {
            return null;
        }

        var (start, end) = (ranges[0].Start, ranges[^1].End);
        if (snippet is null && lines.Between)
        {
            if (end < text.Length && text[end] == '\n')
            {
                end++;
            }
            else if (start >= 2 && text[start - 1] == '\n' && text[start - 2] == '\n')
            {
                start--;
            }
        }

        return text[..start] + snippet + text[end..];
    }

    private static string? ApplyElements(string text, Elements elements, string? snippet)
    {
        var all = elements.All;
        if (elements.Found.Count == 0)
        {
            return snippet is null ? text
                : all.Count == 0 ? text.Insert(elements.Insert, snippet)
                : elements.After == -1 ? text.Insert(all[0].Start, snippet + elements.Separator)
                : text.Insert(all[elements.After ?? (all.Count - 1)].End, elements.Separator + snippet);
        }

        var (first, last) = (elements.Found[0], elements.Found[^1]);
        if (last - first + 1 != elements.Found.Count)
        {
            return null;
        }

        return snippet is not null ? text[..all[first].Start] + snippet + text[all[last].End..]
            : last < all.Count - 1 ? text.Remove(all[first].Start, all[last + 1].Start - all[first].Start)
            : first > 0 ? text.Remove(all[first - 1].End, all[last].End - all[first - 1].End)
            : text.Remove(all[0].Start, all[^1].End - all[0].Start);
    }

    /// <summary>
    /// Adds <c>using {namespace};</c> when the file has none for it: before the first using whose name starts with <paramref name="before"/>
    /// (where the generator puts it), else after the last using.
    /// </summary>
    public static SiteEdit Using(string path, string? text, string @namespace, string? before = null)
    {
        if (text is null)
        {
            return SiteEdit.NotChanged(path, "using", Missing);
        }

        var root = Parse(text);
        var insert = before is not null && root.Usings.FirstOrDefault(u => u.Name?.ToString().StartsWith(before, StringComparison.Ordinal) == true) is { } next ? LineStart(text, next.SpanStart)
            : root.Usings.Count > 0 ? LineAfter(text, root.Usings[^1].Span.End) : 0;
        return SiteEdit.Changed(path, "using " + @namespace, root.Usings.Any(u => u.Name?.ToString() == @namespace) ? text : text.Insert(insert, $"using {@namespace};\n"));
    }
}
