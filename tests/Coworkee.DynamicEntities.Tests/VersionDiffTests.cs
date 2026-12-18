using System.Text.Json;
using Coworkee.Contracts.DynamicEntities;
using Coworkee.Core.Results;
using Coworkee.DynamicEntities.Runtime;

namespace Coworkee.DynamicEntities.Tests;

/// <summary>What changed between two definitions, and which changes need no new version. No database.</summary>
public sealed class VersionDiffTests
{
    private static readonly Guid NumberId = Guid.Parse("0196b2a0-0000-7000-8000-000000000001");

    private static readonly Guid VolumeId = Guid.Parse("0196b2a0-0000-7000-8000-000000000002");

    private static readonly Guid CustomerId = Guid.Parse("0196b2a0-0000-7000-8000-000000000003");

    private static IReadOnlyDictionary<string, string> Texts(string en) => new Dictionary<string, string> { ["en"] = en };

    private static DynamicPropertyDefinition Number => new(NumberId, "Number", DynamicPropertyType.Text) { Titles = Texts("Number"), Group = "General", Order = 1 };

    private static DynamicPropertyDefinition Volume => new(VolumeId, "Volume", DynamicPropertyType.Text) { Order = 2 };

    private static DynamicPropertyDefinition Customer => new(CustomerId, "Customer", DynamicPropertyType.Reference) { Reference = new DynamicReference("Customers"), Order = 3 };

    private static DynamicSchemaDefinition Move(params DynamicPropertyDefinition[] properties) =>
        new([new DynamicGroupDefinition("General", Texts("General"), 1), new DynamicGroupDefinition("More", Texts("More"), 2)], properties.Length == 0 ? [Number, Volume, Customer] : properties);

    [Fact]
    public void Titles_order_groups_and_hints_are_cosmetic()
    {
        var to = new DynamicSchemaDefinition(
            [new DynamicGroupDefinition("General", Texts("Common"), 1), new DynamicGroupDefinition("Later", Texts("Later"), 3)],
            [
                Customer,
                Number with
                {
                    Titles = Texts("No."), Descriptions = Texts("The number on the paper"), Order = 5, Group = "Later", ShowInList = false,
                    Ai = JsonSerializer.SerializeToElement(new { description = "top right" }),
                },
                Volume,
            ]);

        var diff = DynamicVersionDiff.Compare(Move(), to);

        diff.Cosmetic.ShouldBeTrue();
        diff.Changes.ShouldAllBe(c => c.Cosmetic);
        diff.Changes.Where(c => c.PropertyId == NumberId).Select(c => c.Kind).ShouldBe(
            [
                DynamicChangeKind.TitleChanged, DynamicChangeKind.DescriptionChanged, DynamicChangeKind.OrderChanged, DynamicChangeKind.GroupChanged,
                DynamicChangeKind.ListDefaultChanged, DynamicChangeKind.AiHintChanged,
            ],
            ignoreOrder: true);
        // the groups themselves: a title, one gone, one new
        diff.Changes.Where(c => c.PropertyId == Guid.Empty).ShouldAllBe(c => c.Kind == DynamicChangeKind.GroupChanged);
        diff.Changes.Where(c => c.PropertyId == Guid.Empty).Select(c => c.Name).ShouldBe(["General", "More", "Later"], ignoreOrder: true);
        // the place in the list says nothing, and neither does the column a publish gave
        diff.Changes.ShouldNotContain(c => c.PropertyId == CustomerId || c.PropertyId == VolumeId);
        DynamicVersionDiff.Compare(Move(), Move(Volume with { ColumnId = Guid.CreateVersion7() }, Customer, Number)).Changes.ShouldBeEmpty();
        DynamicVersionDiff.Compare(Move(), Move()).Cosmetic.ShouldBeTrue();
    }

