namespace Coworkee.Formulas.Tests;

/// <summary>A context of fixed values: paths by their text, constants per period, children per set.</summary>
internal sealed class FakeContext : IFormulaContext
{
    public Dictionary<string, object?> Paths { get; } = new(StringComparer.OrdinalIgnoreCase);

    public Dictionary<string, List<(DateOnly From, object? Value)>> Constants { get; } = new(StringComparer.OrdinalIgnoreCase);

    public Dictionary<string, List<Dictionary<string, object?>>> Sets { get; } = new(StringComparer.OrdinalIgnoreCase);

    public List<FormulaScope> Asked { get; } = [];

    public object? Value(FormulaPath path, FormulaScope scope)
    {
        Asked.Add(scope);
        return Paths.TryGetValue(path.Text, out var value)
            ? value is Func<FormulaScope, object?> byScope ? byScope(scope) : value
            : throw new FormulaException(FormulaErrorKind.UnknownName, $"No {path.Text}.");
    }

    public object? Constant(string name, DateOnly at) =>
        Constants.TryGetValue(name, out var periods)
            ? periods.Where(p => p.From <= at).OrderByDescending(p => p.From).Select(p => p.Value).FirstOrDefault()
            : throw new FormulaException(FormulaErrorKind.UnknownName, $"No constant {name}.");

    public IReadOnlyList<object?> Children(string set, string? member, FormulaScope scope) =>
        Sets.TryGetValue(set, out var records)
            ? [.. records.Select(r => member is null ? (object)true : r.GetValueOrDefault(member))]
            : throw new FormulaException(FormulaErrorKind.UnknownName, $"No set {set}.");
}

public sealed class ParserTests
{
    [Theory]
    [InlineData("1 + 2 * 3", 7)]
    [InlineData("(1 + 2) * 3", 9)]
    [InlineData("10 - 4 - 3", 3)]
    [InlineData("12 / 4 / 3", 1)]
    [InlineData("-2 * 3", -6)]
    [InlineData("- - 2", 2)]
    [InlineData("7 % 4", 3)]
    [InlineData("2 + 3 * 4 - 6 / 2", 11)]
    [InlineData("1.5 * 2", 3)]
    public void Arithmetic_follows_the_usual_precedence(string text, double expected) =>
        Formulas.Evaluate(text).ShouldBe((decimal)expected);

    [Theory]
    [InlineData("1 < 2 and 2 < 3", true)]
    [InlineData("1 < 2 and 3 < 2", false)]
    [InlineData("1 > 2 or 2 > 1", true)]
    [InlineData("not 1 > 2", true)]
    [InlineData("!(1 = 1)", false)]
    [InlineData("1 = 1 && 2 == 2", true)]
    [InlineData("1 > 2 || 1 <> 2", true)]
    [InlineData("1 + 1 = 2 and not false", true)]
    [InlineData("true or false and false", true)]
    [InlineData("(true or false) and false", false)]
    [InlineData("\"a\" & 1 + 1 = \"a2\"", true)]
    public void Logic_binds_weaker_than_comparison_and_and_stronger_than_or(string text, bool expected) =>
        Formulas.Evaluate(text).ShouldBe(expected);

    [Theory]
    [InlineData("\"say \"\"hi\"\"\"", "say \"hi\"")]
    [InlineData("'it''s'", "it's")]
    [InlineData("'a' & \"b\"", "ab")]
    [InlineData("\"\"", "")]
    public void Texts_are_in_either_quote_with_the_quote_written_twice_inside(string text, string expected) =>
        Formulas.Evaluate(text).ShouldBe(expected);

    [Fact]
    public void Words_need_their_whole_word_and_names_are_case_insensitive()
    {
        Formulas.Evaluate("TRUE and Not FALSE").ShouldBe(true);
        Formulas.Evaluate("NULL").ShouldBeNull();
        Formulas.Evaluate("ROUND(2.5)").ShouldBe(3m);
        // "order" is a path, never the operator "or"
        var context = new FakeContext { Paths = { ["order"] = 2m } };
        Formulas.Evaluate("{order} * 2", context).ShouldBe(4m);
    }

