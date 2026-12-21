using Coworkee.Client.Blazor.Localization;
using Coworkee.Contracts.Data;
using Coworkee.Formulas;

namespace Coworkee.Client.Blazor.Components.Fields;

/// <summary>What is completed at the cursor: a name after <c>{</c>, a function, or a set inside <c>children("</c>; <see cref="Start"/> is where <see cref="Prefix"/> begins.</summary>
public enum FormulaCompletionKind
{
    Field,
    Function,
    Collection,
}

public sealed record FormulaCompletion(FormulaCompletionKind Kind, int Start, string Prefix);

/// <summary>An entry of the completion list: the text it puts in, what the list shows, and the type or signature beside it.</summary>
/// <param name="Replace">Replaces from this position (default: the start of the prefix), e.g. a collection takes the place of its <c>{</c>.</param>
/// <param name="Continues">The list opens again after it (a reference: its members follow).</param>
public sealed record FormulaSuggestion(string Insert, string Label, string Detail, FormulaFieldKind? Kind = null, string? Description = null, int? Replace = null, bool Continues = false);

/// <summary>
/// What the formula editor works out without the server: the completion at the cursor, the check of the names a formula reads (with the nearest name
/// when one does not exist) and target fields filled from source fields of the same or a similar name.
/// </summary>
public static class FormulaAssist
{
    private const int MostSuggestions = 60;

    /// <summary>What there is to complete at <paramref name="caret"/>, or null (inside a text, after a number, at a space).</summary>
    public static FormulaCompletion? At(string? text, int caret)
    {
        text ??= string.Empty;
        caret = Math.Clamp(caret, 0, text.Length);
        var before = text[..caret];
        var quote = before.LastIndexOf('"');
        if (before.Count(c => c == '"') % 2 == 1)
        {
            // inside a text: only children("…") names something to complete
            return before[..quote].TrimEnd().EndsWith("children(", StringComparison.OrdinalIgnoreCase)
                ? new FormulaCompletion(FormulaCompletionKind.Collection, quote + 1, before[(quote + 1)..])
                : null;
        }

        var open = before.LastIndexOf('{');
        if (open > before.LastIndexOf('}'))
        {
            return new FormulaCompletion(FormulaCompletionKind.Field, open + 1, before[(open + 1)..]);
        }

        var start = caret;
        while (start > 0 && (char.IsLetterOrDigit(text[start - 1]) || text[start - 1] == '_'))
        {
            start--;
        }

        return start < caret && char.IsLetter(text[start]) && (start == 0 || text[start - 1] != '.')
            ? new FormulaCompletion(FormulaCompletionKind.Function, start, before[start..])
            : null;
    }

