using Coworkee.Contracts.DynamicEntities;
using Coworkee.Core.Results;
using Coworkee.DynamicEntities.Runtime;
using Coworkee.OData;

namespace Coworkee.DynamicEntities.Tests;

/// <summary>The rules a definition passes before it is saved or published: names, ids, references, permissions. No database.</summary>
public sealed class NamesTests
{
    private static readonly Guid A = Guid.Parse("0196b2a0-0000-7000-8000-00000000000a");

    private static readonly Guid B = Guid.Parse("0196b2a0-0000-7000-8000-00000000000b");

    private static IReadOnlySet<string> Set(params string[] names) => new HashSet<string>(names, StringComparer.Ordinal);

    private static DynamicCheckContext Context(string key = "Move", string entitySet = "Moves") =>
        new(key, entitySet, Set("Trip"), Set("Trips"), Set("User"), Set("Trip", "Customers"), Set("Sales.View"));

    private static DynamicPropertyDefinition P(string name, DynamicPropertyType type = DynamicPropertyType.Text, Guid? id = null) => new(id ?? Guid.CreateVersion7(), name, type);

    private static DynamicPropertyDefinition Reference(string name, string target, bool belongsTo = false) =>
        P(name, DynamicPropertyType.Reference) with { Reference = new DynamicReference(target, belongsTo) };

    private static DynamicSchemaDefinition Definition(params DynamicPropertyDefinition[] properties) => new(properties: properties);

    private static IReadOnlyList<Error> Check(DynamicSchemaDefinition definition, DynamicCheckContext? context = null) =>
        DynamicDefinitionRules.Check(definition, context ?? Context());

    private static void ShouldRefuse(IReadOnlyList<Error> errors, string code) =>
        errors.ShouldContain(e => e.Code == code && e.Kind == ErrorKind.Validation && e.Message.Length > 0 && e.Details != null, $"codes: {string.Join(", ", errors.Select(e => e.Code))}");

    [Theory]
    [InlineData("Id", "dynamic.name_reserved")]
    [InlineData("id", "dynamic.name_invalid")]
    [InlineData("TenantId", "dynamic.name_reserved")]
    [InlineData("OwnerId", "dynamic.name_reserved")]
    [InlineData("Display", "dynamic.name_reserved")]
    [InlineData("Values", "dynamic.name_reserved")]
    [InlineData("SchemaVersion", "dynamic.name_reserved")]
    [InlineData("GetHashCode", "dynamic.name_reserved")]
    [InlineData("class", "dynamic.name_invalid")]
    [InlineData("Class", "dynamic.name_keyword")]
    [InlineData("int", "dynamic.name_invalid")]
    [InlineData("INT", "dynamic.name_keyword")]
    [InlineData("event", "dynamic.name_invalid")]
    [InlineData("Event", "dynamic.name_keyword")]
    [InlineData("2nd", "dynamic.name_invalid")]
    [InlineData("my name", "dynamic.name_invalid")]
    [InlineData("With_Line", "dynamic.name_invalid")]
    [InlineData("", "dynamic.name_invalid")]
    [InlineData("A23456789012345678901234567890123456789012345678901234567890X", "dynamic.name_invalid")]
    public void Names_that_collide_are_refused(string name, string code)
    {
        DynamicNames.Check(name).ShouldBe(code);
        ShouldRefuse(Check(Definition(P(name))), code);
    }

