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
    /// version does not have, a missing value and a property among <paramref name="restricted"/> are empty. At most
    /// <see cref="DynamicRecord.DisplayLength"/> characters. A value of a value list is the label <paramref name="labels"/> has for its id.
    /// </summary>
    /// <param name="restricted">
    /// The names whose values not everyone who sees the record may read (<see cref="Runtime.DynamicDefinitionRules.Restricted"/>): the display is
    /// shown to all of them, and it is written into the audit trail as it is.
    /// </param>
    public static string Render(
        string template, IDynamicRecord record, Func<string, Guid, string?> referenceTitle, IReadOnlySet<string>? restricted = null, IReadOnlyDictionary<Guid, string>? labels = null)
    {
        var values = record.Values;
        var text = Placeholder().Replace(template, match =>
        {
            var path = match.Groups[1].Value;
            var dot = path.IndexOf('.', StringComparison.Ordinal);
            var name = dot < 0 ? path : path[..dot];
            return restricted?.Contains(name) == true ? "" : values.GetValueOrDefault(name) switch
            {
                null => "",
                Guid id when dot > 0 => referenceTitle(path, id) ?? "",
                Guid id when labels?.TryGetValue(id, out var label) == true => label,
                _ when dot > 0 => "",
                var value => Text(value),
            };
        }).Trim();
        return text.Length <= DynamicRecord.DisplayLength ? text : text[..DynamicRecord.DisplayLength];
    }

    /// <summary>What a template names: <c>Name</c> or <c>Reference.Name</c> per placeholder.</summary>
    public static IEnumerable<string> Paths(string template) => Placeholder().Matches(template).Select(match => match.Groups[1].Value);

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
