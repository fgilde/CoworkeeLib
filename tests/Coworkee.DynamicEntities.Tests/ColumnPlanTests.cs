using Coworkee.Contracts.DynamicEntities;
using Coworkee.DynamicEntities.Runtime;

namespace Coworkee.DynamicEntities.Tests;

/// <summary>Which columns a schema's table gets from version to version, and how its record type names them. No database.</summary>
public sealed class ColumnPlanTests
{
    private static readonly Guid NumberId = Guid.Parse("0196b2a0-0000-7000-8000-000000000001");

    private static readonly Guid VolumeId = Guid.Parse("0196b2a0-0000-7000-8000-000000000002");

    private static readonly Guid CustomerId = Guid.Parse("0196b2a0-0000-7000-8000-000000000003");

    private static DynamicPropertyDefinition Number => new(NumberId, "Number", DynamicPropertyType.Text);

    private static DynamicPropertyDefinition Volume => new(VolumeId, "Volume", DynamicPropertyType.Text);

    private static DynamicPropertyDefinition Customer(string target = "Customers", bool belongsTo = false) =>
        new(CustomerId, "Customer", DynamicPropertyType.Reference) { Reference = new DynamicReference(target, belongsTo) };

    private static DynamicSchemaDefinition Definition(params DynamicPropertyDefinition[] properties) => new(properties: properties);

    private static DynamicColumnPlanResult Plan(DynamicColumnPlanResult? before, int version, params DynamicPropertyDefinition[] properties) =>
        DynamicColumnPlan.Plan(before?.Columns ?? [], Definition(properties), version);

    private static Guid ColumnOf(DynamicColumnPlanResult plan, Guid property) => plan.Definition.Properties.Single(p => p.Id == property).ColumnId!.Value;

    private static string[] Names(IEnumerable<DynamicColumn> columns) => [.. columns.Select(c => c.Name)];

    [Fact]
    public void The_first_version_gets_a_column_per_property()
    {
        var plan = Plan(null, 1, Number with { MaxLength = 30 }, Volume with { Type = DynamicPropertyType.Number });
        // the length of a column is that of its type, not what the property asks for

        plan.Columns.ShouldBe(plan.Added);
        plan.Conversions.ShouldBeEmpty();
        plan.Columns.Select(c => (c.PropertyId, c.Name, c.Type, c.MaxLength, c.SinceVersion, c.Target, c.BelongsTo)).ShouldBe(
            [(NumberId, "Number", DynamicPropertyType.Text, 450, 1, null, false), (VolumeId, "Volume", DynamicPropertyType.Number, null, 1, null, false)]);
        plan.Columns.Select(c => c.Id).Distinct().Count().ShouldBe(2);
        plan.Columns.ShouldAllBe(c => c.Id != Guid.Empty);
        plan.Definition.Properties.Select(p => p.ColumnId).ShouldBe(plan.Columns.Select(c => (Guid?)c.Id));
        DynamicColumnPlan.Members(plan.Columns, plan.Definition).ShouldBe(new Dictionary<Guid, string> { [plan.Columns[0].Id] = "Number", [plan.Columns[1].Id] = "Volume" }, ignoreOrder: true);
    }

    [Fact]
    public void A_rename_keeps_the_column()
    {
        var first = Plan(null, 1, Number);

        var second = Plan(first, 2, Number with { Name = "Reference" });

        second.Columns.ShouldBe(first.Columns);
        Names(second.Columns).ShouldBe(["Number"]);
        second.Added.ShouldBeEmpty();
        second.Conversions.ShouldBeEmpty();
        DynamicColumnPlan.Members(second.Columns, second.Definition)[first.Columns[0].Id].ShouldBe("Reference");
    }