    [Theory]
    [InlineData("a member named like its type")]
    [InlineData("a reference beside its key")]
    [InlineData("a reference whose key is a base member")]
    [InlineData("money beside its currency")]
    [InlineData("two names that differ in case")]
    [InlineData("a key a compiled type has")]
    [InlineData("a set another schema has")]
    [InlineData("a key another schema has in other casing")]
    [InlineData("a key a compiled set has")]
    [InlineData("a set a compiled type has")]
    [InlineData("a set another schema has as its key")]
    [InlineData("a key another feature reserves")]
    [InlineData("a set another feature reserves")]
    [InlineData("a key that is a keyword")]
    [InlineData("a set that is no name")]
    public void Names_that_collide_with_each_other_or_with_the_app_are_refused(string what)
    {
        var none = Definition(P("Number"));
        var errors = what switch
        {
            "a member named like its type" => Check(Definition(P("Move"))),
            "a reference beside its key" => Check(Definition(Reference("Customer", "Customers"), P("CustomerId"))),
            "a reference whose key is a base member" => Check(Definition(Reference("Tenant", "Customers"))),
            "money beside its currency" => Check(Definition(P("Amount", DynamicPropertyType.Money), P("AmountCurrency"))),
            "two names that differ in case" => Check(Definition(P("Number"), P("number"))),
            "a key a compiled type has" => Check(none, Context("Gadget") with { CompiledTypeNames = Set("Gadget") }),
            "a set another schema has" => Check(none, Context(entitySet: "Gadgets") with { OtherEntitySets = Set("gadgets") }),
            "a key another schema has in other casing" => Check(none, Context("Gadget") with { OtherKeys = Set("gadget") }),
            "a key a compiled set has" => Check(none, Context("Gadgets") with { CompiledEntitySets = Set("gadgets") }),
            "a set a compiled type has" => Check(none, Context(entitySet: "Gadget") with { CompiledTypeNames = Set("GADGET") }),
            "a set another schema has as its key" => Check(none, Context(entitySet: "Gadget") with { OtherKeys = Set("gadget") }),
            "a key another feature reserves" => Check(none, Context("Tallies") with { ReservedNames = Set("tallies") }),
            "a set another feature reserves" => Check(none, Context(entitySet: "Tallies") with { ReservedNames = Set("tallies") }),
            "a key that is a keyword" => Check(none, Context("Class")),
            "a set that is no name" => Check(none, Context(entitySet: "my moves")),
            _ => throw new ArgumentOutOfRangeException(nameof(what)),
        };

        errors.ShouldNotBeEmpty();
        errors.ShouldAllBe(e => e.Code == "dynamic.name_taken" || e.Code == "dynamic.name_reserved" || e.Code == "dynamic.name_keyword" || e.Code == "dynamic.name_invalid");
    }

    [Fact]
    public void Good_names_pass()
    {
        foreach (var name in new[] { "Number", "Volume2", "CustomerRef", "N", "A23456789012345678901234567890123456789012345678901234567890" })
        {
            DynamicNames.Check(name).ShouldBeNull();
        }

        var definition = new DynamicSchemaDefinition(
            [new DynamicGroupDefinition("General", new Dictionary<string, string>(), 1)],
            [
                P("Number") with { Group = "General", MaxLength = 4000, Pattern = "^[A-Z]+$", ReadPermission = "Sales.View" },
                P("Volume2", DynamicPropertyType.Number) with { Min = 0, Max = 10, Formula = "1+1" },
                Reference("CustomerRef", "Customers"),
                Reference("Trip", "Trip", belongsTo: true),
                P("Price", DynamicPropertyType.Money),
                P("Kind", DynamicPropertyType.Choice) with { Choices = [new DynamicChoice("a", new Dictionary<string, string>()), new DynamicChoice("b", new Dictionary<string, string>())] },
                P("Papers", DynamicPropertyType.Files),
                // a key or a set of the schema itself is no collision with its members' derived names
                P("Moves"),
            ]);

        Check(definition, Context() with { PermissionMode = DynamicPermissionMode.Owner, GroupingStyle = DynamicGroupingStyle.Dock, Source = DynamicSchemaSource.Code }).ShouldBeEmpty();
        Check(DynamicSchemaDefinition.Empty).ShouldBeEmpty();
        // the sets of the context are compared without case whatever comparer they have, the schema's own names are not among them
        Check(Definition(P("Number")), Context("Trip2", "Trips2")).ShouldBeEmpty();
    }