    [Theory]
    [InlineData("1 +", 3)]
    [InlineData("(1 + 2", 6)]
    [InlineData("1 2", 2)]
    [InlineData("\"open", 0)]
    [InlineData("{Amount", 0)]
    [InlineData("{Amount..x}", 0)]
    [InlineData("{1a}", 0)]
    [InlineData("Amount * 2", 0)]
    [InlineData("1 # 2", 2)]
    [InlineData("const({Name})", 0)]
    [InlineData("children({Set})", 0)]
    [InlineData("{A}.B", 3)]
    [InlineData("", 0)]
    public void A_text_that_is_no_formula_says_where(string text, int position)
    {
        var error = Should.Throw<FormulaException>(() => Formula.Parse(text));
        (error.Kind, error.Position).ShouldBe((FormulaErrorKind.Syntax, position));
        Formula.TryParse(text, out var formula, out var found).ShouldBeFalse();
        (formula, found!.Kind).ShouldBe((null, FormulaErrorKind.Syntax));
    }

    [Theory]
    [InlineData("nope(1)")]
    [InlineData("abs()")]
    [InlineData("abs(1, 2)")]
    [InlineData("if(true)")]
    [InlineData("today(1)")]
    public void Unknown_functions_and_wrong_numbers_of_values_are_refused_when_read(string text) =>
        Should.Throw<FormulaException>(() => Formula.Parse(text)).Kind.ShouldBe(FormulaErrorKind.Function);

    [Fact]
    public void A_formula_nested_too_deeply_or_too_long_is_refused_without_exhausting_the_stack()
    {
        Should.Throw<FormulaException>(() => Formula.Parse(new string('(', 70) + "1" + new string(')', 70))).Kind.ShouldBe(FormulaErrorKind.Syntax);
        Should.Throw<FormulaException>(() => Formula.Parse(new string('-', 200) + "1")).Kind.ShouldBe(FormulaErrorKind.Syntax);
        Should.Throw<FormulaException>(() => Formula.Parse(string.Join('+', Enumerable.Repeat("1", 2001)))).Kind.ShouldBe(FormulaErrorKind.Syntax);
        // a long flat sum is no nesting to the parser, but the evaluator recurses per operator: their number is capped
        Formulas.Evaluate(string.Join(" + ", Enumerable.Repeat("1", FormulaParser.MaxOperators + 1))).ShouldBe(FormulaParser.MaxOperators + 1m);
        Should.Throw<FormulaException>(() => Formula.Parse(string.Join(" + ", Enumerable.Repeat("1", FormulaParser.MaxOperators + 2)))).Kind.ShouldBe(FormulaErrorKind.Syntax);
        // the largest formula evaluates on a small stack (a request thread deep in the pipeline)
        object? deep = null;
        var thread = new Thread(() => deep = Formulas.Evaluate(string.Join(" * ", Enumerable.Repeat("(1 + 1 - 1)", FormulaParser.MaxOperators / 3))), 256 * 1024);
        thread.Start();
        thread.Join();
        deep.ShouldBe(1m);
    }

    [Fact]
    public void A_read_formula_names_what_it_reads()
    {
        var formula = Formula.Parse("{Amount} * const(\"Vat\") + sum(children(\"Positions\").Total) + count(children('Notes')) + {owner.Start} + {Customer.Name} + {amount}");

        formula.Paths.Select(p => p.Text).ShouldBe(["Amount", "owner.Start", "Customer.Name"]);
        formula.Properties.ShouldBe(["Amount", "Customer"], ignoreOrder: true);
        formula.Constants.ShouldBe(["Vat"]);
        formula.Children.ShouldBe([("Positions", "Total"), ("Notes", null)]);
        formula.ReadsOwner.ShouldBeTrue();
        Formula.Parse("{A}").ReadsOwner.ShouldBeFalse();
        new FormulaPath(["OWNER", "X"]).IsOwner.ShouldBeTrue();
    }
}

public sealed class EvaluatorTests
{
    private static readonly DateOnly Today = new(2026, 12, 19);

    [Fact]
    public void Paths_are_read_from_the_context_and_converted()
    {
        var context = new FakeContext
        {
            Paths = { ["Amount"] = 2.5m, ["Count"] = 4L, ["Ratio"] = 0.5d, ["Name"] = "Acme", ["Day"] = new DateTime(2026, 1, 2), ["Id"] = Guid.Empty, ["Flag"] = true },
        };

        Formulas.Evaluate("{Amount} * {Count} * {Ratio}", context).ShouldBe(5m);
        Formulas.Evaluate("{Name} & '-' & {Id}", context).ShouldBe("Acme-" + Guid.Empty);
        Formulas.Evaluate("{Day}", context).ShouldBe(new DateTimeOffset(2026, 1, 2, 0, 0, 0, TimeSpan.Zero));
        Formulas.Evaluate("if({Flag}, 'y', 'n')", context).ShouldBe("y");
        Should.Throw<FormulaException>(() => Formulas.Evaluate("{Missing}", context)).Kind.ShouldBe(FormulaErrorKind.UnknownName);
        context.Paths["Thing"] = new object();
        Should.Throw<FormulaException>(() => Formulas.Evaluate("{Thing}", context)).Kind.ShouldBe(FormulaErrorKind.Type);
    }