    [Theory]
    [InlineData("type", DynamicChangeKind.Retyped)]
    [InlineData("required", DynamicChangeKind.RequiredChanged)]
    [InlineData("formula", DynamicChangeKind.FormulaChanged)]
    [InlineData("removal", DynamicChangeKind.Removed)]
    [InlineData("relation", DynamicChangeKind.RelationChanged)]
    [InlineData("belongs to", DynamicChangeKind.RelationChanged)]
    [InlineData("added", DynamicChangeKind.Added)]
    [InlineData("renamed", DynamicChangeKind.Renamed)]
    [InlineData("length", DynamicChangeKind.RuleChanged)]
    [InlineData("unique", DynamicChangeKind.RuleChanged)]
    [InlineData("dialog", DynamicChangeKind.RuleChanged)]
    [InlineData("choices", DynamicChangeKind.RuleChanged)]
    [InlineData("unknown member", DynamicChangeKind.RuleChanged)]
    public void A_type_required_formula_removal_or_relation_change_is_not_cosmetic(string what, DynamicChangeKind kind)
    {
        var to = what switch
        {
            "type" => Move(Number, Volume with { Type = DynamicPropertyType.Number }, Customer),
            "required" => Move(Number with { Required = RequiredMode.Warn }, Volume, Customer),
            "formula" => Move(Number, Volume with { Formula = "1+1" }, Customer),
            "removal" => Move(Number, Customer),
            "relation" => Move(Number, Volume, Customer with { Reference = new DynamicReference("Suppliers") }),
            "belongs to" => Move(Number, Volume, Customer with { Reference = new DynamicReference("Customers", true) }),
            "added" => Move(Number, Volume, Customer, new DynamicPropertyDefinition(Guid.CreateVersion7(), "Note", DynamicPropertyType.LongText)),
            "renamed" => Move(Number with { Name = "Reference" }, Volume, Customer),
            "length" => Move(Number with { MaxLength = 300 }, Volume, Customer),
            "unique" => Move(Number with { Unique = true }, Volume, Customer),
            "dialog" => Move(Number with { ShowInDialog = false }, Volume, Customer),
            "choices" => Move(Number with { Choices = [new DynamicChoice("a", Texts("A"))] }, Volume, Customer),
            "unknown member" => Move(Number with { Extra = new DynamicExtraMembers { ["mask"] = JsonSerializer.SerializeToElement("##") } }, Volume, Customer),
            _ => throw new ArgumentOutOfRangeException(nameof(what)),
        };

        var diff = DynamicVersionDiff.Compare(Move(), to);

        diff.Cosmetic.ShouldBeFalse();
        var change = diff.Changes.ShouldHaveSingleItem();
        change.Kind.ShouldBe(kind);
        change.Cosmetic.ShouldBeFalse();
    }

    [Fact]
    public void A_member_of_a_group_this_library_does_not_know_is_not_cosmetic()
    {
        static DynamicSchemaDefinition With(string? collapsed) => new(
            [new DynamicGroupDefinition("General", Texts("General"), 1) { Extra = collapsed is null ? null : new DynamicExtraMembers { ["collapsed"] = JsonSerializer.SerializeToElement(collapsed) } }], [Number]);

        foreach (var (from, to) in new[] { (With(null), With("yes")), (With("yes"), With("no")), (With("yes"), With(null)), (new DynamicSchemaDefinition(properties: [Number with { Group = null }]), With("yes") with { Properties = [Number with { Group = null }] }) })
        {
            var diff = DynamicVersionDiff.Compare(from, to);

            diff.Cosmetic.ShouldBeFalse();
            diff.Changes.ShouldContain(c => c.Kind == DynamicChangeKind.RuleChanged && c.PropertyId == Guid.Empty && c.Name == "General" && !c.Cosmetic);
        }

        DynamicVersionDiff.Compare(With("yes"), With("yes")).Changes.ShouldBeEmpty();
    }

    [Fact]
    public void A_definition_of_a_newer_library_is_not_compared()
    {
        var newer = DynamicDefinitionJson.Parse(DynamicDefinitionJson.Serialize(Move()).Replace("\"format\":1", "\"format\":2", StringComparison.Ordinal));
        newer.IsNewer.ShouldBeTrue();

        // the same members: without the check it would be "nothing changed, cosmetic"
        Should.Throw<DynamicDefinitionNewerException>(() => DynamicVersionDiff.Compare(newer, Move())).Code.ShouldBe("dynamic.definition_newer");
        Should.Throw<DynamicDefinitionNewerException>(() => DynamicVersionDiff.Compare(Move(), newer));
        Should.Throw<DynamicDefinitionNewerException>(() => DynamicVersionDiff.Compare(null, newer));
    }

    [Fact]
    public void A_change_says_what_it_was_and_what_it_is()
    {
        var diff = DynamicVersionDiff.Compare(Move(), Move(Number with { Name = "Reference", Required = RequiredMode.Block }, Volume with { Type = DynamicPropertyType.Number }));

        diff.Changes.ShouldBe(
            [
                new DynamicChange(DynamicChangeKind.Renamed, NumberId, "Reference", "Number", "Reference", false),
                new DynamicChange(DynamicChangeKind.RequiredChanged, NumberId, "Reference", "No", "Block", false),
                new DynamicChange(DynamicChangeKind.Retyped, VolumeId, "Volume", "Text", "Number", false),
                new DynamicChange(DynamicChangeKind.Removed, CustomerId, "Customer", "Reference", null, false),
            ],
            ignoreOrder: true);
    }

    [Fact]
    public void The_first_version_adds_every_property()
    {
        var diff = DynamicVersionDiff.Compare(null, Move());

        diff.Cosmetic.ShouldBeFalse();
        diff.Changes.Where(c => c.Kind == DynamicChangeKind.Added).Select(c => c.Name).ShouldBe(["Number", "Volume", "Customer"], ignoreOrder: true);
        // also one without a property: there is no version it could be applied to
        DynamicVersionDiff.Compare(null, DynamicSchemaDefinition.Empty).ShouldSatisfyAllConditions(d => d.Changes.ShouldBeEmpty(), d => d.First.ShouldBeTrue(), d => d.Cosmetic.ShouldBeFalse());
        DynamicVersionDiff.Compare(DynamicSchemaDefinition.Empty, DynamicSchemaDefinition.Empty).Cosmetic.ShouldBeTrue();
    }