    [Fact]
    public void A_type_change_adds_a_column_and_offers_a_conversion()
    {
        var first = Plan(null, 1, Volume);

        var second = Plan(first, 2, Volume with { Type = DynamicPropertyType.Number });

        Names(second.Columns).ShouldBe(["Volume", "Volume_2"]);
        Names(second.Added).ShouldBe(["Volume_2"]);
        second.Added[0].ShouldSatisfyAllConditions(c => c.Type.ShouldBe(DynamicPropertyType.Number), c => c.SinceVersion.ShouldBe(2), c => c.PropertyId.ShouldBe(VolumeId));
        second.Conversions.ShouldBe([new DynamicConversion(VolumeId, first.Columns[0].Id, second.Added[0].Id)]);
        ColumnOf(second, VolumeId).ShouldBe(second.Added[0].Id);
        var members = DynamicColumnPlan.Members(second.Columns, second.Definition);
        members[second.Added[0].Id].ShouldBe("Volume");
        members[first.Columns[0].Id].ShouldBe("Volume_Old");

        // and back: a third column, the first is not taken again (its values are those of the records still on version 1)
        var third = Plan(second, 3, Volume);
        Names(third.Columns).ShouldBe(["Volume", "Volume_2", "Volume_3"]);
        third.Conversions.ShouldBe([new DynamicConversion(VolumeId, second.Added[0].Id, third.Added[0].Id)]);
        DynamicColumnPlan.Members(third.Columns, third.Definition).Values.ShouldBe(["Volume_Old", "Volume_2_Old", "Volume"], ignoreOrder: true);
        DynamicColumnPlan.Members(third.Columns, third.Definition)[first.Columns[0].Id].ShouldBe("Volume_Old");
    }

    [Fact]
    public void A_removed_property_keeps_its_column_and_a_new_one_of_that_name_gets_its_own()
    {
        var first = Plan(null, 1, Number, Volume);

        var second = Plan(first, 2, Volume);

        second.Columns.ShouldBe(first.Columns);
        second.Added.ShouldBeEmpty();
        DynamicColumnPlan.Members(second.Columns, second.Definition)[ColumnOf(first, NumberId)].ShouldBe("Number_Old");

        var again = Guid.Parse("0196b2a0-0000-7000-8000-000000000009");
        var third = Plan(second, 3, Volume, new DynamicPropertyDefinition(again, "Number", DynamicPropertyType.Text));

        Names(third.Columns).ShouldBe(["Number", "Volume", "Number_2"]);
        third.Conversions.ShouldBeEmpty();
        ColumnOf(third, again).ShouldNotBe(ColumnOf(first, NumberId));
        var members = DynamicColumnPlan.Members(third.Columns, third.Definition);
        members[ColumnOf(third, again)].ShouldBe("Number");
        members[ColumnOf(first, NumberId)].ShouldBe("Number_Old");
        members[ColumnOf(first, VolumeId)].ShouldBe("Volume");
    }

    [Fact]
    public void Unused_lists_only_columns_no_version_uses()
    {
        var first = Plan(null, 1, Number, Volume);
        var second = Plan(first, 2, Volume with { Type = DynamicPropertyType.Number });
        var third = Plan(second, 3, Volume with { Type = DynamicPropertyType.Integer });

        DynamicColumnPlan.Unused(third.Columns, [first.Definition, second.Definition, third.Definition]).ShouldBeEmpty();
        // version 1 is gone: its columns go with it, those of the others stay
        Names(DynamicColumnPlan.Unused(third.Columns, [second.Definition, third.Definition])).ShouldBe(["Number", "Volume"]);
        Names(DynamicColumnPlan.Unused(third.Columns, [third.Definition])).ShouldBe(["Number", "Volume", "Volume_2"]);
        Names(DynamicColumnPlan.Unused(third.Columns, [])).ShouldBe(["Number", "Volume", "Volume_2", "Volume_3"]);
    }