    [Theory]
    [InlineData("null + 1")]
    [InlineData("1 * null")]
    [InlineData("-null")]
    [InlineData("null < 1")]
    [InlineData("abs(null)")]
    [InlineData("round(null, 2)")]
    [InlineData("year(null)")]
    [InlineData("addDays(null, 1)")]
    [InlineData("not null")]
    [InlineData("on(null, 1)")]
    public void Null_goes_through_as_null(string text) => Formulas.Evaluate(text).ShouldBeNull();

    [Theory]
    [InlineData("null = null", true)]
    [InlineData("null != null", false)]
    [InlineData("null = 1", false)]
    [InlineData("1 != null", true)]
    [InlineData("if(null, 1, 2) = 2", true)]
    [InlineData("null and true", false)]
    [InlineData("null or true", true)]
    public void Equality_and_conditions_take_null_as_a_value(string text, bool expected) => Formulas.Evaluate(text).ShouldBe(expected);

    [Fact]
    public void Null_does_not_hide_a_type_error() =>
        Should.Throw<FormulaException>(() => Formulas.Evaluate("null * 'a'")).Kind.ShouldBe(FormulaErrorKind.Type);

    [Theory]
    [InlineData("1 / 0", FormulaErrorKind.DivisionByZero)]
    [InlineData("1 % 0", FormulaErrorKind.DivisionByZero)]
    [InlineData("'a' * 2", FormulaErrorKind.Type)]
    [InlineData("'a' - 'b'", FormulaErrorKind.Type)]
    [InlineData("1 < 'a'", FormulaErrorKind.Type)]
    [InlineData("1 = 'a'", FormulaErrorKind.Type)]
    [InlineData("if(1, 2, 3)", FormulaErrorKind.Type)]
    [InlineData("1 and true", FormulaErrorKind.Type)]
    [InlineData("abs('x')", FormulaErrorKind.Type)]
    [InlineData("round(1.5, 0.5)", FormulaErrorKind.Type)]
    [InlineData("addDays(date(2026, 1, 1), 1.5)", FormulaErrorKind.Type)]
    [InlineData("79228162514264337593543950335 * 2", FormulaErrorKind.Overflow)]
    [InlineData("date(2026, 13, 1)", FormulaErrorKind.Overflow)]
    [InlineData("addMonths(date(9999, 12, 1), 1)", FormulaErrorKind.Overflow)]
    [InlineData("sum(1, 'a')", FormulaErrorKind.Type)]
    [InlineData("min(1, 'a')", FormulaErrorKind.Type)]
    [InlineData("year('2026')", FormulaErrorKind.Type)]
    public void Wrong_values_are_errors_of_their_kind_and_never_a_silent_result(string text, FormulaErrorKind kind)
    {
        var error = Should.Throw<FormulaException>(() => Formulas.Evaluate(text));
        error.Kind.ShouldBe(kind);
        error.Text.ShouldBe(FormulaException.TextOf(kind));
    }

    [Theory]
    [InlineData("min(3, 1, 2)", 1)]
    [InlineData("max(3, 1, 2)", 3)]
    [InlineData("sum(1, 2, 3.5)", 6.5)]
    [InlineData("avg(1, 2, 3)", 2)]
    [InlineData("count(1, null, 3)", 2)]
    [InlineData("sum(null)", 0)]
    [InlineData("abs(-2.5)", 2.5)]
    [InlineData("round(2.345, 2)", 2.35)]
    [InlineData("round(-2.5)", -3)]
    [InlineData("floor(2.7)", 2)]
    [InlineData("ceiling(2.1)", 3)]
    [InlineData("coalesce(null, null, 4)", 4)]
    [InlineData("if(1 > 2, 1, 2)", 2)]
    [InlineData("len('abc')", 3)]
    [InlineData("12.50 & ''", 12.5)]
    public void Functions_compute_numbers(string text, double expected)
    {
        var value = Formulas.Evaluate(text);
        (value is string s ? decimal.Parse(s, System.Globalization.CultureInfo.InvariantCulture) : value).ShouldBe((decimal)expected);
    }

