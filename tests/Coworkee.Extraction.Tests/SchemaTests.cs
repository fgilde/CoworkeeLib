using System.Text.Json;
using Coworkee.Contracts.Extraction;
using Coworkee.OData;
using Coworkee.OData.Transfer;
using Microsoft.Extensions.DependencyInjection;

namespace Coworkee.Extraction.Tests;

/// <summary>The schema builders, their JSON and the JSON schema the AI gets.</summary>
public sealed class SchemaTests(ExtractionApp app)
{
    [Fact]
    public void A_type_gives_labels_hints_types_allowed_values_and_line_items()
    {
        var schema = ExtractionSchema.For<Invoice>("invoice");

        schema.Key.ShouldBe("invoice");
        schema.Title.ShouldBe("Invoice");
        schema.Fields.Select(f => (f.Name, f.Type)).ShouldBe(
        [
            ("number", ExtractionFieldType.Text), ("date", ExtractionFieldType.Date), ("total", ExtractionFieldType.Money), ("kind", ExtractionFieldType.Enum),
            ("lines", ExtractionFieldType.Items),
        ]);
        var number = schema.Fields[0];
        (number.Label, number.Required, number.Aliases!.Single(), number.Examples!.Single()).ShouldBe(("Invoice number", true, "Inv. no.", "RE-2026-0042"));
        schema.Fields[1].Description.ShouldBe("The day the invoice was written.");
        schema.Fields[3].AllowedValues.ShouldBe(["Invoice", "CreditNote"]);
        schema.Fields[4].Fields!.Select(f => (f.Name, f.Label, f.Type)).ShouldBe([("text", "Text", ExtractionFieldType.Text), ("amount", "Amount", ExtractionFieldType.Number)]);
        schema.Problem().ShouldBeNull();
    }

    [Fact]
    public void The_json_schema_lists_every_field_nullable_and_closed()
    {
        var json = ExtractionSchema.For<Invoice>().ToJsonSchema();

        json.GetProperty("type").GetString().ShouldBe("object");
        json.GetProperty("additionalProperties").GetBoolean().ShouldBeFalse();
        json.GetProperty("required").EnumerateArray().Select(e => e.GetString()).ShouldBe(["number", "date", "total", "kind", "lines"]);
        var properties = json.GetProperty("properties");
        properties.GetProperty("number").GetProperty("type").EnumerateArray().Select(e => e.GetString()).ShouldBe(["string", "null"]);
        properties.GetProperty("number").GetProperty("description").GetString()!.ShouldContain("Also called: Inv. no.");
        properties.GetProperty("total").GetProperty("type")[0].GetString().ShouldBe("number");
        properties.GetProperty("date").GetProperty("description").GetString()!.ShouldContain("yyyy-MM-dd");
        properties.GetProperty("kind").GetProperty("enum").EnumerateArray().Select(e => e.ValueKind == JsonValueKind.Null ? null : e.GetString()).ShouldBe(["Invoice", "CreditNote", null]);
        var lines = properties.GetProperty("lines");
        lines.GetProperty("type").GetString().ShouldBe("array");
        lines.GetProperty("items").GetProperty("required").EnumerateArray().Select(e => e.GetString()).ShouldBe(["text", "amount"]);
        lines.GetProperty("items").GetProperty("additionalProperties").GetBoolean().ShouldBeFalse();
    }

    [Fact]
    public void A_schema_survives_json_and_its_key_follows_the_fields()
    {
        var schema = ExtractionSchema.For<Invoice>();

        var copy = JsonSerializer.Deserialize<ExtractionSchema>(JsonSerializer.Serialize(schema))!;

        copy.Fields.Count.ShouldBe(schema.Fields.Count);
        copy.Fields[4].Fields!.Count.ShouldBe(2);
        copy.EffectiveKey.ShouldBe(schema.EffectiveKey);
        copy.EffectiveKey.ShouldStartWith("schema-");
        (schema with { Fields = [.. schema.Fields.Take(2)] }).EffectiveKey.ShouldNotBe(schema.EffectiveKey);
        (schema with { Key = "invoice" }).EffectiveKey.ShouldBe("invoice");
        ExtractionSchema.Auto("freight papers").ShouldSatisfyAllConditions(a => a.IsAuto.ShouldBeTrue(), a => a.EffectiveKey.ShouldBe("auto"), a => a.Problem().ShouldBeNull());
        JsonSerializer.Serialize(ExtractionSchema.Auto()).ShouldContain("\"auto\":true");
    }

    [Theory]
    [InlineData("", "The schema has no fields.")]
    [InlineData("1st", "'1st' is no field name")]
    [InlineData("twice", "given twice")]
    [InlineData("empty list", "lists entries without fields")]
    [InlineData("enum", "names no allowed values")]
    public void Problems_of_hand_written_fields_are_named(string kind, string problem)
    {
        ExtractionField Text(string name) => new() { Name = name, Label = name };
        IReadOnlyList<ExtractionField> fields = kind switch
        {
            "" => [],
            "1st" => [Text("1st")],
            "twice" => [Text("a"), Text("A")],
            "empty list" => [new ExtractionField { Name = "lines", Label = "Lines", Type = ExtractionFieldType.Items }],
            _ => [new ExtractionField { Name = "kind", Label = "Kind", Type = ExtractionFieldType.Enum }],
        };

        new ExtractionSchema { Fields = fields }.Problem()!.ShouldContain(problem);
    }

    [Fact]
    public async Task An_import_target_gives_one_list_of_records_with_its_labels_and_the_lookup_names()
    {
        var setup = await app.SetupAsync();
        await app.WithServicesAsync(setup.AdminUserId, setup.TenantId, async services =>
        {
            var db = services.GetRequiredService<ExtractionTestDbContext>();
            db.AddRange(new Brand { Name = "Zebra" }, new Brand { Name = "Acme" });
            await db.SaveChangesAsync();
            return 0;
        });

        var schema = await app.WithServicesAsync(setup.AdminUserId, setup.TenantId, services =>
        {
            var import = services.GetRequiredService<ODataEntityRegistry>().FindImport("Parcels")!;
            return ExtractionSchema.OfAsync(import, services, TestContext.Current.CancellationToken);
        });

        schema.Key.ShouldBe("import-parcels");
        var records = schema.Fields.ShouldHaveSingleItem();
        (records.Name, records.Type).ShouldBe((ImportExtractionSchemas.RowsField, ExtractionFieldType.Items));
        records.Fields!.Select(f => (f.Name, f.Label, f.Type, f.Required)).ShouldBe(
        [
            ("Name", "Name", ExtractionFieldType.Text, true), ("Weight", "Weight", ExtractionFieldType.Number, false), ("DueOn", "Due on", ExtractionFieldType.Date, false),
            ("BrandId", "Brand", ExtractionFieldType.Text, false),
        ]);
        records.Fields![3].AllowedValues.ShouldBe(["Acme", "Zebra"]);
        schema.Problem().ShouldBeNull();

        // without services: the same fields, the lookup without its names
        var registry = app.App.Services.GetRequiredService<ODataEntityRegistry>();
        ExtractionSchema.Of(registry.FindImport("Parcels")!, registry).Fields[0].Fields![3].AllowedValues.ShouldBeNull();
    }
}
