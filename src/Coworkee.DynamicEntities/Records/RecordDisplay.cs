using System.Globalization;
using System.Text.RegularExpressions;
using Coworkee.DynamicEntities.Api;
using Coworkee.DynamicEntities.Domain;

namespace Coworkee.DynamicEntities.Records;

/// <summary>The text that stands for a record, from the display template of its schema.</summary>
public static partial class RecordDisplay
{
    /// <summary>
    /// Fills <paramref name="template"/>: <c>{{Name}}</c> is the value of the record's property, <c>{{Reference.Name}}</c> what
    /// <paramref name="referenceTitle"/> answers for the path (<c>Reference.Name</c>) and the key the reference holds. A property the record's
    /// version does not have and a missing value are empty. At most <see cref="DynamicRecord.DisplayLength"/> characters.
    /// </summary>
    public static string Render(string template, IDynamicRecord record, Func<string, Guid, string?> referenceTitle)
    {
        var values = record.Values;
        var text = Placeholder().Replace(template, match =>
        {
            var path = match.Groups[1].Value;
            var dot = path.IndexOf('.', StringComparison.Ordinal);
            return values.GetValueOrDefault(dot < 0 ? path : path[..dot]) switch
            {
                null => "",
                Guid id when dot > 0 => referenceTitle(path, id) ?? "",
                _ when dot > 0 => "",
                var value => Text(value),
            };
        }).Trim();
        return text.Length <= DynamicRecord.DisplayLength ? text : text[..DynamicRecord.DisplayLength];
    }

    /// <summary>A value as the display shows it: the same text whatever the language of who saves.</summary>
    public static string Text(object? value) => value switch
    {
        null => "",
        DateOnly date => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        DateTimeOffset time => time.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture),
        decimal number => number.ToString("0.########", CultureInfo.InvariantCulture),
        _ => Convert.ToString(value, CultureInfo.InvariantCulture) ?? "",
    };

    [GeneratedRegex(@"\{\{\s*([A-Za-z0-9_]+(?:\.[A-Za-z0-9_]+)?)\s*\}\}", RegexOptions.CultureInvariant)]
    private static partial Regex Placeholder();
}