    [Fact]
    public void A_reference_needs_a_known_target_and_one_belongs_to_at_most()
    {
        ShouldRefuse(Check(Definition(P("Customer", DynamicPropertyType.Reference))), "dynamic.reference_target");
        ShouldRefuse(Check(Definition(Reference("Customer", "Suppliers"))), "dynamic.reference_target");
        ShouldRefuse(Check(Definition(P("Customer") with { Reference = new DynamicReference("Customers") })), "dynamic.reference_target");
        Check(Definition(Reference("Customer", "Customers"))).ShouldBeEmpty();

        ShouldRefuse(Check(Definition(Reference("Trip", "Trip", true), Reference("Other", "Trip", true))), "dynamic.belongs_to");
        // "belongs to" needs a schema as its target (R6), not a compiled set and not the schema itself
        ShouldRefuse(Check(Definition(Reference("Customer", "Customers", true))), "dynamic.belongs_to");
        ShouldRefuse(Check(Definition(Reference("Parent", "Move", true)), Context() with { KnownTargets = Set("Move") }), "dynamic.belongs_to");
        Check(Definition(Reference("Trip", "Trip", true), Reference("Other", "Trip"))).ShouldBeEmpty();

        // the permissions of the owner need an owner
        ShouldRefuse(Check(Definition(P("Number")), Context() with { PermissionMode = DynamicPermissionMode.Owner }), "dynamic.owner_missing");
    }

    [Fact]
    public void A_permission_that_does_not_exist_is_refused()
    {
        ShouldRefuse(Check(Definition(P("Number") with { ReadPermission = "Sales.Nope" })), "dynamic.permission_unknown");
        ShouldRefuse(Check(Definition(P("Number") with { WritePermission = "sales.view" })), "dynamic.permission_unknown");
        Check(Definition(P("Number") with { ReadPermission = "Sales.View", WritePermission = "Sales.View" })).ShouldBeEmpty();
    }

    [Fact]
    public void A_value_list_property_is_refused_with_type_not_available() =>
        ShouldRefuse(Check(Definition(P("Kind", DynamicPropertyType.ValueList))), "dynamic.type_not_available");

    [Fact]
    public void A_formula_property_may_not_be_required()
    {
        ShouldRefuse(Check(Definition(P("Total", DynamicPropertyType.Number) with { Formula = "1+1", Required = RequiredMode.Block })), "dynamic.formula_required");
        ShouldRefuse(Check(Definition(P("Total", DynamicPropertyType.Number) with { Formula = "1+1", Required = RequiredMode.Warn })), "dynamic.formula_required");
        Check(Definition(P("Total", DynamicPropertyType.Number) with { Formula = "1+1" })).ShouldBeEmpty();
    }

    [Fact]
    public void Property_ids_are_not_empty_and_unique()
    {
        ShouldRefuse(Check(Definition(P("Number", id: Guid.Empty))), "dynamic.id_invalid");
        ShouldRefuse(Check(Definition(P("Number", id: A), P("Volume", id: A))), "dynamic.id_invalid");
        Check(Definition(P("Number", id: A), P("Volume", id: B))).ShouldBeEmpty();
    }

    [Fact]
    public void Groups_have_a_name_of_their_own_and_a_property_names_a_group_that_exists()
    {
        static DynamicGroupDefinition Group(string name) => new(name, new Dictionary<string, string>(), 1);

        ShouldRefuse(Check(new DynamicSchemaDefinition([Group(" ")], [])), "dynamic.group_invalid");
        ShouldRefuse(Check(new DynamicSchemaDefinition([Group("General"), Group("general")], [])), "dynamic.group_invalid");
        ShouldRefuse(Check(new DynamicSchemaDefinition([Group(new string('g', 61))], [])), "dynamic.group_invalid");
        ShouldRefuse(Check(new DynamicSchemaDefinition([Group("General")], [P("Number") with { Group = "Other" }])), "dynamic.group_invalid");
        Check(new DynamicSchemaDefinition([Group("General"), Group("Other")], [P("Number") with { Group = "Other" }])).ShouldBeEmpty();
    }

    [Fact]
    public void A_value_outside_its_enum_is_refused()
    {
        ShouldRefuse(Check(Definition(P("Number")), Context() with { GroupingStyle = (DynamicGroupingStyle)9 }), "dynamic.enum_invalid");
        ShouldRefuse(Check(Definition(P("Number")), Context() with { PermissionMode = (DynamicPermissionMode)9 }), "dynamic.enum_invalid");
        ShouldRefuse(Check(Definition(P("Number")), Context() with { Source = (DynamicSchemaSource)(-1) }), "dynamic.enum_invalid");
        ShouldRefuse(Check(Definition(P("Number", (DynamicPropertyType)99))), "dynamic.enum_invalid");
        ShouldRefuse(Check(Definition(P("Number") with { Required = (RequiredMode)3 })), "dynamic.enum_invalid");
        ShouldRefuse(Check(Definition(P("Number") with { Facet = (FacetMode)3 })), "dynamic.enum_invalid");
    }