    [Fact]
    public void The_column_of_a_property_comes_from_the_applied_columns_and_never_from_the_draft()
    {
        var first = Plan(null, 1, Number, Volume);
        var (numberColumn, volumeColumn) = (ColumnOf(first, NumberId), ColumnOf(first, VolumeId));
        var added = Guid.Parse("0196b2a0-0000-7000-8000-000000000009");

        // a draft that points Volume and a new property at the column of Number, and Number at none
        var second = Plan(first, 2, Number with { ColumnId = null }, Volume with { ColumnId = numberColumn }, new DynamicPropertyDefinition(added, "Note", DynamicPropertyType.Text) { ColumnId = numberColumn });

        ColumnOf(second, NumberId).ShouldBe(numberColumn);
        ColumnOf(second, VolumeId).ShouldBe(volumeColumn);
        ColumnOf(second, added).ShouldBe(second.Added.ShouldHaveSingleItem().Id);
        second.Added[0].PropertyId.ShouldBe(added);
        second.Definition.Properties.Select(p => p.ColumnId).Distinct().Count().ShouldBe(3);
        // every property's column is one of its own
        second.Definition.Properties.ShouldAllBe(p => second.Columns.Single(c => c.Id == p.ColumnId).PropertyId == p.Id);
    }

    [Fact]
    public void Two_properties_with_one_id_or_none_are_not_planned()
    {
        Should.Throw<ArgumentException>(() => Plan(null, 1, Number, Volume with { Id = NumberId }));
        Should.Throw<ArgumentException>(() => Plan(null, 1, Number with { Id = Guid.Empty }));
    }

    [Theory]
    [InlineData("Suppliers", false)]
    [InlineData("Customers", true)]
    [InlineData("Suppliers", true)]
    public void Another_target_or_belongs_to_is_another_column(string target, bool belongsTo)
    {
        var first = Plan(null, 1, Customer());
        first.Columns.ShouldHaveSingleItem().ShouldSatisfyAllConditions(c => c.Target.ShouldBe("Customers"), c => c.BelongsTo.ShouldBeFalse(), c => DynamicNames.Columns(c).ShouldBe(["CustomerId"]));

        var second = Plan(first, 2, Customer(target, belongsTo));

        Names(second.Columns).ShouldBe(["Customer", "Customer_2"]);
        second.Added.ShouldHaveSingleItem().ShouldSatisfyAllConditions(c => c.Target.ShouldBe(target), c => c.BelongsTo.ShouldBe(belongsTo));
        // the ids of customers are no ids of suppliers: a conversion only where the target stays
        second.Conversions.ShouldBe(target == "Customers" ? [new DynamicConversion(CustomerId, first.Columns[0].Id, second.Added[0].Id)] : []);
        ColumnOf(second, CustomerId).ShouldBe(second.Added[0].Id);
        // "belongs to" is stored in OwnerId: no column of the table
        DynamicNames.Columns(second.Added[0]).ShouldBe(belongsTo ? [] : ["Customer_2Id"]);
        // the same reference again keeps its column
        Plan(second, 3, Customer(target, belongsTo)).ShouldSatisfyAllConditions(p => p.Added.ShouldBeEmpty(), p => p.Conversions.ShouldBeEmpty(), p => ColumnOf(p, CustomerId).ShouldBe(second.Added[0].Id));
        var members = DynamicColumnPlan.Members(second.Columns, second.Definition);
        members[second.Added[0].Id].ShouldBe("Customer");
        members[first.Columns[0].Id].ShouldBe("Customer_Old");
    }

    [Fact]
    public void A_target_is_an_exact_key()
    {
        var first = Plan(null, 1, Customer());

        Plan(first, 2, Customer("customers")).ShouldSatisfyAllConditions(p => Names(p.Added).ShouldBe(["Customer_2"]), p => p.Conversions.ShouldBeEmpty());
    }

    [Fact]
    public void A_reference_from_or_to_another_type_offers_a_conversion()
    {
        var first = Plan(null, 1, Volume);
        var second = Plan(first, 2, Volume with { Type = DynamicPropertyType.Reference, Reference = new DynamicReference("Customers") });

        second.Conversions.ShouldBe([new DynamicConversion(VolumeId, first.Columns[0].Id, second.Added[0].Id)]);
        Plan(second, 3, Volume).Conversions.ShouldHaveSingleItem().FromColumn.ShouldBe(second.Added[0].Id);
    }

