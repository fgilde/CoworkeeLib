using System.Collections;
using System.Globalization;

namespace Coworkee.Formulas;

/// <summary>The values of the language and how they combine.</summary>
public static class Values
{
    /// <summary>
    /// A value of the language from what a context answered: whole and floating numbers become <see cref="decimal"/>, a <see cref="DateTime"/> a
    /// <see cref="DateTimeOffset"/> (UTC when it has no zone), a <see cref="Guid"/> its text, a list a list of such values.
    /// </summary>
    /// <exception cref="FormulaException">A value the language has no type for.</exception>
    public static object? Normalize(object? value) => value switch
    {
        null or decimal or string or bool or DateOnly or DateTimeOffset => value,
        int or long or short or byte or uint or ulong or ushort or sbyte => Convert.ToDecimal(value, CultureInfo.InvariantCulture),
        double or float => Checked(() => Convert.ToDecimal(value, CultureInfo.InvariantCulture)),
        DateTime time => new DateTimeOffset(time.Kind == DateTimeKind.Unspecified ? DateTime.SpecifyKind(time, DateTimeKind.Utc) : time),
        Guid id => id.ToString(),
        IEnumerable list => list.Cast<object?>().Select(Normalize).ToList(),
        _ => throw Mismatch($"A {value.GetType().Name} is no value of a formula."),
    };

    /// <summary>A value as text: numbers without trailing zeros and dates in ISO form, both culture-free.</summary>
    public static string Text(object? value) => value switch
    {
        null => string.Empty,
        string text => text,
        decimal number => (number / 1.000000000000000000000000000000000m).ToString(CultureInfo.InvariantCulture),
        bool flag => flag ? "true" : "false",
        DateOnly date => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        DateTimeOffset moment => moment.ToString("O", CultureInfo.InvariantCulture),
        _ => throw Mismatch("A list is no text."),
    };

    internal static decimal? Number(object? value, string where) => value switch
    {
        null => null,
        decimal number => number,
        _ => throw Mismatch($"{where} needs a number, not '{Functions.Describe(value)}'."),
    };

    internal static DateOnly? Date(object? value, string where) => value switch
    {
        null => null,
        DateOnly date => date,
        DateTimeOffset moment => DateOnly.FromDateTime(moment.UtcDateTime),
        string text when DateOnly.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed) => parsed,
        _ => throw Mismatch($"{where} needs a date, not '{Functions.Describe(value)}'."),
    };

    /// <summary>A condition: true or false; null counts as false.</summary>
    internal static bool Condition(object? value) => value switch
    {
        null => false,
        bool flag => flag,
        _ => throw Mismatch($"A condition is true or false, not '{Functions.Describe(value)}'."),
    };

    internal static void Flatten(object? value, List<object?> into)
    {
        if (value is IReadOnlyList<object?> list)
        {
            into.AddRange(list);
        }
        else
        {
            into.Add(value);
        }
    }

    /// <summary>The order of two values of one kind (numbers, texts, dates, moments; a date counts as the start of its day in UTC).</summary>
    internal static int Compare(object? left, object? right) => (left, right) switch
    {
        (decimal a, decimal b) => a.CompareTo(b),
        (string a, string b) => string.CompareOrdinal(a, b),
        (bool a, bool b) => a.CompareTo(b),
        (DateOnly a, DateOnly b) => a.CompareTo(b),
        (DateTimeOffset a, DateTimeOffset b) => a.CompareTo(b),
        (DateOnly a, DateTimeOffset b) => Moment(a).CompareTo(b),
        (DateTimeOffset a, DateOnly b) => a.CompareTo(Moment(b)),
        _ => throw Mismatch($"'{Functions.Describe(left)}' and '{Functions.Describe(right)}' cannot be compared."),
    };

    internal static DateOnly AddDays(DateOnly date, decimal days) => Checked(() => date.AddDays(Whole(days)));

    internal static int Whole(decimal number) =>
        number == decimal.Truncate(number) && number is >= int.MinValue and <= int.MaxValue ? (int)number : throw Mismatch($"{Functions.Describe(number)} is no whole number.");

    internal static T Checked<T>(Func<T> compute)
    {
        try
        {
            return compute();
        }
        catch (Exception e) when (e is OverflowException or ArgumentOutOfRangeException)
        {
            throw new FormulaException(FormulaErrorKind.Overflow, "The result is too large or no date of the calendar.");
        }
    }

    internal static FormulaException Mismatch(string message) => new(FormulaErrorKind.Type, message);

    private static DateTimeOffset Moment(DateOnly date) => new(date.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
}