    [Fact]
    public void Aggregates_of_nothing_and_lazy_functions()
    {
        Formulas.Evaluate("min(null)").ShouldBeNull();
        Formulas.Evaluate("avg(null)").ShouldBeNull();
        Formulas.Evaluate("if(true, 1)").ShouldBe(1m);
        Formulas.Evaluate("if(false, 1)").ShouldBeNull();
        // the branch not taken is not evaluated, nor what comes after the first value
        Formulas.Evaluate("if(true, 1, 1 / 0)").ShouldBe(1m);
        Formulas.Evaluate("coalesce(2, 1 / 0)").ShouldBe(2m);
        Formulas.Evaluate("false and 1 / 0 = 1").ShouldBe(false);
        Formulas.Evaluate("true or 1 / 0 = 1").ShouldBe(true);
    }

    [Fact]
    public void Texts_join_and_change_case_without_culture()
    {
        Formulas.Evaluate("'a' + 'b'").ShouldBe("ab");
        Formulas.Evaluate("'n=' & 1.50 & ' ' & true & ' ' & null").ShouldBe("n=1.5 true ");
        Formulas.Evaluate("upper('istanbul') & lower('ABC')").ShouldBe("ISTANBULabc");
        Formulas.Evaluate("text(date(2026, 3, 4))").ShouldBe("2026-03-04");
        Formulas.Evaluate("'b' > 'a'").ShouldBe(true);
        Formulas.Evaluate("text(null)").ShouldBeNull();
    }

    [Fact]
    public void Dates_add_days_and_months_and_count_the_time_between()
    {
        var context = new FakeContext { Paths = { ["Start"] = new DateOnly(2026, 1, 31), ["End"] = new DateOnly(2026, 3, 1), ["At"] = new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.Zero) } };