    [Fact]
    public void Equal_definitions_are_those_with_the_same_canonical_text()
    {
        var text = DynamicDefinitionJson.Serialize(Move(Number with { Titles = new Dictionary<string, string> { ["en"] = "Number", ["de"] = "Nummer" } }));
        // as another writer may have stored it: other order of the languages, spaces, a member in another place
        var other = text.Replace("{\"de\":\"Nummer\",\"en\":\"Number\"}", "{ \"en\": \"Number\", \"de\": \"Nummer\" }", StringComparison.Ordinal).Replace("{\"format\":1,", "{", StringComparison.Ordinal);
        other.ShouldNotBe(text);

        DynamicVersionDiff.Same(text, other).Value.ShouldBeTrue();
        DynamicVersionDiff.Same(text, DynamicDefinitionJson.Serialize(Move())).Value.ShouldBeFalse();
        // the records themselves are never compared: two reads of one text are not equal as records
        DynamicDefinitionJson.Parse(text).ShouldNotBe(DynamicDefinitionJson.Parse(text));
    }

    [Fact]
    public void The_columns_an_installation_gave_are_no_part_of_the_comparison()
    {
        // two installations published the same versions: each made its own column ids
        string At(DynamicSchemaDefinition definition) => DynamicDefinitionJson.Serialize(definition with { Properties = [.. definition.Properties.Select(p => p with { ColumnId = Guid.CreateVersion7() })] });
        var (one, two) = (Move(Number), Move(Number, Volume));
        var (here, there) = ((string[])[At(one), At(two)], (string[])[At(one), At(two), At(Move())]);
        here[0].ShouldNotBe(there[0]);

        DynamicVersionDiff.Same(here[0], there[0]).Value.ShouldBeTrue();
        DynamicVersionDiff.Same(here[0], there[1]).Value.ShouldBeFalse();
        DynamicVersionDiff.IsPrefix(here, there).Value.ShouldBeTrue();
        DynamicVersionDiff.IsPrefix(there, here).Value.ShouldBeFalse();
        // the text itself keeps them
        DynamicVersionDiff.Canonical(here[0]).Value.ShouldBe(here[0]);
    }

    [Theory]
    [InlineData("""{"format":2,"groups":[],"properties":[]}""", "dynamic.definition_newer", ErrorKind.Conflict)]
    [InlineData("""{"format":2,"properties":[{"id":"0196b2a0-0000-7000-8000-000000000001","name":"Number","type":"Hologram"}]}""", "dynamic.definition_newer", ErrorKind.Conflict)]
    [InlineData("""{"properties":[{"id":"0196b2a0-0000-7000-8000-000000000001","name":"Number","type":"Hologram"}]}""", "dynamic.definition_invalid", ErrorKind.Validation)]
    [InlineData("""{"properties":[null]}""", "dynamic.definition_invalid", ErrorKind.Validation)]
    [InlineData("no json", "dynamic.definition_invalid", ErrorKind.Validation)]
    public void A_newer_or_broken_definition_is_never_compared(string text, string code, ErrorKind kind)
    {
        var good = DynamicDefinitionJson.Serialize(Move());

        foreach (var result in new[] { DynamicVersionDiff.Same(good, text), DynamicVersionDiff.Same(text, good), DynamicVersionDiff.Same(text, text), DynamicVersionDiff.IsPrefix([good], [good, text]), DynamicVersionDiff.IsPrefix([text], [text]) })
        {
            result.IsSuccess.ShouldBeFalse();
            result.Error!.Code.ShouldBe(code);
            result.Error.Kind.ShouldBe(kind);
        }
    }

    [Fact]
    public void A_history_continues_another_when_it_starts_with_the_same_versions()
    {
        var (one, two, three) = (DynamicDefinitionJson.Serialize(Move(Number)), DynamicDefinitionJson.Serialize(Move(Number, Volume)), DynamicDefinitionJson.Serialize(Move()));
        var spaced = one.Replace("\"groups\":", " \"groups\" : ", StringComparison.Ordinal);

        DynamicVersionDiff.IsPrefix([one, two], [spaced, two, three]).Value.ShouldBeTrue();
        DynamicVersionDiff.IsPrefix([one, two], [one, two]).Value.ShouldBeTrue();
        DynamicVersionDiff.IsPrefix([], [one]).Value.ShouldBeTrue();
        DynamicVersionDiff.IsPrefix([one, two], [one]).Value.ShouldBeFalse();
        DynamicVersionDiff.IsPrefix([one, two], [one, three, two]).Value.ShouldBeFalse();
        DynamicVersionDiff.IsPrefix([two], [one, two]).Value.ShouldBeFalse();
    }
}
