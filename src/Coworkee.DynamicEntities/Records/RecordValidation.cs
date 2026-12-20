using System.Globalization;
using System.Text.RegularExpressions;
using Coworkee.Contracts.DynamicEntities;
using Coworkee.Core.Results;
using Coworkee.DynamicEntities.Runtime;

namespace Coworkee.DynamicEntities.Records;

/// <summary>What a check of a record's values found: <see cref="Errors"/> refuse the save, <see cref="Warnings"/> do not. Each names its property.</summary>
public sealed record RecordCheck(IReadOnlyList<DynamicProblemDto> Errors, IReadOnlyList<DynamicProblemDto> Warnings);

/// <summary>The rules a version of a schema has for the values of its records. The database knows none of them: every column is nullable.</summary>
public static class RecordValidation
{
    public const string Required = "dynamic.required";

    public const string Range = "dynamic.range";

    public const string Length = "dynamic.length";

    /// <summary>The value does not match the property's pattern, or is no e-mail address, link or phone number where the type is one.</summary>
    public const string Pattern = "dynamic.pattern";

    public const string Choice = "dynamic.choice";

    /// <summary>Another record of the tenant has the value (asked by the handler: it needs the database).</summary>
    public const string Unique = "dynamic.unique";

    /// <summary>A computed property, or the record a record belongs to once it is saved.</summary>
    public const string ReadOnly = "dynamic.read_only";

    /// <summary>The property has a write permission the user lacks (asked by the handler).</summary>
    public const string Forbidden = "dynamic.forbidden";

    public const string UnknownProperty = "dynamic.unknown_property";

    /// <summary>The JSON of a request is no value of the property's type.</summary>
    public const string InvalidValue = "dynamic.invalid_value";

    /// <summary>A reference names no record of its target the user's tenant has and the user may see (asked by the handler).</summary>
    public const string ReferenceNotFound = "dynamic.reference_not_found";

    /// <summary>The formula of the property cannot be computed with these values: the message says why (<c>FormulaException.TextOf</c>).</summary>
    public const string FormulaError = "dynamic.formula_error";

    // fixed texts, one per code: the keys of their translations
    private static readonly Dictionary<string, string> Messages = new(StringComparer.Ordinal)
    {
        [Required] = "A value is required.",
        [Range] = "The value is outside the allowed range.",
        [Length] = "The value is too long.",
        [Pattern] = "The value does not have the expected form.",
        [Choice] = "The value is not one of the choices.",
        [Unique] = "Another record has this value already.",
        [ReadOnly] = "The value cannot be changed.",
        [Forbidden] = "You may not change this value.",
        [UnknownProperty] = "There is no such property.",
        [InvalidValue] = "This is no value of the property's type.",
        [ReferenceNotFound] = "The record it refers to does not exist.",
        [FormulaError] = "The formula cannot be computed.",
    };

    // a pattern is an administrator's, the value anyone's: the match is given up before it holds a request
    private static readonly TimeSpan MatchTime = TimeSpan.FromMilliseconds(250);

    /// <summary>
    /// Checks <paramref name="values"/> (by property name, as <c>IDynamicRecord.Values</c> names them; values of the properties' types) against
    /// <paramref name="version"/> of the schema. <paramref name="creating"/>: every property of the version is checked, a missing one as without a
    /// value; else only the named ones (a change leaves the others as they are).
    /// </summary>
    public static RecordCheck Check(DynamicSetModel set, int version, IReadOnlyDictionary<string, object?> values, bool creating)
    {
        var (errors, warnings) = (new List<DynamicProblemDto>(), new List<DynamicProblemDto>());
        var known = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var named = new Dictionary<string, object?>(values, StringComparer.OrdinalIgnoreCase);
        foreach (var property in set.Definition(version).Properties.Where(p => set.MemberOf(version, p.Name) is not null))
        {
            known.Add(property.Name);
            if (property.Type == DynamicPropertyType.Money)
            {
                var currency = property.Name + DynamicNames.CurrencySuffix;
                known.Add(currency);
                if (named.GetValueOrDefault(currency) is string { Length: > DynamicClrTypes.CurrencyLength })
                {
                    errors.Add(Problem(Length, property.Name));
                }
            }

            var written = named.TryGetValue(property.Name, out var value);
            if (!written && !creating)
            {
                continue;
            }

            if (value is null || value is string text && string.IsNullOrWhiteSpace(text))
            {
                (property.Required switch { RequiredMode.Block => errors, RequiredMode.Warn => warnings, _ => null })?.Add(Problem(Required, property.Name));
            }
            else if (property.Formula is not null)
            {
                errors.Add(Problem(ReadOnly, property.Name));
            }
            else if (Broken(property, value) is { } code)
            {
                errors.Add(Problem(code, property.Name));
            }
        }

        errors.AddRange(named.Keys.Where(name => !known.Contains(name)).Select(name => Problem(UnknownProperty, name)));
        return new(errors, warnings);
    }

    public static DynamicProblemDto Problem(string code, string property) => new(code, Messages[code], property);

    /// <summary>The errors of a check as the answer of a request: the code of the first, and every message under its property.</summary>
    public static Error ToError(IReadOnlyList<DynamicProblemDto> errors) => new(
        errors[0].Code, errors[0].Message, ErrorKind.Validation,
        errors.GroupBy(e => e.Name ?? "", StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.Select(e => e.Message).Distinct().ToArray(), StringComparer.Ordinal));

    /// <summary>The code of the rule <paramref name="value"/> breaks (range, length, choice, form, pattern); null when it keeps them.</summary>
    internal static string? Broken(DynamicPropertyDefinition property, object value)
    {
        switch (value)
        {
            case decimal or long:
                var number = Convert.ToDecimal(value, CultureInfo.InvariantCulture);
                return number < property.Min || number > property.Max ? Range : null;
            case string text:
                // the column's length also when the property names none: the database would refuse the longer text with an error of its own
                var longest = Math.Min(property.MaxLength ?? int.MaxValue, DynamicClrTypes.Length(property.Type) ?? int.MaxValue);
                return text.Length > longest ? Length
                    : property.Type == DynamicPropertyType.Choice && property.Choices?.Any(c => c.Value == text) != true ? Choice
                    : !Formed(property.Type, text) || (property.Pattern is { } pattern && !Matches(pattern, text)) ? Pattern
                    : null;
            default:
                return null;
        }
    }

    // what the type itself says about a text: an address someone can write to, a link someone can open, a number someone can dial
    private static bool Formed(DynamicPropertyType type, string text) => type switch
    {
        DynamicPropertyType.Email => System.Net.Mail.MailAddress.TryCreate(text, out var address) && address.Address == text && address.Host.Contains('.', StringComparison.Ordinal),
        DynamicPropertyType.Url => Uri.TryCreate(text, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https",
        DynamicPropertyType.Phone => text.Count(char.IsAsciiDigit) >= 3 && text.TrimStart('+').All(c => char.IsAsciiDigit(c) || c is ' ' or '-' or '.' or '/' or '(' or ')'),
        _ => true,
    };

    private static bool Matches(string pattern, string text)
    {
        try
        {
            return Regex.IsMatch(text, pattern, RegexOptions.CultureInvariant, MatchTime);
        }
        catch (Exception e) when (e is RegexMatchTimeoutException or ArgumentException)
        {
            return false;
        }
    }
}
