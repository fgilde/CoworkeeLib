namespace Coworkee.Formulas;

/// <summary>What is wrong with a formula or with its evaluation.</summary>
public enum FormulaErrorKind
{
    /// <summary>The text is no formula: an unexpected character or word, a missing bracket.</summary>
    Syntax,

    /// <summary>A function that does not exist, or a function with too few or too many arguments.</summary>
    Function,

    /// <summary>A path, a constant or a set the context does not know.</summary>
    UnknownName,

    /// <summary>Values that do not fit together: a text times a number, a date where a number belongs.</summary>
    Type,

    DivisionByZero,

    /// <summary>A number too large for a decimal, or a date outside the calendar.</summary>
    Overflow,

    /// <summary>Formulas that need each other's values.</summary>
    Cycle,
}

/// <summary>A formula that cannot be read or evaluated. <see cref="Position"/>: where in the text, when the parser found it.</summary>
public sealed class FormulaException(FormulaErrorKind kind, string message, int? position = null) : Exception(message)
{
    public FormulaErrorKind Kind => kind;

    public int? Position => position;

    /// <summary>One English text per kind, the same for every formula: what a record shows at its property (and the key of its translation).</summary>
    public string Text => TextOf(kind);

    public static string TextOf(FormulaErrorKind kind) => kind switch
    {
        FormulaErrorKind.Syntax => "The formula cannot be read.",
        FormulaErrorKind.Function => "The formula uses a function that does not exist or gives it the wrong number of values.",
        FormulaErrorKind.UnknownName => "The formula names something that does not exist.",
        FormulaErrorKind.Type => "The formula combines values that do not fit together.",
        FormulaErrorKind.DivisionByZero => "The formula divides by zero.",
        FormulaErrorKind.Overflow => "The formula gives a number or date that is too large.",
        _ => "The formula needs its own value.",
    };
}
