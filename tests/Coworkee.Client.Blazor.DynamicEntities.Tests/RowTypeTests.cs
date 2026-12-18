using System.Text.Json;
using Coworkee.Client.Blazor.DynamicEntities.Runtime;
using Coworkee.Contracts;
using Coworkee.Contracts.DynamicEntities;

namespace Coworkee.Client.Blazor.DynamicEntities.Tests;

public sealed class RowTypeTests : DynamicTestBase
{
    private readonly DynamicRowTypes _types = new();

    [Fact]
    public void A_schema_becomes_a_row_type_with_its_members()
    {
        var type = _types.For(Schemas.Move());

        (type.Name, type.FullName, type.BaseType).ShouldBe(("Move", "Coworkee.Dynamic.Move", typeof(DynamicRow)));
        Type? Member(string name) => type.GetProperty(name)?.PropertyType;
        (Member("Number"), Member("Volume"), Member("CustomerId"), Member("PriceCurrency"), Member("Price"), Member("Day"))
            .ShouldBe((typeof(string), typeof(decimal?), typeof(Guid?), typeof(string), typeof(decimal?), typeof(DateOnly?)));
        // the columns of an older version under the members the server gives them, and the navigation next to a reference's key
        (Member("Volume_Old"), Member("Note_Old"), Member("Customer")).ShouldBe((typeof(long?), typeof(string), typeof(DynamicRowTitle)));
        // what every record has comes from the base
        type.GetProperty("Id")!.DeclaringType.ShouldBe(typeof(DynamicRow));
        // "belongs to" has its value in OwnerId: no member of its own
        _types.For(Schemas.Contact()).GetProperties().Select(p => p.Name).ShouldBe(["Name", "Id", "SchemaVersion", "OwnerId", "Display", "CreatedAt", "ModifiedAt"], ignoreOrder: true);
    }

    [Fact]
    public void The_same_shape_gives_the_same_type_and_a_new_property_a_new_one()
    {
        var type = _types.For(Schemas.Move());

        // titles and rules are no part of the shape
        _types.For(Schemas.Move(DynamicGroupingStyle.Tabs) with { Titles = new Dictionary<string, string> { ["en"] = "Relocations" } }).ShouldBeSameAs(type);

        var grown = _types.For(Schemas.Move(more: Schemas.Property(40, "Weight", DynamicPropertyType.Number)));
        grown.ShouldNotBeSameAs(type);
        grown.GetProperty("Weight").ShouldNotBeNull();
        type.GetProperty("Weight").ShouldBeNull();
        // both shapes live side by side under the same name
        (grown.FullName, _types.For(Schemas.Move())).ShouldBe((type.FullName, type));
    }

    [Fact]
    public void The_full_name_has_no_random_part()
    {
        var other = new DynamicRowTypes().For(Schemas.Move());

        other.ShouldNotBeSameAs(_types.For(Schemas.Move()));
        other.FullName.ShouldBe(_types.For(Schemas.Move()).FullName);
        other.GetProperties().Select(p => $"{p.Name}:{p.PropertyType}").ShouldBe(_types.For(Schemas.Move()).GetProperties().Select(p => $"{p.Name}:{p.PropertyType}"));
    }

    [Fact]
    public void A_row_deserializes_from_the_odata_json()
    {
        var customer = Guid.NewGuid();
        var json = $$"""{"Id":"6f1b7c1e-3a59-4c43-9d55-0d7c3f0c2a11","SchemaVersion":2,"Display":"M-1","Number":"M-1","Volume":7.5,"Day":"2026-12-18","Price":12.5,"PriceCurrency":"EUR","CustomerId":"{{customer}}","Customer":{"Id":"{{customer}}","Display":"Acme"},"Unknown":1}""";

        var row = (DynamicRow)JsonSerializer.Deserialize(json, _types.For(Schemas.Move()), CoworkeeJson.Web)!;

        (row.Id, row.SchemaVersion, row.Display).ShouldBe((Guid.Parse("6f1b7c1e-3a59-4c43-9d55-0d7c3f0c2a11"), 2, "M-1"));
        object? Value(string member) => row.GetType().GetProperty(member)!.GetValue(row);
        (Value("Number"), Value("Volume"), Value("Day"), Value("Price"), Value("PriceCurrency"), Value("CustomerId"))
            .ShouldBe(("M-1", 7.5m, new DateOnly(2026, 12, 18), 12.5m, "EUR", customer));
        ((DynamicRowTitle)Value("Customer")!).Display.ShouldBe("Acme");
    }

    [Fact]
    public async Task Values_of_a_row_follow_the_records_version()
    {
        var set = (await Client.SetAsync("Moves"))!;
        var row = (DynamicRow)JsonSerializer.Deserialize("""{"SchemaVersion":1,"Number":"M-1","Volume_Old":7,"Volume":9.5,"Note_Old":"fragile"}""", set.RowType, CoworkeeJson.Web)!;

        // a record of version 1 has its volume in the old column, and a note instead of a reference
        (Client.Get(row, "Volume"), Client.Get(row, "Note"), Client.Get(row, "Reference"), Client.Get(row, "number")).ShouldBe((7L, "fragile", null, "M-1"));
        var values = Client.Values(row, 1);
        values.Keys.ShouldBe(["Number", "Volume", "Note", "Customer"]);
        (values["Volume"].GetInt64(), values["Note"].GetString(), values["Customer"].ValueKind).ShouldBe((7, "fragile", JsonValueKind.Null));

        Client.Set(row, "Volume", 8L);
        Client.Set(row, "Reference", "no property of version 1");
        (set.RowType.GetProperty("Volume_Old")!.GetValue(row), set.RowType.GetProperty("Volume")!.GetValue(row), set.RowType.GetProperty("Reference")!.GetValue(row)).ShouldBe((8L, 9.5m, null));

        // the same names lead to the members of version 2 in a record of version 2
        row.SchemaVersion = 2;
        Client.Get(row, "Volume").ShouldBe(9.5m);
        Client.Set(row, "PriceCurrency", "EUR");
        Client.Set(row, "Customer", Guid.Empty);
        var current = Client.Values(row, 2);
        (current["Volume"].GetDecimal(), current["PriceCurrency"].GetString(), current["Customer"].GetGuid(), current["Day"].ValueKind).ShouldBe((9.5m, "EUR", Guid.Empty, JsonValueKind.Null));
    }

    [Fact]
    public async Task A_row_to_edit_has_the_values_of_its_record_and_a_new_one_the_defaults()
    {
        var set = (await Client.SetAsync("move"))!;
        var owner = Guid.NewGuid();

        var created = Client.Row(set, ownerId: owner);
        (created.Id, created.SchemaVersion, created.OwnerId, Client.Get(created, "Day"), Client.Get(created, "Number")).ShouldBe((Guid.Empty, 2, owner, new DateOnly(2026, 12, 18), null));

        var id = Guid.NewGuid();
        var record = new DynamicRecordDto(id, 1, 7, "M-1", null, new Dictionary<string, JsonElement>
        {
            ["Number"] = JsonSerializer.SerializeToElement("M-1"), ["Volume"] = JsonSerializer.SerializeToElement(7), ["Gone"] = JsonSerializer.SerializeToElement("x"),
        }, []);
        var stored = Client.Row(set, record);
        (stored.Id, stored.SchemaVersion, stored.Display, Client.Get(stored, "Number"), Client.Get(stored, "Volume"), Client.Get(stored, "Day")).ShouldBe((id, 1, "M-1", "M-1", 7L, null));
    }
}