    [Fact]
    public void A_newer_definition_is_refused_with_definition_newer()
    {
        var newer = DynamicDefinitionJson.Parse("""{"format":2,"properties":[{"id":"0196b2a0-0000-7000-8000-00000000000a","name":"class","type":"Text"}]}""");

        // nothing else is said about it: this library does not know its rules
        Check(newer).ShouldHaveSingleItem().ShouldSatisfyAllConditions(e => e.Code.ShouldBe("dynamic.definition_newer"), e => e.Kind.ShouldBe(ErrorKind.Conflict));
    }

    [Theory]
    [InlineData("a length below one")]
    [InlineData("a text longer than a column")]
    [InlineData("an email longer than its column")]
    [InlineData("a minimum above the maximum")]
    [InlineData("a pattern that is none")]
    [InlineData("a choice without choices")]
    [InlineData("a choice twice")]
    [InlineData("a choice without a value")]
    [InlineData("a choice longer than its column")]
    public void The_rules_of_a_property_fit_its_type(string what)
    {
        static DynamicChoice Choice(string value) => new(value, new Dictionary<string, string>());
        var (property, code) = what switch
        {
            "a length below one" => (P("Number") with { MaxLength = 0 }, "dynamic.length_invalid"),
            "a text longer than a column" => (P("Number") with { MaxLength = 4001 }, "dynamic.length_invalid"),
            "an email longer than its column" => (P("Mail", DynamicPropertyType.Email) with { MaxLength = 321 }, "dynamic.length_invalid"),
            "a minimum above the maximum" => (P("Volume", DynamicPropertyType.Number) with { Min = 2, Max = 1 }, "dynamic.range_invalid"),
            "a pattern that is none" => (P("Number") with { Pattern = "(" }, "dynamic.pattern_invalid"),
            "a choice without choices" => (P("Kind", DynamicPropertyType.Choice), "dynamic.choices_invalid"),
            "a choice twice" => (P("Kind", DynamicPropertyType.Choice) with { Choices = [Choice("a"), Choice("a")] }, "dynamic.choices_invalid"),
            "a choice without a value" => (P("Kind", DynamicPropertyType.Choice) with { Choices = [Choice("")] }, "dynamic.choices_invalid"),
            "a choice longer than its column" => (P("Kind", DynamicPropertyType.Choice) with { Choices = [Choice(new string('a', 101))] }, "dynamic.choices_invalid"),
            _ => throw new ArgumentOutOfRangeException(nameof(what)),
        };

        ShouldRefuse(Check(Definition(property)), code);
    }

    [Fact]
    public void An_error_names_the_property_it_is_about()
    {
        var error = Check(Definition(P("Number"), P("Id"))).ShouldHaveSingleItem();

        error.Details!.Keys.ShouldBe(["Id"]);
        error.Message.ShouldContain("Id");
    }

    [Fact]
    public void The_members_of_a_property_follow_its_type()
    {
        DynamicNames.Members(P("Number")).ShouldBe(["Number"]);
        DynamicNames.Members(P("Price", DynamicPropertyType.Money)).ShouldBe(["Price", "PriceCurrency"]);
        // the key, and the navigation a reference to a schema has
        DynamicNames.Members(Reference("Customer", "Customers")).ShouldBe(["CustomerId", "Customer"]);
        // the key of "belongs to" is OwnerId
        DynamicNames.Members(Reference("Trip", "Trip", belongsTo: true)).ShouldBe(["Trip"]);
        DynamicNames.Members(P("Papers", DynamicPropertyType.Files)).ShouldBeEmpty();
        DynamicNames.Members("Price_Old", DynamicPropertyType.Money).ShouldBe(["Price_Old", "Price_OldCurrency"]);

        // the columns of the table: no navigation, and none for "belongs to"
        DynamicNames.Columns("Price_2", DynamicPropertyType.Money).ShouldBe(["Price_2", "Price_2Currency"]);
        DynamicNames.Columns("Customer", DynamicPropertyType.Reference).ShouldBe(["CustomerId"]);
        DynamicNames.Columns("Trip", DynamicPropertyType.Reference, belongsTo: true).ShouldBeEmpty();
        DynamicNames.Columns("Papers", DynamicPropertyType.Files).ShouldBeEmpty();
        DynamicNames.Columns(new DynamicColumn(A, B, "Customer_2", DynamicPropertyType.Reference, null, 2, "Customers")).ShouldBe(["Customer_2Id"]);
        DynamicNames.Reserved.Contains("tenantid").ShouldBeTrue();
        DynamicNames.Reserved.Count.ShouldBe(24);
    }