    [Fact]
    public void A_belongs_to_column_no_longer_used_has_no_member()
    {
        var first = Plan(null, 1, Customer("Trip", belongsTo: true));
        var second = Plan(first, 2, Customer("Trip"));

        // OwnerId is a member of every record; the column record stays for the records on version 1
        DynamicColumnPlan.Members(second.Columns, second.Definition).ShouldBe(new Dictionary<Guid, string> { [second.Added[0].Id] = "Customer" });
        DynamicColumnPlan.Unused(second.Columns, [first.Definition, second.Definition]).ShouldBeEmpty();
    }

    [Fact]
    public void Another_length_is_never_another_column()
    {
        var mail = new DynamicPropertyDefinition(CustomerId, "Mail", DynamicPropertyType.Email);
        var first = Plan(null, 1, Number with { MaxLength = 200 }, Volume with { Type = DynamicPropertyType.LongText }, mail);
        first.Columns.Select(c => c.MaxLength).ShouldBe([450, null, 320]);

        foreach (var length in new int?[] { 201, 50, 450, null })
        {
            var next = Plan(first, 2, Number with { MaxLength = length }, Volume with { Type = DynamicPropertyType.LongText, MaxLength = length }, mail with { MaxLength = length });

            next.Added.ShouldBeEmpty();
            next.Conversions.ShouldBeEmpty();
            next.Columns.ShouldBe(first.Columns);
        }
    }

    [Fact]
    public void An_old_member_is_named_by_its_column_and_stays()
    {
        var first = Plan(null, 1, Number, Volume);
        var second = Plan(first, 2, Number with { Type = DynamicPropertyType.Integer }, Volume with { Type = DynamicPropertyType.Number });
        var (numberOld, volumeOld) = (first.Columns[0].Id, first.Columns[1].Id);
        DynamicColumnPlan.Members(second.Columns, second.Definition).ShouldSatisfyAllConditions(m => m[numberOld].ShouldBe("Number_Old"), m => m[volumeOld].ShouldBe("Volume_Old"));

        // the property gets another name: the old column keeps its member
        var renamed = Plan(second, 3, Number with { Type = DynamicPropertyType.Integer }, Volume with { Type = DynamicPropertyType.Number, Name = "Size" });
        DynamicColumnPlan.Members(renamed.Columns, renamed.Definition)[volumeOld].ShouldBe("Volume_Old");
        DynamicColumnPlan.Members(renamed.Columns, renamed.Definition)[second.Added[1].Id].ShouldBe("Size");

        // an earlier column is removed: the others keep theirs
        IReadOnlyList<DynamicColumn> without = [.. renamed.Columns.Where(c => c.Id != numberOld)];
        DynamicColumnPlan.Members(without, renamed.Definition)[volumeOld].ShouldBe("Volume_Old");

        // a second old column of one property is named by its own column too
        var third = Plan(renamed, 4, Volume with { Type = DynamicPropertyType.Date, Name = "Size" });
        DynamicColumnPlan.Members(third.Columns, third.Definition).Values.ShouldBe(["Number_Old", "Volume_Old", "Number_2_Old", "Volume_2_Old", "Size"], ignoreOrder: true);
    }

    [Fact]
    public void The_same_id_removed_and_added_again_has_its_column_again()
    {
        var first = Plan(null, 1, Number, Volume);
        var second = Plan(first, 2, Volume);

        var third = Plan(second, 3, Volume, Number with { Name = "Reference" });

        third.Added.ShouldBeEmpty();
        third.Conversions.ShouldBeEmpty();
        ColumnOf(third, NumberId).ShouldBe(ColumnOf(first, NumberId));
        DynamicColumnPlan.Members(third.Columns, third.Definition)[ColumnOf(first, NumberId)].ShouldBe("Reference");
        // with another type it is a retype of that property, with the conversion
        var retyped = Plan(second, 3, Volume, Number with { Type = DynamicPropertyType.Integer });
        retyped.Conversions.ShouldBe([new DynamicConversion(NumberId, ColumnOf(first, NumberId), retyped.Added[0].Id)]);
    }

