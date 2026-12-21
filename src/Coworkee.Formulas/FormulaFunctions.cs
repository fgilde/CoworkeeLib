namespace Coworkee.Formulas;

/// <summary>A function of the language for people: its name, how it is called and what it gives (English; the client translates).</summary>
public sealed record FormulaFunction(string Name, string Signature, string Description);

/// <summary>The functions of the language with their signatures, e.g. for the completion of a formula editor. The same names the parser takes.</summary>
public static class FormulaFunctions
{
    public static IReadOnlyList<FormulaFunction> All { get; } =
    [
        new("if", "if(condition, then, else)", "The value of then when the condition holds, else the value of else (empty without one)."),
        new("coalesce", "coalesce(value, ...)", "The first value that is not empty."),
        new("min", "min(value, ...)", "The smallest value."),
        new("max", "max(value, ...)", "The largest value."),
        new("sum", "sum(value, ...)", "The sum of the values, e.g. sum(children(\"Items\").Amount)."),
        new("avg", "avg(value, ...)", "The average of the values."),
        new("count", "count(value, ...)", "How many values there are, e.g. count(children(\"Items\"))."),
        new("abs", "abs(number)", "The number without its sign."),
        new("round", "round(number, digits)", "The number rounded to the digits (none without them)."),
        new("floor", "floor(number)", "The number rounded down."),
        new("ceiling", "ceiling(number)", "The number rounded up."),
        new("today", "today()", "The date of today."),
        new("date", "date(year, month, day)", "A date from its parts, or date(text) from a text."),
        new("year", "year(date)", "The year of the date."),
        new("month", "month(date)", "The month of the date."),
        new("day", "day(date)", "The day of the date."),
        new("addDays", "addDays(date, days)", "The date that many days later."),
        new("addMonths", "addMonths(date, months)", "The date that many months later."),
        new("days", "days(from, to)", "The days from one date to the other."),
        new("months", "months(from, to)", "The whole months from one date to the other."),
        new("len", "len(text)", "The number of characters."),
        new("upper", "upper(text)", "The text in capital letters."),
        new("lower", "lower(text)", "The text in small letters."),
        new("text", "text(value)", "The value as text."),
        new("const", "const(\"name\", date)", "The value of a constant, valid today or on the date."),
        new("children", "children(\"Set\")", "The records of a set that belong to this one; children(\"Set\").Member reads one member of each."),
        new("on", "on(date, expression)", "The expression as on that date (constants and time series)."),
    ];

    /// <summary>The function of <paramref name="name"/> (without regard to case), or null.</summary>
    public static FormulaFunction? Find(string name) => All.FirstOrDefault(f => f.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
}
