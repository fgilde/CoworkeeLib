namespace Coworkee.Formulas;

/// <summary>Evaluates a read formula against a context. Null goes through arithmetic and ordering as null; <c>=</c> and <c>!=</c> compare it as a value.</summary>
internal sealed class Evaluator(IFormulaContext context)
{
    public IFormulaContext Context => context;

    public object? Evaluate(Node node, FormulaScope scope) => node switch
    {
        Literal literal => literal.Value,
        PathNode path => Values.Normalize(context.Value(path.Path, scope)),
        ChildrenNode children => Values.Normalize(context.Children(children.Set, children.Member, scope)),
        Unary unary => Unary(unary, scope),
        Binary binary => Binary(binary, scope),
        Call call => Functions.Invoke(this, call, scope),
        _ => throw new InvalidOperationException($"Unknown node {node.GetType().Name}."),
    };

    private object? Unary(Unary unary, FormulaScope scope)
    {
        var value = Evaluate(unary.Operand, scope);
        return unary.Operator == "not"
            ? value is null ? null : !Values.Condition(value)
            : Values.Number(value, "-") is { } number ? -number : null;
    }

    private object? Binary(Binary binary, FormulaScope scope)
    {
        switch (binary.Operator)
        {
            case "and":
                // the right side only when it can change the result
                return Values.Condition(Evaluate(binary.Left, scope)) && Values.Condition(Evaluate(binary.Right, scope));
            case "or":
                return Values.Condition(Evaluate(binary.Left, scope)) || Values.Condition(Evaluate(binary.Right, scope));
        }

        var (left, right) = (Evaluate(binary.Left, scope), Evaluate(binary.Right, scope));
        switch (binary.Operator)
        {
            case "&":
                return Values.Text(left) + Values.Text(right);
            case "=":
                return left is null || right is null ? left is null && right is null : Values.Compare(left, right) == 0;
            case "!=":
                return left is null || right is null ? !(left is null && right is null) : Values.Compare(left, right) != 0;
        }

        if (left is null || right is null)
        {
            // checked all the same: a text where a number belongs is wrong whether the other side has a value or not
            _ = Kind(left ?? right, binary.Operator);
            return null;
        }

        return binary.Operator switch
        {
            "<" => Values.Compare(left, right) < 0,
            "<=" => Values.Compare(left, right) <= 0,
            ">" => Values.Compare(left, right) > 0,
            ">=" => Values.Compare(left, right) >= 0,
            _ => Arithmetic(binary.Operator, left, right),
        };
    }

    private static object? Kind(object? value, string op) =>
        op is "<" or "<=" or ">" or ">=" || value is decimal or DateOnly or DateTimeOffset || (op == "+" && value is string)
            ? value
            : throw Values.Mismatch($"'{op}' does not work with '{Functions.Describe(value)}'.");

    private static object Arithmetic(string op, object left, object right) => (op, left, right) switch
    {
        ("+", decimal a, decimal b) => Values.Checked(() => a + b),
        ("-", decimal a, decimal b) => Values.Checked(() => a - b),
        ("*", decimal a, decimal b) => Values.Checked(() => a * b),
        ("/", decimal a, decimal b) => b == 0 ? throw new FormulaException(FormulaErrorKind.DivisionByZero, "Division by zero.") : Values.Checked(() => a / b),
        ("%", decimal a, decimal b) => b == 0 ? throw new FormulaException(FormulaErrorKind.DivisionByZero, "Division by zero.") : a % b,
        // two texts: what everybody tries first; & does the same and also takes numbers
        ("+", string a, string b) => a + b,
        ("+", DateOnly a, decimal b) => Values.AddDays(a, b),
        ("+", decimal a, DateOnly b) => Values.AddDays(b, a),
        ("-", DateOnly a, decimal b) => Values.AddDays(a, -b),
        ("-", DateOnly a, DateOnly b) => (decimal)(a.DayNumber - b.DayNumber),
        ("+", DateTimeOffset a, decimal b) => Values.Checked(() => a.AddDays((double)b)),
        ("-", DateTimeOffset a, decimal b) => Values.Checked(() => a.AddDays((double)-b)),
        ("-", DateTimeOffset a, DateTimeOffset b) => Values.Checked(() => (decimal)(a - b).TotalDays),
        _ => throw Values.Mismatch($"'{Functions.Describe(left)}' {op} '{Functions.Describe(right)}' does not work."),
    };
}
