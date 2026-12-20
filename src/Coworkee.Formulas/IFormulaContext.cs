namespace Coworkee.Formulas;

/// <summary>
/// When a formula is evaluated. <paramref name="Today"/>: the day of the computation (<c>today()</c>). <paramref name="At"/>: the day values with a
/// period are taken for (attributes of a value list, constants): the month of a time series cell, the date of <c>on(date, ...)</c>, else today.
/// <paramref name="Monthly"/>: the formula computes one month of a time series; another time series then gives the value of that month.
/// </summary>
public readonly record struct FormulaScope(DateOnly Today, DateOnly At, bool Monthly = false)
{
    public static FormulaScope On(DateOnly today) => new(today, today);
}

/// <summary>
/// What a formula reads. Answers are values of the language: <see cref="decimal"/>, <see cref="string"/>, <see cref="bool"/>, <see cref="DateOnly"/>,
/// <see cref="DateTimeOffset"/>, a list of those, or null; other numbers, <see cref="DateTime"/> and <see cref="Guid"/> are converted. Something it
/// does not know is a <see cref="FormulaException"/> of <see cref="FormulaErrorKind.UnknownName"/>.
/// </summary>
public interface IFormulaContext
{
    /// <summary>The value of a path: <c>{Amount}</c>, <c>{Customer.Name}</c>, <c>{owner.Period}</c>, <c>{Country.VatRate}</c>.</summary>
    object? Value(FormulaPath path, FormulaScope scope);

    /// <summary>The value of a constant at <paramref name="at"/>.</summary>
    object? Constant(string name, DateOnly at);

    /// <summary>
    /// The records of <paramref name="set"/> that belong to the record: per record the value of <paramref name="member"/>, or with no member one
    /// non-null item per record (for <c>count</c>).
    /// </summary>
    IReadOnlyList<object?> Children(string set, string? member, FormulaScope scope);
}

/// <summary>A path between braces, split at its dots: <c>{owner.Customer.Name}</c> is <c>owner</c>, <c>Customer</c>, <c>Name</c>.</summary>
public sealed record FormulaPath(IReadOnlyList<string> Segments)
{
    public const string Owner = "owner";

    /// <summary>The path as it is written, without braces.</summary>
    public string Text => string.Join('.', Segments);

    /// <summary>The path starts at the record this one belongs to.</summary>
    public bool IsOwner => string.Equals(Segments[0], Owner, StringComparison.OrdinalIgnoreCase);

    /// <summary>The property of the record itself the path starts with; null for a path that starts at the owner.</summary>
    public string? Property => IsOwner ? null : Segments[0];

    public bool Equals(FormulaPath? other) => other is not null && Text.Equals(other.Text, StringComparison.OrdinalIgnoreCase);

    public override int GetHashCode() => StringComparer.OrdinalIgnoreCase.GetHashCode(Text);
}
