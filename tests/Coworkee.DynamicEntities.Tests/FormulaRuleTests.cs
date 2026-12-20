using Coworkee.Contracts.DynamicEntities;
using Coworkee.Core.Results;
using Coworkee.DynamicEntities.Runtime;

namespace Coworkee.DynamicEntities.Tests;

/// <summary>Value lists, time series and formulas of a definition, checked before a save or a publish. No database.</summary>
public sealed class FormulaRuleTests
{
    private static IReadOnlySet<string> Set(params string[] names) => new HashSet<string>(names, StringComparer.Ordinal);

    private static DynamicPropertyDefinition P(string name, DynamicPropertyType type = DynamicPropertyType.Number) => new(Guid.CreateVersion7(), name, type);

    private static DynamicSchemaDefinition Definition(params DynamicPropertyDefinition[] properties) => new(properties: properties);

    // a Move belongs to a Customer, Positions belong to the Move, a Country list with a rate per period
    private static DynamicCheckContext Context(string key = "Move") =>
        new(key, key + "s", Set("Customer", "Position"), Set("Customers", "Positions"), Set(), Set("Customer", "Position", "Users", key), Set("Sales.View", "Sales.Secret"))
        {
            CompiledEntitySets = Set("Users"), ReservedNames = Set(), AppliedColumns = [], HasRecords = false, CurrentOwnerPropertyId = null,
            OwnerKeys = new Dictionary<string, string> { ["Position"] = "Move" },
            ValueLists = new Dictionary<string, IReadOnlyList<DynamicListAttribute>> { ["Countries"] = [new("VatRate", DynamicAttributeType.Number, PerPeriod: true), new("Code", DynamicAttributeType.Text)] },
            Constants = new HashSet<string>(["Vat"], StringComparer.OrdinalIgnoreCase),
            Definitions = new Dictionary<string, DynamicSchemaDefinition>
            {
                ["Customer"] = Definition(P("Name", DynamicPropertyType.Text), P("Start", DynamicPropertyType.Date), P("Secret", DynamicPropertyType.Text) with { ReadPermission = "Sales.Secret" }),
                ["Position"] = Definition(P("Amount"), P("Move", DynamicPropertyType.Reference) with { Reference = new DynamicReference("Move", true) }, P("Papers", DynamicPropertyType.Files)),
            },
            EntitySetKeys = new Dictionary<string, string> { ["Customers"] = "Customer", ["Positions"] = "Position" },
            RestrictedMembers = new Dictionary<string, IReadOnlySet<string>> { ["Customer"] = Set("Secret"), ["Position"] = Set() },
        };

    private static DynamicPropertyDefinition Customer => P("Customer", DynamicPropertyType.Reference) with { Reference = new DynamicReference("Customer", true) };

    private static DynamicPropertyDefinition Country => P("Country", DynamicPropertyType.ValueList) with { ValueList = "Countries" };

    private static DynamicPropertyDefinition Computed(string formula, DynamicPropertyType type = DynamicPropertyType.Number) => P("Total", type) with { Formula = formula };

    private static IReadOnlyList<Error> Check(params DynamicPropertyDefinition[] properties) => DynamicDefinitionRules.Check(Definition(properties), Context());

    private static void Refused(IReadOnlyList<Error> errors, string code, string? part = null) =>
        errors.ShouldContain(e => e.Code == code && e.Kind == ErrorKind.Validation && (part == null || e.Message.Contains(part, StringComparison.Ordinal)), $"got: {string.Join(" | ", errors.Select(e => e.Message))}");

    [Fact]
    public void A_value_list_property_names_a_list_of_the_installation_and_nothing_else_names_one()
    {
        Check(Country).ShouldBeEmpty();
        Refused(Check(Country with { ValueList = "Nope" }), "dynamic.value_list_unknown", "Nope");
        Refused(Check(Country with { ValueList = null }), "dynamic.value_list_unknown");
        Refused(Check(P("Code", DynamicPropertyType.Text) with { ValueList = "Countries" }), "dynamic.value_list_unknown");
        // one column of a key: unique, indexed and a facet of its values
        Check(Country with { Unique = true, Facet = FacetMode.Values }).ShouldBeEmpty();
    }

    [Fact]
    public void A_time_series_has_a_period_of_two_dates_of_the_record_or_its_owner()
    {
        var start = P("Start", DynamicPropertyType.Date);
        var end = P("End", DynamicPropertyType.DateTime);
        var rent = P("Rent", DynamicPropertyType.TimeSeries) with { TimeSeries = new DynamicTimeSeries("Start", "End") };

        Check(start, end, rent).ShouldBeEmpty();
        Check(Customer, end, rent with { TimeSeries = new DynamicTimeSeries("owner.Start", "End", DynamicSeriesAggregate.Average) }).ShouldBeEmpty();
        Refused(Check(start, end, rent with { TimeSeries = null }), "dynamic.series_invalid");
        Refused(Check(start, end, rent with { Facet = FacetMode.Values }), "dynamic.series_invalid");
        Refused(Check(start, end, rent with { Unique = true }), "dynamic.index_invalid");
        Refused(Check(start, end, P("Plain") with { TimeSeries = new DynamicTimeSeries("Start", "End") }), "dynamic.series_invalid");
        Refused(Check(start, end, rent with { TimeSeries = new DynamicTimeSeries("Start", "Nope") }), "dynamic.series_invalid", "Nope");
        Refused(Check(start, P("End", DynamicPropertyType.Text), rent), "dynamic.series_invalid", "no date");
        // no owner: owner.Start leads nowhere
        Refused(Check(end, rent with { TimeSeries = new DynamicTimeSeries("owner.Start", "End") }), "dynamic.series_invalid");
        Refused(Check(Customer, end, rent with { TimeSeries = new DynamicTimeSeries("owner.Name", "End") }), "dynamic.series_invalid", "no date");
        Refused(Check(start, end, rent with { TimeSeries = new DynamicTimeSeries("a.b.c", "End") }), "dynamic.series_invalid");
    }