    [Fact]
    public void Files_to_text_and_back_keeps_the_text_column()
    {
        var papers = new DynamicPropertyDefinition(NumberId, "Papers", DynamicPropertyType.Files);
        var first = Plan(null, 1, papers);
        first.Columns.ShouldBeEmpty();

        var second = Plan(first, 2, papers with { Type = DynamicPropertyType.Text });
        Names(second.Added).ShouldBe(["Papers"]);
        second.Conversions.ShouldBeEmpty();

        var third = Plan(second, 3, papers);
        third.Added.ShouldBeEmpty();
        third.Definition.Properties[0].ColumnId.ShouldBeNull();
        DynamicColumnPlan.Members(third.Columns, third.Definition).Values.ShouldBe(["Papers_Old"]);
        DynamicColumnPlan.Unused(third.Columns, [first.Definition, second.Definition, third.Definition]).ShouldBeEmpty();

        var fourth = Plan(third, 4, papers with { Type = DynamicPropertyType.Text });
        fourth.Added.ShouldBeEmpty();
        ColumnOf(fourth, NumberId).ShouldBe(second.Added[0].Id);
    }

    [Fact]
    public void A_rename_then_a_retype_names_the_new_column_by_the_new_name()
    {
        var first = Plan(null, 1, Number);
        var second = Plan(first, 2, Number with { Name = "Reference" });

        var third = Plan(second, 3, Number with { Name = "Reference", Type = DynamicPropertyType.Integer });

        Names(third.Columns).ShouldBe(["Number", "Reference"]);
        third.Conversions.ShouldBe([new DynamicConversion(NumberId, first.Columns[0].Id, third.Added[0].Id)]);
        DynamicColumnPlan.Members(third.Columns, third.Definition).ShouldBe(new Dictionary<Guid, string> { [first.Columns[0].Id] = "Number_Old", [third.Added[0].Id] = "Reference" }, ignoreOrder: true);
    }