    /// <summary>The entries for <paramref name="completion"/>: those starting with what was typed first, then those containing it.</summary>
    public static IReadOnlyList<FormulaSuggestion> Suggest(FormulaCompletion completion, IReadOnlyList<FormulaFieldDto> fields, Func<string, string>? translate = null)
    {
        translate ??= text => text;
        var collections = fields.Where(f => f.Kind == FormulaFieldKind.Collection).Select(f => f.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
        switch (completion.Kind)
        {
            case FormulaCompletionKind.Function:
                return [.. Rank(FormulaFunctions.All, f => f.Name, completion.Prefix)
                    .Select(f => new FormulaSuggestion(f.Name + "(", f.Name, f.Signature, Description: translate(f.Description)))];
            case FormulaCompletionKind.Collection:
                return [.. Rank(fields.Where(f => f.Kind == FormulaFieldKind.Collection), f => f.Path, completion.Prefix)
                    .Select(f => new FormulaSuggestion(f.Path + "\")", f.Path, f.Type, f.Kind))];
        }

        // {Parent.Leaf: the members of Parent whose name matches Leaf; collections (and their members) are read through children("…")
        var dot = completion.Prefix.LastIndexOf('.');
        var parent = dot < 0 ? string.Empty : completion.Prefix[..(dot + 1)];
        var leaf = completion.Prefix[(dot + 1)..];
        var level = fields.Where(f => f.Path.StartsWith(parent, StringComparison.OrdinalIgnoreCase) && f.Path.Length > parent.Length && !f.Path[parent.Length..].Contains('.')
            && (f.Kind == FormulaFieldKind.Collection || !UnderCollection(f.Path, collections)));
        return [.. Rank(level, f => f.Path[parent.Length..], leaf).Select(f => f.Kind switch
        {
            FormulaFieldKind.Collection => new FormulaSuggestion($"children(\"{f.Path}\")", f.Path, f.Type, f.Kind, Replace: completion.Start - 1),
            FormulaFieldKind.Reference => new FormulaSuggestion(f.Path + ".", f.Path[parent.Length..], f.Type, f.Kind, Replace: completion.Start, Continues: true),
            _ => new FormulaSuggestion(f.Path + "}", f.Path[parent.Length..], f.Type, f.Kind, Replace: completion.Start),
        })];
    }

    /// <summary>The text with <paramref name="suggestion"/> put in at the completion, and where the cursor goes; a closing <c>}</c> or <c>")</c> already there is kept once.</summary>
    public static (string Text, int Caret) Apply(string? text, int caret, FormulaCompletion completion, FormulaSuggestion suggestion)
    {
        text ??= string.Empty;
        caret = Math.Clamp(caret, 0, text.Length);
        var from = Math.Clamp(suggestion.Replace ?? completion.Start, 0, caret);
        var after = text[caret..];
        var insert = suggestion.Insert;
        foreach (var closing in new[] { "\")", "}", "(" })
        {
            if (insert.EndsWith(closing, StringComparison.Ordinal) && after.StartsWith(closing, StringComparison.Ordinal))
            {
                insert = insert[..^closing.Length];
                after = after[closing.Length..];
                return (text[..from] + insert + closing + after, from + insert.Length + closing.Length);
            }
        }

        return (text[..from] + insert + after, from + insert.Length);
    }

    /// <summary>What a field explorer puts in for a field: <c>{Path}</c>, <c>children("Set")</c>, or <c>children("Set").Member</c> for a member of a collection.</summary>
    public static string Reference(FormulaFieldDto field, IReadOnlyList<FormulaFieldDto> fields)
    {
        if (field.Kind == FormulaFieldKind.Collection)
        {
            return $"children(\"{field.Path}\")";
        }

        var collection = fields.FirstOrDefault(f => f.Kind == FormulaFieldKind.Collection && field.Path.StartsWith(f.Path + ".", StringComparison.OrdinalIgnoreCase));
        return collection is null ? $"{{{field.Path}}}" : $"children(\"{collection.Path}\").{field.Path[(collection.Path.Length + 1)..]}";
    }

    /// <summary>
    /// What is wrong with the formula as it is typed, for people: it cannot be read (and where), a function that does not exist or takes other values,
    /// a name or a set the source does not have (with the nearest one). Null when it reads well, or when there are no fields to check the names against.
    /// </summary>
    public static string? Check(string? text, IReadOnlyList<FormulaFieldDto> fields, CoworkeeLocalizer l)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        if (!Formula.TryParse(text, out var formula, out var error))
        {
            if (error!.Kind == FormulaErrorKind.Function && error.Position is { } at && Word(text, at) is { Length: > 0 } name)
            {
                return FormulaFunctions.Find(name) is { } function
                    ? l["{0} is called as {1}.", function.Name, function.Signature]
                    : Nearest(name, FormulaFunctions.All.Select(f => f.Name)) is { } near
                        ? l["There is no function {0}. Did you mean {1}?", name, near]
                        : l["There is no function {0}.", name];
            }

            var message = l[FormulaException.TextOf(error.Kind)];
            return error.Position is { } position ? $"{message} ({l["at character {0}", position + 1]})" : message;
        }

        if (fields.Count == 0)
        {
            return null;
        }

        var collections = fields.Where(f => f.Kind == FormulaFieldKind.Collection).ToList();
        foreach (var path in formula!.Paths)
        {
            if (Unknown(path.Text, fields) is { } unknown)
            {
                var parent = unknown.LastIndexOf('.') is var dot and >= 0 ? unknown[..(dot + 1)] : string.Empty;
                var near = Nearest(unknown, fields.Where(f => f.Kind != FormulaFieldKind.Collection && Parent(f.Path) == parent).Select(f => f.Path));
                return near is null ? l["{0} does not exist.", $"{{{unknown}}}"] : l["{0} does not exist. Did you mean {1}?", $"{{{unknown}}}", $"{{{near}}}"];
            }
        }

        foreach (var (set, member) in formula.Children)
        {
            if (collections.FirstOrDefault(c => c.Path.Equals(set, StringComparison.OrdinalIgnoreCase) || c.Type.Equals(set, StringComparison.OrdinalIgnoreCase)) is not { } collection)
            {
                return Nearest(set, collections.Select(c => c.Path)) is { } near
                    ? l["No records of {0} belong here. Did you mean {1}?", set, near]
                    : l["No records of {0} belong here.", set];
            }

            if (member is not null && !fields.Any(f => f.Path.Equals($"{collection.Path}.{member}", StringComparison.OrdinalIgnoreCase)))
            {
                var near = Nearest(member, fields.Where(f => Parent(f.Path).Equals(collection.Path + ".", StringComparison.OrdinalIgnoreCase)).Select(f => f.Path[(collection.Path.Length + 1)..]));
                return near is null ? l["{0} has no {1}.", collection.Path, member] : l["{0} has no {1}. Did you mean {2}?", collection.Path, member, near];
            }
        }

        return null;
    }

    /// <summary>
    /// A formula <c>{Name}</c> for each target without one whose name (or label) is the name of a source value, or close to it (letters and digits,
    /// without regard to case); each source fills one target at most.
    /// </summary>
    public static IReadOnlyDictionary<string, string> MapByName(IEnumerable<(string Name, string Label)> targets, IReadOnlyList<FormulaFieldDto> fields) =>
        MapByName(targets.Select(t => (t.Name, t.Label, false)), fields);

