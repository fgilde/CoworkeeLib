using System.Globalization;

namespace Coworkee.Formulas;

/// <summary>The functions of the language: their number of arguments, checked when the formula is read, and what they do.</summary>
internal static class Functions
{
    private const int Any = int.MaxValue;

    private static readonly Dictionary<string, (int Min, int Max)> Arity = new(StringComparer.OrdinalIgnoreCase)
    {
        ["if"] = (2, 3), ["coalesce"] = (1, Any), ["min"] = (1, Any), ["max"] = (1, Any), ["sum"] = (1, Any), ["avg"] = (1, Any), ["count"] = (1, Any),
        ["abs"] = (1, 1), ["round"] = (1, 2), ["floor"] = (1, 1), ["ceiling"] = (1, 1),
        ["today"] = (0, 0), ["date"] = (1, 3), ["year"] = (1, 1), ["month"] = (1, 1), ["day"] = (1, 1), ["addDays"] = (2, 2), ["addMonths"] = (2, 2),
        ["days"] = (2, 2), ["months"] = (2, 2),
        ["len"] = (1, 1), ["upper"] = (1, 1), ["lower"] = (1, 1), ["text"] = (1, 1),
        ["const"] = (1, 2), ["children"] = (1, 1), ["on"] = (2, 2),
    };

    /// <summary>The names of all functions, for help texts.</summary>
    public static IEnumerable<string> Names => Arity.Keys;

    /// <summary>A call as the parser read it, or what is wrong with it: an unknown function, a wrong number of arguments, a name that is no text.</summary>
    public static Node Check(string name, IReadOnlyList<Node> arguments, int at)
    {
        if (!Arity.TryGetValue(name, out var arity))
        {
            throw new FormulaException(FormulaErrorKind.Function, $"There is no function '{name}'. There are: {string.Join(", ", Arity.Keys)}.", at);
        }

        if (arguments.Count < arity.Min || arguments.Count > arity.Max)
        {
            var count = arity.Min == arity.Max ? $"{arity.Min}" : arity.Max == Any ? $"{arity.Min} or more" : $"{arity.Min} to {arity.Max}";
            throw new FormulaException(FormulaErrorKind.Function, $"'{name}' takes {count} values, not {arguments.Count}.", at);
        }

        // what const and children name is known before anything is evaluated: the schema is checked against it when it is published
        if (name.Equals("const", StringComparison.OrdinalIgnoreCase) || name.Equals("children", StringComparison.OrdinalIgnoreCase))
        {
            if (arguments[0] is not Literal { Value: string { Length: > 0 } named })
            {
                throw new FormulaException(FormulaErrorKind.Syntax, $"'{name}' takes the name as a text in quotes: {name}(\"Name\").", at);
            }

            if (name.Equals("children", StringComparison.OrdinalIgnoreCase))
            {
                return new ChildrenNode(named, null, at);
            }
        }

        return new Call(name.ToLowerInvariant() switch { "adddays" => "addDays", "addmonths" => "addMonths", var lower => lower }, arguments, at);
    }

    public static object? Invoke(Evaluator evaluator, Call call, FormulaScope scope)
    {
        object? Arg(int index) => evaluator.Evaluate(call.Arguments[index], scope);
        decimal? Number(int index) => Values.Number(Arg(index), call.Name);
        DateOnly? Day(int index) => Values.Date(Arg(index), call.Name);

        switch (call.Name)
        {
            case "if":
                var condition = Values.Condition(Arg(0));
                return condition ? Arg(1) : call.Arguments.Count > 2 ? Arg(2) : null;
            case "coalesce":
                for (var i = 0; i < call.Arguments.Count; i++)
                {
                    if (Arg(i) is { } value)
                    {
                        return value;
                    }
                }

                return null;
            case "on":
                return Day(0) is { } at ? evaluator.Evaluate(call.Arguments[1], scope with { At = at }) : null;
            case "const":
                var name = (string)((Literal)call.Arguments[0]).Value!;
                var day = call.Arguments.Count > 1 ? Day(1) : scope.At;
                return day is { } when ? Values.Normalize(evaluator.Context.Constant(name, when)) : null;
            case "today":
                return scope.Today;
        }

