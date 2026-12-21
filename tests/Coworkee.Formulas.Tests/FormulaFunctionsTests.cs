namespace Coworkee.Formulas.Tests;

/// <summary>The functions the formula editor offers are those the parser takes, each with a signature it accepts.</summary>
public sealed class FormulaFunctionsTests
{
    [Fact]
    public void The_editor_offers_every_function_of_the_language_and_no_other()
    {
        FormulaFunctions.All.Select(f => f.Name).ShouldBe(Functions.Names, ignoreOrder: true);
        FormulaFunctions.All.ShouldAllBe(f => f.Signature.StartsWith(f.Name + "(", StringComparison.Ordinal) && f.Description.Length > 0);
        FormulaFunctions.Find("ADDDAYS")!.Name.ShouldBe("addDays");
        FormulaFunctions.Find("nope").ShouldBeNull();
    }

    [Theory]
    [InlineData("if(1 > 0, 1, 2)")]
    [InlineData("coalesce({A}, 1)")]
    [InlineData("round(1.25, 1)")]
    [InlineData("date(2026, 1, 2)")]
    [InlineData("const(\"Rate\", today())")]
    [InlineData("sum(children(\"Items\").Weight)")]
    [InlineData("on(today(), {A})")]
    public void The_signatures_shown_are_calls_the_parser_reads(string call) => Formula.TryParse(call, out _, out var error).ShouldBeTrue(error?.Message);
}
