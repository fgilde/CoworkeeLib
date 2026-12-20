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
        new(key, entitySet, Set("Trip"), Set("Trips"), Set("User"), Set("Trip", "Customers"), Set("Sales.View"))
        {
            CompiledEntitySets = Set(), ReservedNames = Set(), OwnerKeys = new Dictionary<string, string>(), AppliedColumns = [], HasRecords = false, CurrentOwnerPropertyId = null,
        };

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
    [InlineData("int", "dynamic.name_invalid")]
    [InlineData("event", "dynamic.name_invalid")]
    [InlineData("Not", "dynamic.name_keyword")]
    [InlineData("NULL", "dynamic.name_keyword")]
    [InlineData("AndAlso", "dynamic.name_keyword")]
    [InlineData("Number\n", "dynamic.name_invalid")]
    [InlineData("Number\r\n", "dynamic.name_invalid")]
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
    [InlineData("a member named like its type", "dynamic.name_taken", "Move")]
    [InlineData("a reference beside its key", "dynamic.name_taken", "CustomerId")]
    [InlineData("a reference whose key is a base member", "dynamic.name_reserved", "Tenant")]
    [InlineData("money beside its currency", "dynamic.name_taken", "AmountCurrency")]
    [InlineData("a files property named like another", "dynamic.name_taken", "Papers")]
    [InlineData("a key a compiled type has", "dynamic.name_taken", "key")]
    [InlineData("a set another schema has", "dynamic.name_taken", "entitySet")]
    [InlineData("a key another schema has in other casing", "dynamic.name_taken", "key")]
    [InlineData("a key a compiled set has", "dynamic.name_taken", "key")]
    [InlineData("a set a compiled type has", "dynamic.name_taken", "entitySet")]
    [InlineData("a set another schema has as its key", "dynamic.name_taken", "entitySet")]
    [InlineData("a key another feature reserves", "dynamic.name_taken", "key")]
    [InlineData("a set another feature reserves", "dynamic.name_taken", "entitySet")]
    [InlineData("a set that is a route of the records", "dynamic.name_taken", "entitySet")]
    [InlineData("a set that is the route of the schemas", "dynamic.name_taken", "entitySet")]
    [InlineData("a set that is no name", "dynamic.name_invalid", "entitySet")]
    [InlineData("a set with a line break", "dynamic.name_invalid", "entitySet")]
    [InlineData("a key that is no name", "dynamic.name_invalid", "key")]
    public void Names_that_collide_with_each_other_or_with_the_app_are_refused(string what, string code, string field)
    {
        var none = Definition(P("Number"));
        var errors = what switch
        {
            "a member named like its type" => Check(Definition(P("Move"))),
            "a reference beside its key" => Check(Definition(Reference("Customer", "Customers"), P("CustomerId"))),
            "a reference whose key is a base member" => Check(Definition(Reference("Tenant", "Customers"))),
            "money beside its currency" => Check(Definition(P("Amount", DynamicPropertyType.Money), P("AmountCurrency"))),
            "a files property named like another" => Check(Definition(P("PAPERS"), P("Papers", DynamicPropertyType.Files))),
            "a key a compiled type has" => Check(none, Context("Gadget") with { CompiledTypeNames = Set("Gadget") }),
            "a set another schema has" => Check(none, Context(entitySet: "Gadgets") with { OtherEntitySets = Set("gadgets") }),
            "a key another schema has in other casing" => Check(none, Context("Gadget") with { OtherKeys = Set("gadget") }),
            "a key a compiled set has" => Check(none, Context("Gadgets") with { CompiledEntitySets = Set("gadgets") }),
            "a set a compiled type has" => Check(none, Context(entitySet: "Gadget") with { CompiledTypeNames = Set("GADGET") }),
            "a set another schema has as its key" => Check(none, Context(entitySet: "Gadget") with { OtherKeys = Set("gadget") }),
            "a key another feature reserves" => Check(none, Context("Tallies") with { ReservedNames = Set("tallies") }),
            "a set another feature reserves" => Check(none, Context(entitySet: "Tallies") with { ReservedNames = Set("tallies") }),
            "a set that is a route of the records" => Check(none, Context(entitySet: "Lookup")),
            "a set that is the route of the schemas" => Check(none, Context(entitySet: "SCHEMAS")),
            "a set that is no name" => Check(none, Context(entitySet: "my moves")),
            "a set with a line break" => Check(none, Context(entitySet: "Moves\n")),
            "a key that is no name" => Check(none, Context("move")),
            _ => throw new ArgumentOutOfRangeException(nameof(what)),
        };

        var error = errors.ShouldHaveSingleItem();
        error.Code.ShouldBe(code);
        error.Details!.Keys.ShouldBe([field]);
    }

    [Fact]
    public void Two_names_that_differ_only_in_case_are_refused()
    {
        var errors = Check(Definition(P("Number"), P("NUMBER")));

        errors.ShouldHaveSingleItem().ShouldSatisfyAllConditions(e => e.Code.ShouldBe("dynamic.name_taken"), e => e.Details!.Keys.ShouldBe(["NUMBER"]));
    }

    /// <summary>
    /// The words no property is named: each is asked of the parsers that read a filter, as a property of that name. What they read as the property
    /// is a name; what they do not is refused. C# keywords are names (the type is emitted, not compiled).
    /// </summary>
    [Theory]
    [InlineData("Not", true)]
    [InlineData("True", true)]
    [InlineData("False", true)]
    [InlineData("Null", true)]
    [InlineData("INF", true)]
    [InlineData("NaN", true)]
    [InlineData("And", true)]
    [InlineData("Or", true)]
    [InlineData("Eq", true)]
    [InlineData("Ne", true)]
    [InlineData("Neq", true)]
    [InlineData("Lt", true)]
    [InlineData("Le", true)]
    [InlineData("Gt", true)]
    [InlineData("Ge", true)]
    [InlineData("Mod", true)]
    [InlineData("Equal", true)]
    [InlineData("NotEqual", true)]
    [InlineData("LessThan", true)]
    [InlineData("LessThanEqual", true)]
    [InlineData("GreaterThan", true)]
    [InlineData("GreaterThanEqual", true)]
    [InlineData("AndAlso", true)]
    [InlineData("OrElse", true)]
    [InlineData("It", false)]
    [InlineData("Parent", false)]
    [InlineData("Root", false)]
    [InlineData("New", false)]
    [InlineData("Is", false)]
    [InlineData("As", false)]
    [InlineData("In", false)]
    [InlineData("Has", false)]
    [InlineData("Add", false)]
    [InlineData("Div", false)]
    [InlineData("Iif", false)]
    [InlineData("Cast", false)]
    [InlineData("Case", false)]
    [InlineData("Event", false)]
    [InlineData("Class", false)]
    [InlineData("Object", false)]
    [InlineData("Default", false)]
    [InlineData("String", false)]
    [InlineData("Int", false)]
    [InlineData("Guid", false)]
    [InlineData("DateTime", false)]
    [InlineData("Contains", false)]
    [InlineData("Count", false)]
    [InlineData("Any", false)]
    [InlineData("Year", false)]
    [InlineData("Key", false)]
    [InlineData("Value", false)]
    [InlineData("Number", false)]
    public void A_word_a_filter_reads_as_its_own_is_no_name_and_every_other_word_is(string name, bool refused)
    {
        (ODataReads(name, lowerCamel: false, anyCase: false) && ODataReads(name, lowerCamel: false, anyCase: true) && ODataReads(name, lowerCamel: true, anyCase: false)
            && ODataReads(name, lowerCamel: true, anyCase: true) && DynamicLinqReads(name)).ShouldBe(!refused);
        DynamicNames.Check(name).ShouldBe(refused ? "dynamic.name_keyword" : null);
        DynamicNames.QueryWords.Contains(name.ToUpperInvariant()).ShouldBe(refused);
        // a schema is no property: nobody filters by its name
        DynamicNames.CheckSchema(name).ShouldBeNull();
    }

    /// <summary>Where(string) of the developer API; "it." is how a property is asked for that is named like a keyword (It, Parent, New, ...).</summary>
    private static bool DynamicLinqReads(string name)
    {
        var type = System.Linq.Dynamic.Core.DynamicClassFactory.CreateType([new System.Linq.Dynamic.Core.DynamicProperty(name, typeof(int?))]);
        var row = Activator.CreateInstance(type)!;
        type.GetProperty(name)!.SetValue(row, 1);
        try
        {
            var rows = System.Linq.Dynamic.Core.DynamicQueryableExtensions.Where(System.Linq.Dynamic.Core.DynamicQueryableExtensions.Cast(new[] { row }.AsQueryable(), type), $"it.{name} == 1 && it.{name} != null");
            return System.Linq.Dynamic.Core.DynamicQueryableExtensions.Count(System.Linq.Dynamic.Core.DynamicQueryableExtensions.OrderBy(rows, $"it.{name} desc")) == 1;
        }
        catch (Exception e) when (e is System.Linq.Dynamic.Core.Exceptions.ParseException or InvalidOperationException)
        {
            return false;
        }
    }

    /// <summary>$filter, $orderby and $select of a property of that name, as a route has it (lower camel case or not, names in any case or not).</summary>
    private static bool ODataReads(string property, bool lowerCamel, bool anyCase)
    {
        var name = lowerCamel ? char.ToLowerInvariant(property[0]) + property[1..] : property;
        var entity = new Microsoft.OData.Edm.EdmEntityType("Coworkee.Dynamic", "Probe");
        entity.AddKeys(entity.AddStructuralProperty(lowerCamel ? "id" : "Id", Microsoft.OData.Edm.EdmPrimitiveTypeKind.Guid));
        entity.AddStructuralProperty(name, Microsoft.OData.Edm.EdmPrimitiveTypeKind.Int32, true);
        var model = new Microsoft.OData.Edm.EdmModel();
        model.AddElement(entity);
        var container = new Microsoft.OData.Edm.EdmEntityContainer("Coworkee.Dynamic", "Container");
        model.AddElement(container);
        var parser = new Microsoft.OData.UriParser.ODataQueryOptionParser(
            model, entity, container.AddEntitySet("Probes", entity), new Dictionary<string, string> { ["$filter"] = $"{name} eq 1", ["$orderby"] = $"{name} desc", ["$select"] = name })
        {
            Resolver = new Microsoft.OData.UriParser.ODataUriResolver { EnableCaseInsensitive = anyCase },
        };
        try
        {
            parser.ParseOrderBy();
            parser.ParseSelectAndExpand();
            Microsoft.OData.UriParser.SingleValueNode? left = (parser.ParseFilter().Expression as Microsoft.OData.UriParser.BinaryOperatorNode)?.Left;
            while (left is Microsoft.OData.UriParser.ConvertNode convert)
            {
                left = convert.Source;
            }

            return left is Microsoft.OData.UriParser.SingleValuePropertyAccessNode read && read.Property.Name == name;
        }
        catch (Microsoft.OData.ODataException)
        {
            return false;
        }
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
                P("Number") with { Group = "General", MaxLength = 450, Unique = true, Indexed = true, Pattern = "^[A-Z]+$", ReadPermission = "Sales.View" },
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
        // a target is the exact key, whatever the sets of the caller compare by
        var loose = Context() with { KnownTargets = new HashSet<string>(["Trip", "Customers"], StringComparer.OrdinalIgnoreCase), OtherKeys = new HashSet<string>(["Trip"], StringComparer.OrdinalIgnoreCase) };
        ShouldRefuse(Check(Definition(Reference("Customer", "customers")), loose), "dynamic.reference_target");
        ShouldRefuse(Check(Definition(Reference("Trip", "Trip") with { Reference = new DynamicReference("trip", true) }), loose with { KnownTargets = Set("trip") }), "dynamic.belongs_to");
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
    public void A_value_list_property_needs_a_value_list_of_the_installation() =>
        ShouldRefuse(Check(Definition(P("Kind", DynamicPropertyType.ValueList))), "dynamic.value_list_unknown");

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
    [InlineData("a url longer than its column")]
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
            "a text longer than a column" => (P("Number") with { MaxLength = 451 }, "dynamic.length_invalid"),
            "a url longer than its column" => (P("Site", DynamicPropertyType.Url) with { MaxLength = 2001 }, "dynamic.length_invalid"),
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

        // one length per type, whatever a property asks for; a text is what SQL Server indexes (900 bytes)
        DynamicClrTypes.Length(DynamicPropertyType.Text).ShouldBe(450);
        DynamicClrTypes.Length(DynamicPropertyType.Email).ShouldBe(320);
        DynamicClrTypes.Length(DynamicPropertyType.Url).ShouldBe(2000);
        DynamicClrTypes.Length(DynamicPropertyType.Phone).ShouldBe(50);
        DynamicClrTypes.Length(DynamicPropertyType.Choice).ShouldBe(100);
        DynamicClrTypes.Length(DynamicPropertyType.LongText).ShouldBeNull();
        DynamicClrTypes.Length(DynamicPropertyType.Number).ShouldBeNull();
        (DynamicClrTypes.CurrencyLength, DynamicClrTypes.Precision, DynamicClrTypes.Scale).ShouldBe((3, 28, 8));
    }

    [Theory]
    [InlineData(DynamicPropertyType.Text, true)]
    [InlineData(DynamicPropertyType.LongText, false)]
    [InlineData(DynamicPropertyType.Number, true)]
    [InlineData(DynamicPropertyType.Integer, true)]
    [InlineData(DynamicPropertyType.Money, false)]
    [InlineData(DynamicPropertyType.Date, true)]
    [InlineData(DynamicPropertyType.DateTime, true)]
    [InlineData(DynamicPropertyType.Boolean, true)]
    [InlineData(DynamicPropertyType.Choice, true)]
    [InlineData(DynamicPropertyType.Reference, true)]
    [InlineData(DynamicPropertyType.Files, false)]
    [InlineData(DynamicPropertyType.Email, true)]
    [InlineData(DynamicPropertyType.Url, false)]
    [InlineData(DynamicPropertyType.Phone, true)]
    public void Unique_and_indexed_need_one_column_the_database_can_index(DynamicPropertyType type, bool allowed)
    {
        var property = type switch
        {
            DynamicPropertyType.Reference => Reference("Thing", "Customers"),
            DynamicPropertyType.Choice => P("Thing", type) with { Choices = [new DynamicChoice("a", new Dictionary<string, string>())] },
            _ => P("Thing", type),
        };

        DynamicClrTypes.CanIndex(type).ShouldBe(allowed);
        foreach (var asked in new[] { property with { Unique = true }, property with { Indexed = true } })
        {
            var errors = Check(Definition(asked));
            if (allowed)
            {
                errors.ShouldBeEmpty();
            }
            else
            {
                errors.ShouldHaveSingleItem().ShouldSatisfyAllConditions(e => e.Code.ShouldBe("dynamic.index_invalid"), e => e.Details!.Keys.ShouldBe(["Thing"]));
            }
        }

        Check(Definition(property)).ShouldBeEmpty();
    }

    [Fact]
    public void Belongs_to_is_never_unique_or_indexed_of_its_own()
    {
        // OwnerId has its index; a second one per property would be a second shape of one column
        ShouldRefuse(Check(Definition(Reference("Trip", "Trip", belongsTo: true) with { Indexed = true })), "dynamic.index_invalid");
        ShouldRefuse(Check(Definition(Reference("Trip", "Trip", belongsTo: true) with { Unique = true })), "dynamic.index_invalid");
    }

    [Theory]
    [InlineData("itself")]
    [InlineData("two")]
    [InlineData("three")]
    public void A_circle_of_owners_is_refused(string what)
    {
        // Move belongs to Trip; who Trip belongs to decides
        var owners = what switch
        {
            "two" => new Dictionary<string, string> { ["Trip"] = "Move" },
            "three" => new Dictionary<string, string> { ["Trip"] = "Tour", ["Tour"] = "Move" },
            _ => [],
        };
        var definition = Definition(Reference("Trip", what == "itself" ? "Move" : "Trip", belongsTo: true));
        var context = Context() with { OtherKeys = Set("Trip", "Tour"), KnownTargets = Set("Trip", "Tour", "Move"), OwnerKeys = owners };

        Check(definition, context).ShouldNotBeEmpty();
        Check(definition, context).ShouldAllBe(e => e.Code == "dynamic.belongs_to" && e.Details!.ContainsKey("Trip"));

        // a chain that ends, and a circle of others this schema is no part of, are fine
        Check(Definition(Reference("Trip", "Trip", belongsTo: true)), context with { OwnerKeys = new Dictionary<string, string> { ["Trip"] = "Tour" } }).ShouldBeEmpty();
        Check(Definition(Reference("Trip", "Trip", belongsTo: true)), context with { OwnerKeys = new Dictionary<string, string> { ["Trip"] = "Tour", ["Tour"] = "Trip" } }).ShouldBeEmpty();
    }

    [Theory]
    [InlineData("moved to another property", false, false)]
    [InlineData("another owner schema", false, false)]
    [InlineData("moved, the old property now a plain reference", false, false)]
    [InlineData("switched off", true, true)]
    [InlineData("switched off, the property removed", true, true)]
    [InlineData("switched on", true, true)]
    [InlineData("switched on again", true, true)]
    [InlineData("added as a new property", true, true)]
    [InlineData("unchanged", false, true)]
    [InlineData("renamed", false, true)]
    [InlineData("removed earlier, any publish", false, true)]
    [InlineData("removed earlier, added again", true, true)]
    [InlineData("removed earlier, another owner", false, false)]
    public void What_a_record_belongs_to_stays_what_OwnerId_means(string what, bool onlyWithRecords, bool allowedWithoutRecords)
    {
        var (trip, customer) = (Guid.Parse("0196b2a0-0000-7000-8000-0000000000c1"), Guid.Parse("0196b2a0-0000-7000-8000-0000000000c2"));
        DynamicPropertyDefinition Ref(Guid id, string name, string target, bool belongsTo) => Reference(name, target, belongsTo) with { Id = id };
        // the versions so far, planned as a publish plans them
        DynamicSchemaDefinition[] history = what switch
        {
            "switched on" or "added as a new property" => [Definition(Ref(trip, "Trip", "Trip", false))],
            "switched on again" => [Definition(Ref(trip, "Trip", "Trip", true)), Definition(Ref(trip, "Trip", "Trip", false))],
            // published without records, as the rules allow; the records came after
            "removed earlier, any publish" or "removed earlier, added again" or "removed earlier, another owner" => [Definition(Ref(trip, "Trip", "Trip", true)), Definition(P("Number"))],
            _ => [Definition(Ref(trip, "Trip", "Trip", true))],
        };
        IReadOnlyList<DynamicColumn> applied = [];
        foreach (var (version, index) in history.Select((version, index) => (version, index)))
        {
            applied = DynamicColumnPlan.Plan(applied, version, index + 1).Columns;
        }

        var next = what switch
        {
            "moved to another property" => Definition(Ref(customer, "Customer", "Trip", true)),
            "another owner schema" => Definition(Ref(trip, "Trip", "Tour", true)),
            "moved, the old property now a plain reference" => Definition(Ref(trip, "Trip", "Trip", false), Ref(customer, "Customer", "Tour", true)),
            "switched off" => Definition(Ref(trip, "Trip", "Trip", false)),
            "switched off, the property removed" => Definition(P("Number")),
            "switched on" or "switched on again" => Definition(Ref(trip, "Trip", "Trip", true)),
            "added as a new property" => Definition(Ref(trip, "Trip", "Trip", false), Ref(customer, "Customer", "Tour", true)),
            "renamed" => Definition(Ref(trip, "Journey", "Trip", true)),
            "removed earlier, any publish" => Definition(P("Number"), P("Note")),
            "removed earlier, added again" => Definition(Ref(trip, "Trip", "Trip", true)),
            "removed earlier, another owner" => Definition(Ref(customer, "Customer", "Tour", true)),
            _ => history[^1],
        };
        var context = Context() with
        {
            OtherKeys = Set("Trip", "Tour"), KnownTargets = Set("Trip", "Tour"), AppliedColumns = applied,
            CurrentOwnerPropertyId = history[^1].Properties.FirstOrDefault(p => p.Reference is { BelongsTo: true })?.Id,
        };
        // the error is about a property of the definition, never about a column
        var field = next.Properties.FirstOrDefault(p => p.Reference is { BelongsTo: true })?.Name ?? next.Properties.FirstOrDefault(p => p.Id == trip)?.Name ?? "schema";

        foreach (var records in new[] { true, false })
        {
            var errors = Check(next, context with { HasRecords = records });
            if (records ? !onlyWithRecords && allowedWithoutRecords : allowedWithoutRecords)
            {
                errors.ShouldBeEmpty($"{what}, records: {records}");
            }
            else
            {
                errors.ShouldHaveSingleItem().ShouldSatisfyAllConditions(
                    e => e.Code.ShouldBe("dynamic.belongs_to", $"{what}, records: {records}"),
                    e => e.Details!.Keys.ShouldBe([field]),
                    e => e.Message.ShouldNotContain("unused"),
                    e => e.Message.ShouldContain(onlyWithRecords ? "while the schema has records" : "cannot change after it was published"));
            }
        }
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