    [Fact]
    public void A_formula_reads_properties_references_the_owner_attributes_constants_and_children()
    {
        Check(P("Amount"), Computed("{Amount} * 2")).ShouldBeEmpty();
        Check(Customer, Computed("{Customer.Name} & '-' & {owner.Name}", DynamicPropertyType.Text)).ShouldBeEmpty();
        Check(Country, P("Amount"), Computed("{Amount} * {Country.VatRate} + len({Country.Label}) + len({Country}) + len({country.code})")).ShouldBeEmpty();
        Check(Computed("100 * const('vat')")).ShouldBeEmpty();
        Check(Computed("sum(children('Positions').Amount) + count(children(\"Position\"))")).ShouldBeEmpty();
        // a reference to an entity set of the code: its member is asked when the record is saved
        Check(P("User", DynamicPropertyType.Reference) with { Reference = new DynamicReference("Users") }, Computed("{User.Email}", DynamicPropertyType.Text)).ShouldBeEmpty();
        // the schema itself: a reference to another record of it
        Check(P("Amount"), P("Parent", DynamicPropertyType.Reference) with { Reference = new DynamicReference("Move") }, Computed("{Parent.Amount}")).ShouldBeEmpty();
    }

    [Theory]
    [InlineData("{Nope}", "no property 'Nope'")]
    [InlineData("{Amount.Value}", "behind a dot")]
    [InlineData("{Customer.Nope}", "no property 'Nope'")]
    [InlineData("{owner}", "is no value")]
    [InlineData("{owner.Nope}", "no property 'Nope'")]
    [InlineData("{Country.Nope}", "no attribute 'Nope'")]
    [InlineData("{Country.Code.X}", "behind an attribute")]
    [InlineData("{Papers}", "files")]
    [InlineData("{a.b.c.d.e}", "more than 4")]
    [InlineData("const('Nope')", "constant 'Nope'")]
    [InlineData("sum(children('Customers').Name)", "no published schema that belongs to this one")]
    [InlineData("sum(children('Positions').Nope)", "no such value")]
    [InlineData("sum(children('Positions').Papers)", "no such value")]
    [InlineData("1 +", "cannot be read")]
    [InlineData("nope()", "cannot be read")]
    public void A_formula_that_names_what_does_not_exist_is_refused_with_what(string formula, string part) =>
        Refused(Check(Customer, Country, P("Amount"), P("Papers", DynamicPropertyType.Files), Computed(formula)), "dynamic.formula_invalid", part);

    [Fact]
    public void A_formula_without_owner_cannot_read_the_owner() =>
        Refused(Check(Computed("{owner.Name}")), "dynamic.formula_invalid", "belongs to no published schema");

    [Theory]
    [InlineData(DynamicPropertyType.Choice)]
    [InlineData(DynamicPropertyType.Reference)]
    [InlineData(DynamicPropertyType.ValueList)]
    [InlineData(DynamicPropertyType.Files)]
    public void Properties_a_formula_cannot_give_have_none(DynamicPropertyType type) =>
        Refused(Check(Computed("1", type) with { Choices = [new("a", new Dictionary<string, string>())], ValueList = "Countries", Reference = new DynamicReference("Customer") }), "dynamic.formula_type");

    [Fact]
    public void Formulas_that_read_each_other_are_refused_and_named()
    {
        var a = P("A") with { Formula = "{B} + 1" };
        var b = P("B") with { Formula = "{C} + 1" };
        var c = P("C") with { Formula = "{a} * 2" };

        Refused(Check(a, b, c), "dynamic.formula_cycle", "A -> B -> C -> A");
        Refused(Check(P("Self") with { Formula = "{Self} + 1" }), "dynamic.formula_cycle", "Self -> Self");
        Check(a, b, c with { Formula = "2" }).ShouldBeEmpty();
        // a series computed per month reads its own period: the period cannot be computed from the series
        var series = P("Rent", DynamicPropertyType.TimeSeries) with { TimeSeries = new DynamicTimeSeries("Start", "End"), Formula = "10" };
        Refused(Check(P("Start", DynamicPropertyType.Date) with { Formula = "date(2026, 1, {Rent})" }, P("End", DynamicPropertyType.Date), series), "dynamic.formula_cycle");
    }

    [Fact]
    public void A_formula_shows_nobody_what_they_may_not_read()
    {
        var secret = P("Secret") with { ReadPermission = "Sales.Secret" };
        var sensitive = P("Salary") with { Sensitive = true };

        Refused(Check(secret, Computed("{Secret} * 2")), "dynamic.formula_restricted", "Sales.Secret");
        Check(secret, Computed("{Secret} * 2") with { ReadPermission = "Sales.Secret" }).ShouldBeEmpty();
        Refused(Check(sensitive, Computed("{Salary}")), "dynamic.formula_restricted", "sensitive");
        Check(sensitive, Computed("{Salary}") with { Sensitive = true }).ShouldBeEmpty();
        Refused(Check(Customer, Computed("len({Customer.Secret})")), "dynamic.formula_restricted");
        Refused(Check(Customer, Computed("len({owner.Secret})")), "dynamic.formula_restricted");
    }
}