        if (call.Name is "min" or "max" or "sum" or "avg" or "count")
        {
            var all = new List<object?>();
            for (var i = 0; i < call.Arguments.Count; i++)
            {
                Values.Flatten(Arg(i), all);
            }

            return Aggregate(call.Name, [.. all.Where(v => v is not null)]);
        }

        switch (call.Name)
        {
            case "abs":
                return Number(0) is { } a ? Math.Abs(a) : null;
            case "round":
                var digits = call.Arguments.Count > 1 ? Number(1) : 0;
                return Number(0) is { } r && digits is { } d
                    ? d is >= 0 and <= 28 && d == decimal.Truncate(d) ? Math.Round(r, (int)d, MidpointRounding.AwayFromZero) : throw Values.Mismatch("round takes 0 to 28 digits.")
                    : null;
            case "floor":
                return Number(0) is { } f ? Math.Floor(f) : null;
            case "ceiling":
                return Number(0) is { } c ? Math.Ceiling(c) : null;
            case "date":
                return call.Arguments.Count == 3 ? Make(Number(0), Number(1), Number(2)) : call.Arguments.Count == 1 ? Day(0) : throw Values.Mismatch("date takes a date, or year, month and day.");
            case "year":
                return (decimal?)Day(0)?.Year;
            case "month":
                return (decimal?)Day(0)?.Month;
            case "day":
                return (decimal?)Day(0)?.Day;
            case "addDays":
                return Day(0) is { } from && Number(1) is { } n ? Values.AddDays(from, n) : null;
            case "addMonths":
                return Day(0) is { } start && Number(1) is { } m ? Values.Checked(() => start.AddMonths(Values.Whole(m))) : null;
            case "days":
                return Day(0) is { } first && Day(1) is { } second ? (decimal)(second.DayNumber - first.DayNumber) : null;
            case "months":
                return Day(0) is { } begin && Day(1) is { } end ? Months(begin, end) : null;
            case "len":
                return Arg(0) is { } any ? (decimal)Values.Text(any).Length : null;
            case "upper":
                return Arg(0) is { } u ? Values.Text(u).ToUpperInvariant() : null;
            case "lower":
                return Arg(0) is { } l ? Values.Text(l).ToLowerInvariant() : null;
            default:
                // text
                return Arg(0) is { } t ? Values.Text(t) : null;
        }
    }

    private static object? Aggregate(string name, List<object?> values)
    {
        if (name == "count")
        {
            return (decimal)values.Count;
        }

        if (name is "sum" or "avg")
        {
            var numbers = values.Select(v => Values.Number(v, name)!.Value).ToList();
            return name == "sum" ? Values.Checked(() => numbers.Sum()) : numbers.Count == 0 ? null : Values.Checked(() => numbers.Sum() / numbers.Count);
        }

        if (values.Count == 0)
        {
            return null;
        }

        // numbers with numbers, dates with dates, texts with texts
        var best = values[0];
        foreach (var value in values.Skip(1))
        {
            var order = Values.Compare(value, best);
            if (name == "min" ? order < 0 : order > 0)
            {
                best = value;
            }
        }

        return best;
    }

    private static DateOnly? Make(decimal? year, decimal? month, decimal? day) =>
        year is { } y && month is { } m && day is { } d
            ? Values.Checked(() => new DateOnly(Values.Whole(y), Values.Whole(m), Values.Whole(d)))
            : null;

    // whole months from the first day to the second: from the 31st of January to the 28th of February is none
    private static decimal Months(DateOnly from, DateOnly to)
    {
        var months = ((to.Year - from.Year) * 12) + to.Month - from.Month;
        return to >= from ? months - (to.Day < from.Day ? 1 : 0) : months + (to.Day > from.Day ? 1 : 0);
    }

    internal static string Describe(object? value) => value switch
    {
        null => "null",
        decimal d => d.ToString(CultureInfo.InvariantCulture),
        _ => value.ToString() ?? string.Empty,
    };
}
