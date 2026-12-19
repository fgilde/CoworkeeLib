namespace Coworkee.Formulas;

/// <summary>
/// A formula read once and evaluated as often as needed. The language: numbers (<c>1.5</c>), texts (<c>"a"</c> or <c>'a'</c>, a quote written
/// twice inside), <c>true</c>, <c>false</c>, <c>null</c>, paths in braces (<c>{Amount}</c>, <c>{Customer.Name}</c>, <c>{owner.Start}</c>,
/// <c>{Country.VatRate}</c>), <c>+ - * / %</c>, <c>&amp;</c> (joins texts), <c>= != &lt; &lt;= &gt; &gt;=</c>, <c>and or not</c>, brackets and the
/// functions <c>if</c>, <c>coalesce</c>, <c>min</c>, <c>max</c>, <c>sum</c>, <c>avg</c>, <c>count</c>, <c>abs</c>, <c>round</c>, <c>floor</c>,
/// <c>ceiling</c>, <c>today</c>, <c>date</c>, <c>year</c>, <c>month</c>, <c>day</c>, <c>addDays</c>, <c>addMonths</c>, <c>days</c>, <c>months</c>,
/// <c>len</c>, <c>upper</c>, <c>lower</c>, <c>text</c>, <c>const("Name")</c>, <c>children("Set").Member</c> and <c>on(date, formula)</c>.
/// </summary>
public sealed class Formula
{
    private readonly Node _root;

    private Formula(string text, Node root)
    {
        (Text, _root) = (text, root);
        var paths = new List<FormulaPath>();
        var constants = new List<string>();
        var children = new List<(string, string?)>();
        Walk(root, paths, constants, children);
        (Paths, Constants, Children) = (paths.Distinct().ToList(), constants.Distinct(StringComparer.OrdinalIgnoreCase).ToList(), children.Distinct().ToList());
    }

    public string Text { get; }

    /// <summary>Every path the formula reads.</summary>
    public IReadOnlyList<FormulaPath> Paths { get; }

    /// <summary>The names of the constants it reads.</summary>
    public IReadOnlyList<string> Constants { get; }

    /// <summary>The sets of <c>children(...)</c> it reads, each with the member (null: the records are counted).</summary>
    public IReadOnlyList<(string Set, string? Member)> Children { get; }

    /// <summary>The properties of the record itself it reads: the first name of each path that does not start at the owner.</summary>
    public IReadOnlyCollection<string> Properties => [.. Paths.Select(p => p.Property).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase)];

    /// <summary>Whether the formula reads the record this one belongs to.</summary>
    public bool ReadsOwner => Paths.Any(p => p.IsOwner);

    /// <exception cref="FormulaException">The text is no formula (<see cref="FormulaErrorKind.Syntax"/>) or calls a function wrongly.</exception>
    public static Formula Parse(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return new(text, FormulaParser.Parse(text));
    }

    /// <summary>Reads the text, or answers what is wrong with it; never throws for a wrong formula.</summary>
    public static bool TryParse(string text, out Formula? formula, out FormulaException? error)
    {
        try
        {
            (formula, error) = (Parse(text), null);
            return true;
        }
        catch (FormulaException e)
        {
            (formula, error) = (null, e);
            return false;
        }
    }

    /// <summary>The value of the formula: a <see cref="decimal"/>, <see cref="string"/>, <see cref="bool"/>, <see cref="DateOnly"/>, <see cref="DateTimeOffset"/> or null.</summary>
    /// <exception cref="FormulaException">The values do not fit together, a division by zero, or the context does not know a name.</exception>
    public object? Evaluate(IFormulaContext context, FormulaScope scope)
    {
        var value = new Evaluator(context).Evaluate(_root, scope);
        return value is IReadOnlyList<object?> ? throw Values.Mismatch("The formula gives a list; sum, count, min or max make one value of it.") : value;
    }

    public override string ToString() => Text;

    private static void Walk(Node node, List<FormulaPath> paths, List<string> constants, List<(string, string?)> children)
    {
        switch (node)
        {
            case PathNode path:
                paths.Add(path.Path);
                break;
            case ChildrenNode set:
                children.Add((set.Set, set.Member));
                break;
            case Unary unary:
                Walk(unary.Operand, paths, constants, children);
                break;
            case Binary binary:
                Walk(binary.Left, paths, constants, children);
                Walk(binary.Right, paths, constants, children);
                break;
            case Call call:
                if (call.Name == "const")
                {
                    constants.Add((string)((Literal)call.Arguments[0]).Value!);
                }

                foreach (var argument in call.Arguments)
                {
                    Walk(argument, paths, constants, children);
                }

                break;
        }
    }
}

/// <summary>The order formulas of one record are computed in: each after those it reads.</summary>
public static class FormulaOrder
{
    /// <param name="reads">Per computed property (by name, without regard to case) the properties of the record its formula reads; others are values.</param>
    /// <returns>The computed properties, each after the computed ones it reads.</returns>
    /// <exception cref="FormulaException">Of <see cref="FormulaErrorKind.Cycle"/>: formulas read each other; the message names them.</exception>
    public static IReadOnlyList<string> Sort(IReadOnlyDictionary<string, IReadOnlyCollection<string>> reads)
    {
        var computed = new Dictionary<string, IReadOnlyCollection<string>>(reads, StringComparer.OrdinalIgnoreCase);
        var order = new List<string>();
        var state = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        var path = new Stack<string>();

        void Visit(string name)
        {
            if (state.TryGetValue(name, out var done))
            {
                if (!done)
                {
                    var circle = path.Reverse().SkipWhile(n => !n.Equals(name, StringComparison.OrdinalIgnoreCase)).Append(name);
                    throw new FormulaException(FormulaErrorKind.Cycle, $"The formulas read each other: {string.Join(" -> ", circle)}.");
                }

                return;
            }

            state[name] = false;
            path.Push(name);
            foreach (var read in computed[name].Where(computed.ContainsKey))
            {
                // by the name the property has, not as the formula wrote it
                Visit(computed.Keys.First(key => key.Equals(read, StringComparison.OrdinalIgnoreCase)));
            }

            path.Pop();
            state[name] = true;
            order.Add(name);
        }

        foreach (var name in computed.Keys)
        {
            Visit(name);
        }

        return order;
    }
}
