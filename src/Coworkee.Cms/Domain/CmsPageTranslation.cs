using System.Globalization;

namespace Coworkee.Cms.Domain;

/// <summary>A page (or a version of it) in one language, stored as JSON with the page; <see cref="RenderedHtml"/> is empty in versions.</summary>
public sealed class CmsPageTitle
{
    public required string Culture { get; set; }

    public required string Title { get; set; }
}

public sealed class CmsPageTranslation
{
    /// <summary>The culture's name as .NET writes it (<c>de</c>, <c>de-CH</c>).</summary>
    public required string Culture { get; set; }

    public required string Title { get; set; }

    public required string Content { get; set; }

    public string RenderedHtml { get; set; } = string.Empty;

    /// <summary><paramref name="culture"/> and the cultures above it, most specific first: <c>de-DE</c>, <c>de</c>.</summary>
    public static IReadOnlyList<string> Chain(CultureInfo culture)
    {
        var chain = new List<string>();
        for (var c = culture; c.Name.Length > 0; c = c.Parent)
        {
            chain.Add(c.Name);
        }

        return chain;
    }

    /// <summary>The translation for <paramref name="chain"/> (<see cref="Chain"/>): the most specific culture first, null when none matches.</summary>
    public static T? Pick<T>(IEnumerable<T>? translations, Func<T, string> culture, IReadOnlyList<string> chain) where T : class =>
        translations is null ? null : chain.Select(c => translations.FirstOrDefault(t => string.Equals(culture(t), c, StringComparison.OrdinalIgnoreCase))).FirstOrDefault(t => t is not null);
}