        Formulas.Evaluate("{Start} + 1", context).ShouldBe(new DateOnly(2026, 2, 1));
        Formulas.Evaluate("1 + {Start}", context).ShouldBe(new DateOnly(2026, 2, 1));
        Formulas.Evaluate("{Start} - 31", context).ShouldBe(new DateOnly(2025, 12, 31));
        Formulas.Evaluate("{End} - {Start}", context).ShouldBe(29m);
        Formulas.Evaluate("days({Start}, {End})", context).ShouldBe(29m);
        Formulas.Evaluate("months({Start}, {End})", context).ShouldBe(1m);
        Formulas.Evaluate("months(date(2026, 1, 31), date(2026, 2, 28))", context).ShouldBe(0m);
        Formulas.Evaluate("months({End}, {Start})", context).ShouldBe(-1m);
        Formulas.Evaluate("addMonths({Start}, 1)", context).ShouldBe(new DateOnly(2026, 2, 28));
        Formulas.Evaluate("addDays({Start}, -1)", context).ShouldBe(new DateOnly(2026, 1, 30));
        Formulas.Evaluate("year({End}) * 100 + month({End}) + day({End})", context).ShouldBe(202604m);
        Formulas.Evaluate("date('2026-05-06')", context).ShouldBe(new DateOnly(2026, 5, 6));
        Formulas.Evaluate("date({At})", context).ShouldBe(new DateOnly(2026, 1, 1));
        Formulas.Evaluate("{At} + 0.5", context).ShouldBe(new DateTimeOffset(2026, 1, 2, 0, 0, 0, TimeSpan.Zero));
        Formulas.Evaluate("{At} > {Start}", context).ShouldBe(false);
        Formulas.Evaluate("{At} - ({At} - 1)", context).ShouldBe(1m);
        Formulas.Evaluate("min({End}, {Start})", context).ShouldBe(new DateOnly(2026, 1, 31));
        Formulas.Evaluate("today()", context).ShouldBe(Today);
    }

    [Fact]
    public void Constants_are_taken_for_the_evaluation_date_or_the_date_given()
    {
        var context = new FakeContext { Constants = { ["Vat"] = [(new DateOnly(2020, 1, 1), 0.19m), (new DateOnly(2027, 1, 1), 0.16m)] } };

        Formulas.Evaluate("const('Vat')", context).ShouldBe(0.19m);
        Formulas.Evaluate("const('Vat', date(2027, 1, 1))", context).ShouldBe(0.16m);
        Formulas.Evaluate("on(date(2027, 2, 1), 100 * const(\"Vat\"))", context).ShouldBe(16m);
        Formula.Parse("const('Vat')").Evaluate(context, new FormulaScope(Today, new DateOnly(2027, 1, 1))).ShouldBe(0.16m);
        Should.Throw<FormulaException>(() => Formulas.Evaluate("const('Nope')", context)).Kind.ShouldBe(FormulaErrorKind.UnknownName);
    }

    [Fact]
    public void On_sets_the_date_paths_are_read_for_and_keeps_today()
    {
        var context = new FakeContext { Paths = { ["Rate"] = (Func<FormulaScope, object?>)(scope => scope.At.Month * 1m), ["Day"] = new DateOnly(2026, 5, 9) } };

        Formulas.Evaluate("{Rate}", context).ShouldBe(12m);
        Formulas.Evaluate("on({Day}, {Rate})", context).ShouldBe(5m);
        Formulas.Evaluate("on({Day}, today())", context).ShouldBe(Today);
    }

    [Fact]
    public void Children_give_lists_for_the_aggregates()
    {
        var context = new FakeContext
        {
            Sets =
            {
                ["Positions"] = [new() { ["Amount"] = 2m }, new() { ["Amount"] = 3.5m }, new() { ["Amount"] = null }],
                ["Empty"] = [],
            },
        };

        Formulas.Evaluate("sum(children('Positions').Amount)", context).ShouldBe(5.5m);
        Formulas.Evaluate("max(children('Positions').Amount)", context).ShouldBe(3.5m);
        Formulas.Evaluate("count(children('Positions'))", context).ShouldBe(3m);
        Formulas.Evaluate("count(children('Positions').Amount)", context).ShouldBe(2m);
        Formulas.Evaluate("sum(children('Empty').Amount)", context).ShouldBe(0m);
        Formulas.Evaluate("avg(children('Empty').Amount)", context).ShouldBeNull();
        // a list is no value of its own
        Should.Throw<FormulaException>(() => Formulas.Evaluate("children('Positions').Amount", context)).Kind.ShouldBe(FormulaErrorKind.Type);
        Should.Throw<FormulaException>(() => Formulas.Evaluate("children('Positions').Amount + 1", context)).Kind.ShouldBe(FormulaErrorKind.Type);
        Should.Throw<FormulaException>(() => Formulas.Evaluate("sum(children('Nope').Amount)", context)).Kind.ShouldBe(FormulaErrorKind.UnknownName);
    }

    [Fact]
    public void Values_are_shown_as_culture_free_text()
    {
        Values.Text(12.500m).ShouldBe("12.5");
        Values.Text(new DateOnly(2026, 1, 2)).ShouldBe("2026-01-02");
        Values.Text(null).ShouldBe(string.Empty);
        Values.Normalize(new[] { 1, 2 }).ShouldBe(new List<object?> { 1m, 2m });
    }
}

public sealed class OrderTests
{
    private static IReadOnlyDictionary<string, IReadOnlyCollection<string>> Reads(params (string Name, string[] Reads)[] formulas) =>
        formulas.ToDictionary(f => f.Name, f => (IReadOnlyCollection<string>)f.Reads);

    [Fact]
    public void Each_formula_comes_after_the_formulas_it_reads()
    {
        var order = FormulaOrder.Sort(Reads(("Gross", ["Net", "Vat"]), ("Vat", ["net"]), ("Net", ["Amount", "Price"]), ("Label", []))).ToList();

        order.Count.ShouldBe(4);
        order.IndexOf("Net").ShouldBeLessThan(order.IndexOf("Vat"));
        order.IndexOf("Vat").ShouldBeLessThan(order.IndexOf("Gross"));
    }

    [Theory]
    [InlineData("A", "A")]
    [InlineData("A", "B")]
    public void Formulas_that_read_each_other_are_a_cycle_that_names_them(string first, string second)
    {
        var error = Should.Throw<FormulaException>(() => FormulaOrder.Sort(Reads(("A", [second]), ("B", ["C"]), ("C", [first == second ? "X" : "A"]), ("X", []))));
        error.Kind.ShouldBe(FormulaErrorKind.Cycle);
        error.Message.ShouldContain("A ->");
    }
}

internal static class Formulas
{
    public static object? Evaluate(string text, FakeContext? context = null) =>
        Formula.Parse(text).Evaluate(context ?? new FakeContext(), FormulaScope.On(new DateOnly(2026, 12, 19)));
}
