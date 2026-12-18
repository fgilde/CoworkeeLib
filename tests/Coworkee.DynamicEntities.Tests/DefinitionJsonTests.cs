using System.Text.Json;
using Coworkee.Contracts.DynamicEntities;

namespace Coworkee.DynamicEntities.Tests;

public sealed class DefinitionJsonTests
{
    private static readonly Guid NumberId = Guid.Parse("0196b2a0-0000-7000-8000-000000000001");

    private static readonly Guid VolumeId = Guid.Parse("0196b2a0-0000-7000-8000-000000000002");

    private static DynamicSchemaDefinition Move(bool reversedTexts = false)
    {
        var titles = new Dictionary<string, string> { ["en"] = "Number", ["de"] = "Nummer" };
        return new(
            [new DynamicGroupDefinition("General", new Dictionary<string, string> { ["en"] = "General" }, 1)],
            [
                new DynamicPropertyDefinition(NumberId, "Number", DynamicPropertyType.Text)
                {
                    Titles = reversedTexts ? titles.Reverse().ToDictionary() : titles, Group = "General", Order = 1,
                    Required = RequiredMode.Block, Unique = true, MaxLength = 30,
                },
                new DynamicPropertyDefinition(VolumeId, "Volume", DynamicPropertyType.Number) { Min = 0, Facet = FacetMode.Range, ShowInList = false },
            ]);
    }

    [Fact]
    public void A_definition_round_trips_and_equal_definitions_give_equal_text()
    {
        var text = DynamicDefinitionJson.Serialize(Move());

        var read = DynamicDefinitionJson.Parse(text);

        read.Groups.ShouldHaveSingleItem().ShouldSatisfyAllConditions(
            g => g.Name.ShouldBe("General"),
            g => g.Titles["en"].ShouldBe("General"),
            g => g.Order.ShouldBe(1));
        var number = read.Properties[0];
        number.ShouldSatisfyAllConditions(
            p => p.Id.ShouldBe(NumberId),
            p => p.Name.ShouldBe("Number"),
            p => p.Type.ShouldBe(DynamicPropertyType.Text),
            p => p.Titles.ShouldBe(new Dictionary<string, string> { ["de"] = "Nummer", ["en"] = "Number" }, ignoreOrder: true),
            p => p.Group.ShouldBe("General"),
            p => p.Required.ShouldBe(RequiredMode.Block),
            p => p.Unique.ShouldBeTrue(),
            p => p.MaxLength.ShouldBe(30),
            p => p.ShowInList.ShouldBeTrue(),
            p => p.ShowInDialog.ShouldBeTrue());
        read.Properties[1].ShouldSatisfyAllConditions(
            p => p.Type.ShouldBe(DynamicPropertyType.Number),
            p => p.Min.ShouldBe(0),
            p => p.Max.ShouldBeNull(),
            p => p.Facet.ShouldBe(FacetMode.Range),
            p => p.ShowInList.ShouldBeFalse(),
            p => p.Titles.ShouldBeEmpty());
        DynamicDefinitionJson.Serialize(read).ShouldBe(text);
        // the same definition built in another order of its texts
        DynamicDefinitionJson.Serialize(Move(reversedTexts: true)).ShouldBe(text);
    }

    [Fact]
    public void The_text_is_camel_case_with_enum_names_and_without_nulls()
    {
        var text = DynamicDefinitionJson.Serialize(Move());

        text.ShouldContain("\"required\":\"Block\"");
        text.ShouldContain("\"type\":\"Number\"");
        text.ShouldContain("\"titles\":{\"de\":\"Nummer\",\"en\":\"Number\"}");
        text.ShouldNotContain("null");
        text.ShouldNotContain("formula");
    }

    [Fact]
    public void Members_the_library_does_not_know_are_left_out()
    {
        var text = DynamicDefinitionJson.Serialize(Move());

        var read = DynamicDefinitionJson.Parse(text.Replace("\"groups\":", "\"later\":{\"a\":1},\"groups\":", StringComparison.Ordinal));

        DynamicDefinitionJson.Serialize(read).ShouldBe(text);
        DynamicDefinitionJson.Parse("{}").ShouldSatisfyAllConditions(d => d.Groups.ShouldBeEmpty(), d => d.Properties.ShouldBeEmpty());
    }

    [Fact]
    public void Seam_members_survive_the_round_trip()
    {
        var list = Guid.Parse("0196b2a0-0000-7000-8000-00000000000a");
        var definition = new DynamicSchemaDefinition([],
        [
            new DynamicPropertyDefinition(VolumeId, "Double", DynamicPropertyType.Number)
            {
                Formula = "{Volume} * 2",
                ValueListId = list,
                TimeSeries = JsonSerializer.SerializeToElement(new { unit = "month" }),
                Ai = JsonSerializer.SerializeToElement(new { fromDocuments = true, aliases = new[] { "Vol." } }),
                Default = JsonSerializer.SerializeToElement(1.5m),
                Choices = [new DynamicChoice("a", new Dictionary<string, string> { ["en"] = "A" })],
                Reference = new DynamicReference("Customer", BelongsTo: true),
                ColumnId = NumberId,
            },
        ]);

        var text = DynamicDefinitionJson.Serialize(definition);
        var read = DynamicDefinitionJson.Parse(text).Properties.ShouldHaveSingleItem();

        read.ShouldSatisfyAllConditions(
            p => p.Formula.ShouldBe("{Volume} * 2"),
            p => p.ValueListId.ShouldBe(list),
            p => p.TimeSeries!.Value.GetProperty("unit").GetString().ShouldBe("month"),
            p => p.Ai!.Value.GetProperty("aliases")[0].GetString().ShouldBe("Vol."),
            p => p.Ai!.Value.GetProperty("fromDocuments").GetBoolean().ShouldBeTrue(),
            p => p.Default!.Value.GetDecimal().ShouldBe(1.5m),
            p => p.Choices.ShouldHaveSingleItem().Value.ShouldBe("a"),
            p => p.Reference.ShouldBe(new DynamicReference("Customer", true)),
            p => p.ColumnId.ShouldBe(NumberId));
        DynamicDefinitionJson.Serialize(DynamicDefinitionJson.Parse(text)).ShouldBe(text);
    }

    [Fact]
    public void Permission_names_follow_the_schema_key()
    {
        DynamicEntitiesPermissions.Schemas.Manage.ShouldBe("DynamicEntities.Schemas.Manage");
        new[]
        {
            DynamicEntitiesPermissions.View("Move"), DynamicEntitiesPermissions.Create("Move"), DynamicEntitiesPermissions.Edit("Move"),
            DynamicEntitiesPermissions.Delete("Move"), DynamicEntitiesPermissions.Import("Move"), DynamicEntitiesPermissions.Export("Move"),
        }.ShouldBe(["Dynamic.Move.View", "Dynamic.Move.Create", "Dynamic.Move.Edit", "Dynamic.Move.Delete", "Dynamic.Move.Import", "Dynamic.Move.Export"]);
    }
}