    [Fact]
    public void The_cosmetic_path_takes_the_columns_of_the_current_version_and_never_those_of_the_draft()
    {
        var current = Plan(null, 1, Number, Volume);
        var (numberColumn, volumeColumn) = (ColumnOf(current, NumberId), ColumnOf(current, VolumeId));
        var title = new Dictionary<string, string> { ["en"] = "No." };

        // a draft that only changes a title, but came back with the columns swapped, a made-up one, or none
        foreach (var forged in new Guid?[] { volumeColumn, Guid.CreateVersion7(), null })
        {
            var stored = DynamicColumnPlan.Cosmetic(current.Columns, current.Definition, Definition(Number with { Titles = title, ColumnId = forged }, Volume with { ColumnId = numberColumn }), 1);

            stored.IsSuccess.ShouldBeTrue();
            stored.Value.Properties.Select(p => p.ColumnId).ShouldBe([numberColumn, volumeColumn]);
            stored.Value.Properties[0].Titles.ShouldBe(title);
        }

        // what needs a column is no cosmetic change, whatever a diff said
        var retyped = DynamicColumnPlan.Cosmetic(current.Columns, current.Definition, Definition(Number, Volume with { Type = DynamicPropertyType.Number }), 1);
        retyped.IsSuccess.ShouldBeFalse();
        retyped.Error!.ShouldSatisfyAllConditions(e => e.Code.ShouldBe("dynamic.not_cosmetic"), e => e.Kind.ShouldBe(Coworkee.Core.Results.ErrorKind.Conflict));
        DynamicColumnPlan.Cosmetic(current.Columns, current.Definition, Definition(Number, Volume, new DynamicPropertyDefinition(CustomerId, "Note", DynamicPropertyType.Text)), 1).IsSuccess.ShouldBeFalse();

        // one gate: what needs a version is refused here too, with or without a new column
        var before = Plan(null, 1, Number, Volume, new DynamicPropertyDefinition(CustomerId, "Note", DynamicPropertyType.Text));
        var now = Plan(before, 2, Number, Volume);
        foreach (var draft in new[]
                 {
                     Definition(Number),                                                    // a removal
                     Definition(Number with { Name = "Reference" }, Volume),               // a rename
                     Definition(Number with { Required = RequiredMode.Block }, Volume),    // a required change
                     before.Definition,                                                     // an old id added again: its column is still there
                 })
        {
            DynamicColumnPlan.Plan(now.Columns, draft, 2).Added.ShouldBeEmpty();
            var refused = DynamicColumnPlan.Cosmetic(now.Columns, now.Definition, draft, 2);
            refused.IsSuccess.ShouldBeFalse();
            refused.Error!.Code.ShouldBe("dynamic.not_cosmetic");
        }

        var newer = DynamicDefinitionJson.Parse(DynamicDefinitionJson.Serialize(now.Definition).Replace("\"format\":1", "\"format\":2", StringComparison.Ordinal));
        DynamicColumnPlan.Cosmetic(now.Columns, newer, now.Definition, 2).Error!.Code.ShouldBe("dynamic.definition_newer");
        DynamicColumnPlan.Cosmetic(now.Columns, now.Definition, newer, 2).Error!.Code.ShouldBe("dynamic.definition_newer");
    }

    [Fact]
    public void A_belongs_to_record_is_never_among_the_unused_columns()
    {
        var first = Plan(null, 1, Customer("Trip", belongsTo: true), Number);
        var second = Plan(first, 2, Number);

        // version 1 is gone and nothing uses the record: it stays, it is what says who the schema ever belonged to
        DynamicColumnPlan.Unused(second.Columns, [second.Definition]).ShouldBeEmpty();
        DynamicColumnPlan.Unused(second.Columns, []).ShouldHaveSingleItem().Name.ShouldBe("Number");
    }

    [Fact]
    public void Money_and_a_reference_have_one_column_record_and_their_names_follow_from_it()
    {
        var price = new DynamicPropertyDefinition(NumberId, "Price", DynamicPropertyType.Money);
        var first = Plan(null, 1, price, Customer());
        first.Columns.SelectMany(DynamicNames.Columns).ShouldBe(["Price", "PriceCurrency", "CustomerId"]);

        var second = Plan(first, 2, price with { Type = DynamicPropertyType.Number }, Customer("Suppliers"));
        var third = Plan(second, 3, price, Customer("Suppliers"));

        third.Columns.SelectMany(DynamicNames.Columns).ShouldBe(["Price", "PriceCurrency", "CustomerId", "Price_2", "Customer_2Id", "Price_3", "Price_3Currency"]);
        var members = DynamicColumnPlan.Members(third.Columns, third.Definition);
        third.Columns.SelectMany(c => DynamicNames.Members(members[c.Id], c.Type, c.BelongsTo)).ShouldBe(
            ["Price_Old", "Price_OldCurrency", "Customer_OldId", "Customer_Old", "Price_2_Old", "CustomerId", "Customer", "Price", "PriceCurrency"]);
    }

    [Fact]
    public void A_new_column_takes_no_name_the_table_has()
    {
        var price = new DynamicPropertyDefinition(NumberId, "Price", DynamicPropertyType.Money);
        var first = Plan(null, 1, price, Customer());

        // the properties are gone, their columns are not: PriceCurrency and CustomerId are names of the table
        var second = Plan(first, 2, new DynamicPropertyDefinition(VolumeId, "PriceCurrency", DynamicPropertyType.Text), new DynamicPropertyDefinition(Guid.CreateVersion7(), "Customerid", DynamicPropertyType.Text));

        Names(second.Added).ShouldBe(["PriceCurrency_2", "Customerid_2"]);
        second.Columns.SelectMany(DynamicNames.Columns).Distinct(StringComparer.OrdinalIgnoreCase).Count().ShouldBe(5);
        DynamicColumnPlan.Members(second.Columns, second.Definition).Values.ShouldBe(["Price_Old", "Customer_Old", "PriceCurrency", "Customerid"], ignoreOrder: true);
    }