    /// <summary>
    /// As <see cref="MapByName(IEnumerable{ValueTuple{string, string}}, IReadOnlyList{FormulaFieldDto})"/>; a target that names a record
    /// (<c>Lookup</c>: it takes its id) also takes a reference of the source with its name: <c>{Customer}</c> is the id of the customer.
    /// </summary>
    public static IReadOnlyDictionary<string, string> MapByName(IEnumerable<(string Name, string Label, bool Lookup)> targets, IReadOnlyList<FormulaFieldDto> fields)
    {
        var all = fields.Where(f => f.Kind is FormulaFieldKind.Value or FormulaFieldKind.Reference && !f.Path.Contains('.')).ToList();
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var found = new Dictionary<string, string>(StringComparer.Ordinal);
        var open = targets.Where(t => !t.Name.Equals("Id", StringComparison.OrdinalIgnoreCase)).ToList();
        // the same names first, so that a similar one does not take a source another target is named after
        foreach (var exact in new[] { true, false })
        {
            foreach (var (name, label, lookup) in open.Where(t => !found.ContainsKey(t.Name)))
            {
                // a reference only fills a target that takes a record, and only under the same name: a similar one is too much of a guess there
                var sources = all.Where(f => f.Kind == FormulaFieldKind.Value || (lookup && exact)).Select(f => f.Path);
                var source = sources.Where(s => !used.Contains(s)).Select(s => (Source: s, Distance: Math.Min(Distance(Normal(s), Normal(name)), Distance(Normal(s), Normal(label)))))
                    .Where(c => exact ? c.Distance == 0 : Similar(c.Source, name, label, c.Distance))
                    .OrderBy(c => c.Distance).Select(c => c.Source).FirstOrDefault();
                if (source is not null)
                {
                    found[name] = $"{{{source}}}";
                    used.Add(source);
                }
            }
        }

        return found;
    }

    /// <summary>The name among <paramref name="candidates"/> closest to <paramref name="name"/> (at most a third of its letters apart), or null.</summary>
    public static string? Nearest(string name, IEnumerable<string> candidates)
    {
        var leaf = name[(name.LastIndexOf('.') + 1)..];
        return candidates.Select(c => (Name: c, Distance: Distance(c[(c.LastIndexOf('.') + 1)..].ToLowerInvariant(), leaf.ToLowerInvariant())))
            .Where(c => c.Distance <= Math.Max(2, leaf.Length / 3)).OrderBy(c => c.Distance).ThenBy(c => c.Name, StringComparer.Ordinal).Select(c => c.Name).FirstOrDefault();
    }

    // a path is unknown at its first step that is not listed
    private static string? Unknown(string path, IReadOnlyList<FormulaFieldDto> fields)
    {
        var segments = path.Split('.');
        for (var i = 1; i <= segments.Length; i++)
        {
            var current = string.Join('.', segments[..i]);
            if (fields.FirstOrDefault(f => f.Path.Equals(current, StringComparison.OrdinalIgnoreCase)) is not { } field)
            {
                return current;
            }

            // below a value, or a reference whose members are not listed (deeper than the list goes, a set the reader may not see), nothing is checked
            if (field.Kind != FormulaFieldKind.Reference || !fields.Any(f => f.Path.StartsWith(current + ".", StringComparison.OrdinalIgnoreCase)))
            {
                return null;
            }
        }

        return null;
    }

    private static bool Similar(string source, string name, string label, int distance)
    {
        var (s, n, t) = (Normal(source), Normal(name), Normal(label));
        return distance <= Math.Max(1, Math.Min(s.Length, n.Length) / 4)
            || (s.Length >= 4 && n.Length >= 4 && (s.Contains(n, StringComparison.Ordinal) || n.Contains(s, StringComparison.Ordinal)))
            || (s.Length >= 4 && t.Length >= 4 && (s.Contains(t, StringComparison.Ordinal) || t.Contains(s, StringComparison.Ordinal)));
    }

    private static string Normal(string text) => new([.. text.Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant)]);

    private static string Parent(string path) => path.LastIndexOf('.') is var dot and >= 0 ? path[..(dot + 1)] : string.Empty;

    private static bool UnderCollection(string path, HashSet<string> collections) =>
        path.IndexOf('.') is var dot and > 0 && collections.Contains(path[..dot]);

    private static string Word(string text, int at)
    {
        var end = Math.Clamp(at, 0, text.Length);
        while (end < text.Length && (char.IsLetterOrDigit(text[end]) || text[end] == '_'))
        {
            end++;
        }

        return text[Math.Clamp(at, 0, end)..end];
    }

    private static IEnumerable<T> Rank<T>(IEnumerable<T> items, Func<T, string> name, string prefix) =>
        items.Select(item => (Item: item, Name: name(item)))
            .Where(i => prefix.Length == 0 || i.Name.Contains(prefix, StringComparison.OrdinalIgnoreCase))
            .OrderBy(i => i.Name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) ? 0 : 1)
            .ThenBy(i => prefix.Length == 0 ? 0 : i.Name.Length)
            .Take(MostSuggestions).Select(i => i.Item);

    // Levenshtein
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
