using System.Globalization;
using System.Text;

namespace Coworkee.Formulas;

internal abstract record Node(int Position);

internal sealed record Literal(object? Value, int Position) : Node(Position);

internal sealed record PathNode(FormulaPath Path, int Position) : Node(Position);

internal sealed record Unary(string Operator, Node Operand, int Position) : Node(Position);

internal sealed record Binary(string Operator, Node Left, Node Right, int Position) : Node(Position);

internal sealed record Call(string Name, IReadOnlyList<Node> Arguments, int Position) : Node(Position);

/// <summary><c>children("Set")</c> or <c>children("Set").Member</c>.</summary>
internal sealed record ChildrenNode(string Set, string? Member, int Position) : Node(Position);

/// <summary>A recursive descent parser of the language (see <see cref="Formula"/>); every error names its position.</summary>
internal sealed class FormulaParser
{
    // a formula is an administrator's: deep enough for anything real, flat enough that no text can exhaust the stack
    private const int MaxDepth = 64;

    /// <summary>The most operators of a formula: a chain of them is evaluated recursively, so its length is the evaluator's stack depth.</summary>
    public const int MaxOperators = 256;

    private int _operators;

    private readonly string _text;
    private int _at;
    private int _depth;

    private FormulaParser(string text) => _text = text;

    /// <summary>The longest formula: a terms chain this long still evaluates far from the end of the stack, also in the browser.</summary>
    public const int MaxLength = 4000;

    public static Node Parse(string text)
    {
        if (text.Length > MaxLength)
        {
            throw new FormulaException(FormulaErrorKind.Syntax, $"A formula has {MaxLength} characters at most.", MaxLength);
        }

        var parser = new FormulaParser(text);
        var node = parser.Expression();
        parser.Space();
        return parser._at < text.Length ? throw parser.Error($"Unexpected '{text[parser._at]}'.") : node;
    }

    private Node Expression()
    {
        if (++_depth > MaxDepth)
        {
            throw Error("The formula is nested too deeply.");
        }

        try
        {
            return Or();
        }
        finally
        {
            _depth--;
        }
    }

    private Node Or() => Chain(And, "or", "||");

    private Node And() => Chain(Not, "and", "&&");

    private Node Not()
    {
        var at = Space();
        if (Word("not") || (!Peek("!=") && Symbol("!")))
        {
            return Deeper(() => new Unary("not", Not(), at));
        }

        return Compare();
    }

    private Node Compare()
    {
        var left = Concat();
        var at = Space();
        foreach (var op in new[] { "==", "!=", "<>", "<=", ">=", "=", "<", ">" })
        {
            if (Symbol(op))
            {
                var normal = op switch { "==" => "=", "<>" => "!=", _ => op };
                return new Binary(normal, left, Concat(), at);
            }
        }

        return left;
    }

    private Node Concat() => Chain(Add, "&");

    private Node Add() => Chain(Multiply, "+", "-");

    private Node Multiply() => Chain(Negate, "*", "/", "%");

    private Node Negate()
    {
        var at = Space();
        return Symbol("-") ? Deeper(() => new Unary("-", Negate(), at)) : Postfix();
    }

    private Node Postfix()
    {
        var node = Primary();
        var at = Space();
        if (!Peek("."))
        {
            return node;
        }

        if (node is not ChildrenNode { Member: null } children)
        {
            throw Error("Only children(...) has members after a dot.", at);
        }

        _at++;
        Space();
        return children with { Member = Name() ?? throw Error("A name follows the dot.") };
    }

    private Node Primary()
    {
        var at = Space();
        if (_at >= _text.Length)
        {
            throw Error("The formula ends where a value is expected.");
        }

        var c = _text[_at];
        if (char.IsAsciiDigit(c))
        {
            return Number(at);
        }

        if (c is '"' or '\'')
        {
            return new Literal(Text(c), at);
        }

        if (c == '{')
        {
            return Path(at);
        }

        if (c == '(')
        {
            _at++;
            var inner = Expression();
            Space();
            return Symbol(")") ? inner : throw Error("A ')' is missing.");
        }

        var name = Name() ?? throw Error($"Unexpected '{c}'.");
        switch (name.ToLowerInvariant())
        {
            case "true":
                return new Literal(true, at);
            case "false":
                return new Literal(false, at);
            case "null":
                return new Literal(null, at);
        }

        Space();
        if (!Symbol("("))
        {
            throw Error($"'{name}' is no value: a property is written in braces, {{{name}}}, and a function with brackets.", at);
        }

        var arguments = new List<Node>();
        Space();
        if (!Symbol(")"))
        {
            do
            {
                arguments.Add(Expression());
                Space();
            }
            while (Symbol(","));

            if (!Symbol(")"))
            {
                throw Error("A ')' or ',' is missing.");
            }
        }

        return Functions.Check(name, arguments, at);
    }

