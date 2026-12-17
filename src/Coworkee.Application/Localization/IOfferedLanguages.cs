using System.Globalization;

namespace Coworkee.Application.Localization;

/// <summary>A language a visitor may choose: its culture and its name in that language.</summary>
public sealed record OfferedLanguage(string Culture, string Name)
{
    /// <summary>The cultures of <paramref name="cultures"/> that exist, named in their own language (first letter capitalised there) and ordered by that name.</summary>
    public static IReadOnlyList<OfferedLanguage> For(IEnumerable<string> cultures) =>
        [.. cultures.Select(Find).OfType<CultureInfo>().DistinctBy(c => c.Name, StringComparer.OrdinalIgnoreCase)
            .Select(c => new OfferedLanguage(c.Name, c.TextInfo.ToUpper(c.NativeName[0]) + c.NativeName[1..]))
            .OrderBy(l => l.Name, StringComparer.InvariantCulture)];

    private static CultureInfo? Find(string name)
    {
        try
        {
            return name.Length > 0 ? CultureInfo.GetCultureInfo(name, predefinedOnly: true) : null;
        }
        catch (CultureNotFoundException)
        {
            return null;
        }
    }
}

/// <summary>The languages the app offers visitors (the language switch of the account pages); the localization module offers its enabled languages.</summary>
public interface IOfferedLanguages
{
    Task<IReadOnlyList<OfferedLanguage>> GetAsync(CancellationToken cancellationToken);
}