    [Fact]
    public void Files_have_no_column_and_a_long_name_is_shortened_in_the_table()
    {
        var (a, b) = (new string('A', 60), new string('A', 55) + "Other");

        var plan = Plan(null, 1, new DynamicPropertyDefinition(NumberId, "Papers", DynamicPropertyType.Files) { ColumnId = Guid.CreateVersion7() },
            new DynamicPropertyDefinition(VolumeId, a, DynamicPropertyType.Money), new DynamicPropertyDefinition(CustomerId, b, DynamicPropertyType.Money));

        plan.Definition.Properties[0].ColumnId.ShouldBeNull();
        Names(plan.Columns).ShouldBe([new string('A', 50), new string('A', 50) + "_2"]);
        // PostgreSQL names end at 63 characters
        plan.Columns.SelectMany(DynamicNames.Columns).ShouldAllBe(name => name.Length <= 63);
        // the members keep the whole name
        DynamicColumnPlan.Members(plan.Columns, plan.Definition).Values.ShouldBe([a, b]);
    }

    [Fact]
    public void The_plan_changes_the_definition_it_got_and_keeps_what_a_newer_library_wrote()
    {
        const string text = """{"format":1,"groups":[{"name":"General","titles":{},"order":1,"collapsed":true}],"properties":[{"id":"0196b2a0-0000-7000-8000-000000000001","name":"Number","type":"Text","titles":{},"descriptions":{},"order":0,"required":"No","unique":false,"showInList":true,"showInDialog":true,"facet":"Off","searchable":false,"indexed":false,"sensitive":false,"mask":"##"}],"views":[1]}""";
        DynamicDefinitionJson.Serialize(DynamicDefinitionJson.Parse(text)).ShouldBe(text);

        var plan = DynamicColumnPlan.Plan([], DynamicDefinitionJson.Parse(text), 1);

        DynamicDefinitionJson.Serialize(plan.Definition).ShouldBe(text.Replace("\"sensitive\":false,", $"\"sensitive\":false,\"columnId\":\"{plan.Columns[0].Id}\",", StringComparison.Ordinal));

        // also the format: a definition of a newer library stays one (and is never written, whoever plans it)
        var newer = DynamicColumnPlan.Plan([], DynamicDefinitionJson.Parse(text.Replace("\"format\":1", "\"format\":2", StringComparison.Ordinal)), 1).Definition;
        newer.ShouldSatisfyAllConditions(d => d.Format.ShouldBe(2), d => d.IsNewer.ShouldBeTrue(), d => d.Extra!.ContainsKey("views").ShouldBeTrue(), d => d.Properties[0].Extra!.ContainsKey("mask").ShouldBeTrue());
        Should.Throw<DynamicDefinitionNewerException>(() => DynamicDefinitionJson.Serialize(newer));
    }

    [Fact]
    public void An_applied_column_keeps_what_a_newer_library_wrote()
    {
        var first = Plan(null, 1, Number);
        IReadOnlyList<DynamicColumn> applied = [first.Columns[0] with { Extra = new DynamicExtraMembers { ["collation"] = System.Text.Json.JsonSerializer.SerializeToElement("de") } }];

        var second = DynamicColumnPlan.Plan(applied, Definition(Number, Volume), 2);

        second.Columns[0].ShouldBeSameAs(applied[0]);
        DynamicDefinitionJson.SerializeColumns(second.Columns).ShouldContain("\"collation\":\"de\"");
    }
}