    private Literal Number(int at)
    {
        var start = _at;
        while (_at < _text.Length && char.IsAsciiDigit(_text[_at]))
        {
            _at++;
        }

        if (_at + 1 < _text.Length && _text[_at] == '.' && char.IsAsciiDigit(_text[_at + 1]))
        {
            _at++;
            while (_at < _text.Length && char.IsAsciiDigit(_text[_at]))
            {
                _at++;
            }
        }

        return decimal.TryParse(_text.AsSpan(start, _at - start), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var number)
            ? new Literal(number, at)
            : throw new FormulaException(FormulaErrorKind.Overflow, "The number is too large.", at);
    }

    // a quote inside is written twice: "say ""hi"""
    private string Text(char quote)
    {
        var start = _at++;
        var text = new StringBuilder();
        while (_at < _text.Length)
        {
            if (_text[_at] == quote)
            {
                if (_at + 1 < _text.Length && _text[_at + 1] == quote)
                {
                    text.Append(quote);
                    _at += 2;
                    continue;
                }

                _at++;
                return text.ToString();
            }

            text.Append(_text[_at++]);
        }

        throw Error("A text is not closed.", start);
    }

    private PathNode Path(int at)
    {
        var end = _text.IndexOf('}', _at);
        if (end < 0)
        {
            throw Error("A '}' is missing.", at);
        }

        var segments = _text[(_at + 1)..end].Split('.', StringSplitOptions.TrimEntries);
        if (segments.Any(s => s.Length == 0 || !char.IsAsciiLetter(s[0]) || !s.All(char.IsAsciiLetterOrDigit)))
        {
            throw Error("A path is names of letters and digits, separated by dots: {Customer.Name}.", at);
        }

        _at = end + 1;
        return new PathNode(new FormulaPath(segments), at);
    }

    private string? Name()
    {
        var start = _at;
        while (_at < _text.Length && (char.IsAsciiLetterOrDigit(_text[_at]) || _text[_at] == '_') && (_at > start || char.IsAsciiLetter(_text[_at])))
        {
            _at++;
        }

        return _at > start ? _text[start.._at] : null;
    }

    // left to right, in a loop: a long sum does not nest the parser
    private Node Chain(Func<Node> next, params string[] operators)
    {
        var left = next();
        while (true)
        {
            var at = Space();
            string? op = null;
            foreach (var candidate in operators)
            {
                // "&" joins texts, "&&" is "and"
                if (char.IsAsciiLetter(candidate[0]) ? Word(candidate) : !(candidate == "&" && Peek("&&")) && Symbol(candidate))
                {
                    op = candidate;
                    break;
                }
            }

            if (op is null)
            {
                return left;
            }

            if (++_operators > MaxOperators)
            {
                throw Error($"A formula has {MaxOperators} operators at most.");
            }

            left = new Binary(op switch { "||" => "or", "&&" => "and", _ => op }, left, next(), at);
        }
    }

    private T Deeper<T>(Func<T> parse)
    {
        if (++_depth > MaxDepth)
        {
            throw Error("The formula is nested too deeply.");
        }

        try
        {
            return parse();
        }
        finally
        {
            _depth--;
        }
    }

    private int Space()
    {
        while (_at < _text.Length && char.IsWhiteSpace(_text[_at]))
        {
            _at++;
        }

        return _at;
    }

    private bool Peek(string symbol) => string.CompareOrdinal(_text, _at, symbol, 0, symbol.Length) == 0;

    private bool Symbol(string symbol)
    {
        if (!Peek(symbol))
        {
            return false;
        }

        _at += symbol.Length;
        return true;
    }

    // a word only when no letter or digit follows: "order" is no "or"
    private bool Word(string word)
    {
        if (_at + word.Length > _text.Length || string.Compare(_text, _at, word, 0, word.Length, StringComparison.OrdinalIgnoreCase) != 0
            || (_at + word.Length < _text.Length && (char.IsAsciiLetterOrDigit(_text[_at + word.Length]) || _text[_at + word.Length] == '_')))
        {
            return false;
        }

        _at += word.Length;
        return true;
    }

    private FormulaException Error(string message, int? at = null) => new(FormulaErrorKind.Syntax, message, at ?? _at);
}
