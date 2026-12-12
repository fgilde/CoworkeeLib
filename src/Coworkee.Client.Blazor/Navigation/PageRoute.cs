namespace Coworkee.Client.Blazor.Navigation;

/// <summary>
/// Route templates of library pages: literal segments and parameters like {Name} or {Id:guid}; a last {*Name} takes the rest of the address (one
/// segment or more, joined by slashes), e.g. the slug of a CMS page. The constraints int, long, bool, double, decimal and guid are checked; a last
/// {Name?} matches with or without its segment (the app's own @page routes).
/// </summary>
internal static class PageRoute
{
    public static bool TryMatch(string template, string[] segments, out IReadOnlyDictionary<string, object?> values)
    {
        var parts = template.Length == 0 ? [] : template.Split('/');
        var found = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
        values = found;
        var catchAll = IsCatchAll(template);
        var optional = parts.Length > 0 && parts[^1].EndsWith("?}", StringComparison.Ordinal);
        if (catchAll ? segments.Length < parts.Length : parts.Length != segments.Length && !(optional && segments.Length == parts.Length - 1))
        {
            return false;
        }

        for (var i = 0; i < Math.Min(parts.Length, segments.Length); i++)
        {
            if (!parts[i].StartsWith('{'))
            {
                if (!parts[i].Equals(segments[i], StringComparison.OrdinalIgnoreCase))
                {
                    return false;
                }

                continue;
            }

            var (name, constraint) = Parameter(parts[i]);
            if (catchAll && i == parts.Length - 1)
            {
                found[name] = string.Join('/', segments[i..]);
            }
            else if (Typed(segments[i], constraint) is { } value)
            {
                found[name] = value;
            }
            else
            {
                return false;
            }
        }

        return true;
    }

    // the value of a segment under its route constraint; null when it does not pass
    private static object? Typed(string segment, string? constraint)
    {
        var invariant = System.Globalization.CultureInfo.InvariantCulture;
        return constraint switch
        {
            "guid" => Guid.TryParse(segment, out var id) ? id : null,
            "int" => int.TryParse(segment, System.Globalization.NumberStyles.Integer, invariant, out var number) ? number : null,
            "long" => long.TryParse(segment, System.Globalization.NumberStyles.Integer, invariant, out var big) ? big : null,
            "bool" => bool.TryParse(segment, out var flag) ? flag : null,
            "double" or "float" => double.TryParse(segment, System.Globalization.NumberStyles.Float, invariant, out var real) ? real : null,
            "decimal" => decimal.TryParse(segment, System.Globalization.NumberStyles.Number, invariant, out var money) ? money : null,
            _ => segment,
        };
    }

    /// <summary>The template ends in a {*Name} that takes the rest of the address.</summary>
    public static bool IsCatchAll(string template) => template.Split('/')[^1].StartsWith("{*", StringComparison.Ordinal);

    public static string Fill(string template, IReadOnlyDictionary<string, object?> values) =>
        string.Join('/', template.Split('/').Select(part => part.StartsWith('{') ? Escape(part, values) : part));

    // a catch-all value keeps its slashes
    private static string Escape(string part, IReadOnlyDictionary<string, object?> values)
    {
        var value = values.TryGetValue(Parameter(part).Name, out var found) ? found?.ToString() ?? string.Empty : string.Empty;
        return part.StartsWith("{*", StringComparison.Ordinal) ? string.Join('/', value.Split('/').Select(Uri.EscapeDataString)) : Uri.EscapeDataString(value);
    }

    private static (string Name, string? Constraint) Parameter(string part)
    {
        var inner = part.Trim('{', '}').TrimStart('*').TrimEnd('?');
        var colon = inner.IndexOf(':');
        return colon < 0 ? (inner, null) : (inner[..colon], inner[(colon + 1)..].ToLowerInvariant());
    }
}