    [Fact]
    public void Clr_types_and_lengths_follow_the_property_type()
    {
        foreach (var text in new[] { DynamicPropertyType.Text, DynamicPropertyType.LongText, DynamicPropertyType.Choice, DynamicPropertyType.Email, DynamicPropertyType.Url, DynamicPropertyType.Phone })
        {
            DynamicClrTypes.Of(text).ShouldBe(typeof(string));
        }

        DynamicClrTypes.Of(DynamicPropertyType.Number).ShouldBe(typeof(decimal?));
        DynamicClrTypes.Of(DynamicPropertyType.Money).ShouldBe(typeof(decimal?));
        DynamicClrTypes.Of(DynamicPropertyType.Integer).ShouldBe(typeof(long?));
        DynamicClrTypes.Of(DynamicPropertyType.Date).ShouldBe(typeof(DateOnly?));
        DynamicClrTypes.Of(DynamicPropertyType.DateTime).ShouldBe(typeof(DateTimeOffset?));
        DynamicClrTypes.Of(DynamicPropertyType.Boolean).ShouldBe(typeof(bool?));
        DynamicClrTypes.Of(DynamicPropertyType.Reference).ShouldBe(typeof(Guid?));
        DynamicClrTypes.Of(DynamicPropertyType.ValueList).ShouldBe(typeof(Guid?));
        Should.Throw<ArgumentOutOfRangeException>(() => DynamicClrTypes.Of(DynamicPropertyType.Files));

        DynamicClrTypes.Length(DynamicPropertyType.Text).ShouldBe(200);
        DynamicClrTypes.Length(DynamicPropertyType.Text, 30).ShouldBe(30);
        DynamicClrTypes.Length(DynamicPropertyType.Text, 9000).ShouldBe(4000);
        DynamicClrTypes.Length(DynamicPropertyType.Email, 30).ShouldBe(320);
        DynamicClrTypes.Length(DynamicPropertyType.Url).ShouldBe(2000);
        DynamicClrTypes.Length(DynamicPropertyType.Phone).ShouldBe(50);
        DynamicClrTypes.Length(DynamicPropertyType.Choice).ShouldBe(100);
        DynamicClrTypes.Length(DynamicPropertyType.LongText, 30).ShouldBeNull();
        DynamicClrTypes.Length(DynamicPropertyType.Number).ShouldBeNull();
        (DynamicClrTypes.CurrencyLength, DynamicClrTypes.Precision, DynamicClrTypes.Scale).ShouldBe((3, 28, 8));
    }

    [Fact]
    public void The_names_another_feature_reserves_reach_the_rules_as_a_set()
    {
        IEntitySetNameReservation[] reservations = [new Taken("tallies"), new Taken("Sums")];

        var reserved = DynamicDefinitionRules.Reserved(reservations, "Tallies", "Moves", "SUMS");

        reserved.ShouldBe(["Tallies", "SUMS"], ignoreOrder: true);
        ShouldRefuse(Check(Definition(P("Number")), Context(entitySet: "Tallies") with { ReservedNames = reserved }), "dynamic.name_taken");
        DynamicDefinitionRules.Reserved([], "Tallies").ShouldBeEmpty();
    }

    private sealed class Taken(string name) : IEntitySetNameReservation
    {
        public bool IsTaken(string candidate) => string.Equals(name, candidate, StringComparison.OrdinalIgnoreCase);
    }
}
