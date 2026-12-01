namespace Coworkee.Client.Blazor.Navigation;

/// <summary>
/// Route templates of library pages: literal segments and parameters like {Name} or {Id:guid}; a last {*Name} takes the rest of the address (one
/// segment or more, joined by slashes), e.g. the slug of a CMS page.
/// </summary>
internal static class PageRoute
{
    public static bool TryMatch(string template, string[] segments, out IReadOnlyDictionary<string, object?> values)
    {
        var parts = template.Length == 0 ? [] : template.Split('/');
        var found = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
        values = found;
        var catchAll = IsCatchAll(template);
        if (catchAll ? segments.Length < parts.Length : parts.Length != segments.Length)
        {
            return false;
        }

        for (var i = 0; i < parts.Length; i++)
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
            else if (constraint == "guid")
            {
                if (!Guid.TryParse(segments[i], out var id))
                {
                    return false;
                }

                found[name] = id;
            }
            else
            {
                found[name] = segments[i];
            }
        }

        return true;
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
