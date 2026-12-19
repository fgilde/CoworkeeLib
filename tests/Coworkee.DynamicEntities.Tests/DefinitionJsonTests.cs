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
    public void Members_the_library_does_not_know_survive_at_every_level()
    {
        const string written = """
            {"format":1,"groups":[{"name":"General","titles":{"en":"General"},"order":1,"collapsed":true}],"properties":[{"id":"0196b2a0-0000-7000-8000-000000000001","name":"Customer","type":"Reference","choices":[{"value":"a","titles":{},"color":"red"}],"reference":{"target":"Customer","belongsTo":true,"onDelete":"keep"},"Zeta":1,"alpha":{"b":[1,2]}}],"later":{"a":1}}
            """;

        var read = DynamicDefinitionJson.Parse(written);
        var text = DynamicDefinitionJson.Serialize(read);

        text.ShouldEndWith("""
            "choices":[{"value":"a","titles":{},"color":"red"}],"reference":{"target":"Customer","belongsTo":true,"onDelete":"keep"},"Zeta":1,"alpha":{"b":[1,2]}}],"later":{"a":1}}
            """);
        text.ShouldContain("\"order\":1,\"collapsed\":true}]");
        read = DynamicDefinitionJson.Parse(text);
        read.Extra!["later"].GetProperty("a").GetInt32().ShouldBe(1);
        read.Groups[0].Extra!["collapsed"].GetBoolean().ShouldBeTrue();
        read.Properties[0].Extra!.Keys.ShouldBe(["Zeta", "alpha"]);
        read.Properties[0].Reference!.Extra!["onDelete"].GetString().ShouldBe("keep");
        read.Properties[0].Choices![0].Extra!["color"].GetString().ShouldBe("red");
        DynamicDefinitionJson.Serialize(read).ShouldBe(text);
        // a change of this library keeps them
        DynamicDefinitionJson.Serialize(read with { Groups = [read.Groups[0] with { Order = 2 }] }).ShouldBe(text.Replace("\"order\":1", "\"order\":2", StringComparison.Ordinal));
        // wherever a writer put them, they are written last and in ordinal order
        var moved = text.Replace("\"Zeta\":1,\"alpha\":{\"b\":[1,2]}", "\"alpha\":{\"b\":[1,2]},\"Zeta\":1", StringComparison.Ordinal)
            .Replace("{\"format\":1,", "{\"later\":{\"a\":1},\"format\":1,", StringComparison.Ordinal).Replace("}],\"later\":{\"a\":1}}", "}]}", StringComparison.Ordinal);
        moved.ShouldNotBe(text);
        moved.ShouldStartWith("{\"later\"");
        moved.ShouldContain("\"alpha\":{\"b\":[1,2]},\"Zeta\":1");
        DynamicDefinitionJson.Serialize(DynamicDefinitionJson.Parse(moved)).ShouldBe(text);
    }

    [Fact]
    public void A_definition_without_lists_is_empty_and_has_the_current_format()
    {
        var read = DynamicDefinitionJson.Parse("{}");

        read.ShouldSatisfyAllConditions(d => d.Groups.ShouldBeEmpty(), d => d.Properties.ShouldBeEmpty(), d => d.Format.ShouldBe(1), d => d.IsNewer.ShouldBeFalse(), d => d.Extra.ShouldBeNull());
        DynamicDefinitionJson.Serialize(read).ShouldBe("{\"format\":1,\"groups\":[],\"properties\":[]}");
        DynamicDefinitionJson.Serialize(DynamicSchemaDefinition.Empty).ShouldBe("{\"format\":1,\"groups\":[],\"properties\":[]}");
    }

    [Fact]
    public void A_definition_of_a_higher_format_is_read_and_never_written()
    {
        const string text = """{"format":2,"groups":[],"properties":[{"id":"0196b2a0-0000-7000-8000-000000000001","name":"Number","type":"Text","mask":"##"}],"views":[]}""";

        var read = DynamicDefinitionJson.Parse(text);

        read.ShouldSatisfyAllConditions(d => d.Format.ShouldBe(2), d => d.IsNewer.ShouldBeTrue(), d => d.Properties.ShouldHaveSingleItem().Name.ShouldBe("Number"));
        Should.Throw<DynamicDefinitionNewerException>(() => DynamicDefinitionJson.Serialize(read)).Code.ShouldBe("dynamic.definition_newer");
        // nor a change made here, cosmetic or not
        Should.Throw<DynamicDefinitionNewerException>(() => DynamicDefinitionJson.Serialize(read with { Groups = [new DynamicGroupDefinition("General", new Dictionary<string, string>(), 1)] }));
        DynamicDefinitionJson.NewerCode.ShouldBe("dynamic.definition_newer");
        DynamicDefinitionJson.CurrentFormat.ShouldBe(1);
    }

    [Theory]
    [InlineData("\"type\":\"Hologram\"")]
    [InlineData("\"type\":\"text\"")]
    [InlineData("\"type\":\"Text\",\"required\":\"Always\"")]
    [InlineData("\"type\":\"Text\",\"facet\":\"Tree\"")]
    public void A_name_of_an_enum_this_library_does_not_know_is_a_newer_definition_only_in_a_higher_format(string members)
    {
        var properties = $$"""[{"id":"0196b2a0-0000-7000-8000-000000000001","name":"Number",{{members}}}]""";

        Should.Throw<DynamicDefinitionNewerException>(() => DynamicDefinitionJson.Parse($$"""{"format":2,"properties":{{properties}}}""")).Code.ShouldBe("dynamic.definition_newer");
        Should.Throw<DynamicDefinitionNewerException>(() => DynamicDefinitionJson.Parse($$"""{"properties":{{properties}},"Format":3}"""));
        // in this library's own format it is a mistake of the writer: the message names what is allowed, not an update
        foreach (var text in new[] { $$"""{"properties":{{properties}}}""", $$"""{"format":1,"properties":{{properties}}}""" })
        {
            var refused = Should.Throw<JsonException>(() => DynamicDefinitionJson.Parse(text));
            refused.ShouldNotBeOfType<DynamicDefinitionNewerException>();
            refused.Message.ShouldNotContain("Update");
            refused.Message.ShouldContain(members.Contains("required", StringComparison.Ordinal) ? "No, Warn, Block" : members.Contains("facet", StringComparison.Ordinal) ? "Off, Values, Range" : "Text, LongText, Number");
        }

        // a request body does not pass Parse: the same message
        Should.Throw<JsonException>(() => JsonSerializer.Deserialize<DynamicSchemaDefinition>($$"""{"format":2,"properties":{{properties}}}""", JsonSerializerOptions.Web))
            .Message.ShouldContain("Allowed");
    }

    [Fact]
    public void A_text_with_a_member_named_extra_is_refused_when_it_is_read()
    {
        // the serializer puts "extra" among the unknown members, under the name of the member that holds them
        foreach (var text in new[]
                 {
                     """{"extra":1}""", """{"groups":[{"name":"General","titles":{},"order":1,"Extra":{}}]}""",
                     """{"properties":[{"id":"0196b2a0-0000-7000-8000-000000000001","name":"Number","type":"Text","extra":null}]}""",
                 })
        {
            Should.Throw<JsonException>(() => DynamicDefinitionJson.Parse(text)).Message.ShouldContain("xtra");
        }

        Should.Throw<JsonException>(() => DynamicDefinitionJson.ParseColumns($$"""[{"id":"{{NumberId}}","propertyId":"{{VolumeId}}","name":"Number","type":"Text","maxLength":30,"sinceVersion":1,"extra":1}]""")).Message.ShouldContain("extra");
    }

    [Fact]
    public void The_members_an_extra_key_may_not_be_named_like_are_all_members_of_the_record()
    {
        // written out for the trimmed client; this is what keeps the lists true
        var known = (IReadOnlyDictionary<Type, string[]>)typeof(DynamicDefinitionJson).GetProperty("Known", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!.GetValue(null)!;

        known.Keys.ShouldBe([typeof(DynamicSchemaDefinition), typeof(DynamicGroupDefinition), typeof(DynamicChoice), typeof(DynamicReference), typeof(DynamicTimeSeries), typeof(DynamicColumn), typeof(DynamicPropertyDefinition)], ignoreOrder: true);
        foreach (var (record, names) in known)
        {
            names.ShouldBe(record.GetProperties(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance).Select(p => p.Name), ignoreOrder: true, record.Name);
        }
    }

    [Fact]
    public void A_column_of_a_type_this_library_does_not_know_is_no_column_list()
    {
        var text = $$"""[{"id":"{{NumberId}}","propertyId":"{{VolumeId}}","name":"Number","type":"Hologram","maxLength":null,"sinceVersion":1}]""";

        // the list has no format: "newer" is said by the definitions of the schema, never by its columns
        var refused = Should.Throw<JsonException>(() => DynamicDefinitionJson.ParseColumns(text));
        refused.GetType().ShouldBe(typeof(JsonException));
        refused.Message.ShouldContain("Allowed: Text, LongText");
        // and a definition in this library's format: the same plain exception
        Should.Throw<JsonException>(() => DynamicDefinitionJson.Parse($$"""{"properties":[{"id":"{{NumberId}}","name":"Number","type":"Hologram"}]}""")).GetType().ShouldBe(typeof(JsonException));
    }

    [Fact]
    public void A_column_keeps_members_a_newer_library_added()
    {
        var text = $$"""[{"id":"{{NumberId}}","propertyId":"{{VolumeId}}","name":"Number","type":"Text","maxLength":30,"sinceVersion":1,"belongsTo":false,"collation":"de","Zeta":[1]}]""";

        var columns = DynamicDefinitionJson.ParseColumns(text);

        columns.ShouldHaveSingleItem().Extra!.Keys.ShouldBe(["Zeta", "collation"]);
        // written last, in ordinal order, also by a copy
        var written = DynamicDefinitionJson.SerializeColumns([columns[0] with { SinceVersion = 2 }]);
        written.ShouldBe(text.Replace("\"sinceVersion\":1", "\"sinceVersion\":2", StringComparison.Ordinal).Replace("\"collation\":\"de\",\"Zeta\":[1]", "\"Zeta\":[1],\"collation\":\"de\"", StringComparison.Ordinal));
        DynamicDefinitionJson.SerializeColumns(DynamicDefinitionJson.ParseColumns(written)).ShouldBe(written);
        DynamicDefinitionJson.ParseColumns("[]").ShouldBeEmpty();
        Should.Throw<JsonException>(() => DynamicDefinitionJson.ParseColumns("[null]"));
        Should.Throw<JsonException>(() => DynamicDefinitionJson.ParseColumns("null"));
    }

    [Theory]
    [InlineData("root", "Groups")]
    [InlineData("root", "format")]
    [InlineData("group", "ORDER")]
    [InlineData("property", "name")]
    [InlineData("property", "Type")]
    [InlineData("property", "columnId")]
    [InlineData("choice", "value")]
    [InlineData("reference", "belongsto")]
    [InlineData("column", "propertyId")]
    public void An_extra_member_named_like_a_member_of_the_record_is_never_written(string level, string key)
    {
        var extra = new DynamicExtraMembers { [key] = JsonSerializer.SerializeToElement(1) };
        var property = new DynamicPropertyDefinition(NumberId, "Number", DynamicPropertyType.Choice)
        {
            Extra = level == "property" ? extra : null,
            Choices = [new DynamicChoice("a", new Dictionary<string, string>()) { Extra = level == "choice" ? extra : null }],
            Reference = new DynamicReference("Customer") { Extra = level == "reference" ? extra : null },
        };
        var definition = new DynamicSchemaDefinition([new DynamicGroupDefinition("General", new Dictionary<string, string>(), 1) { Extra = level == "group" ? extra : null }], [property])
        {
            Extra = level == "root" ? extra : null,
        };
        var column = new DynamicColumn(VolumeId, NumberId, "Number", DynamicPropertyType.Text, 30, 1) { Extra = level == "column" ? extra : null };

        if (level == "column")
        {
            Should.Throw<JsonException>(() => DynamicDefinitionJson.SerializeColumns([column])).Message.ShouldContain(key);
        }
        else
        {
            Should.Throw<JsonException>(() => DynamicDefinitionJson.Serialize(definition)).Message.ShouldContain(key);
        }

        // a member the record does not have is written
        extra.Clear();
        extra["later"] = JsonSerializer.SerializeToElement(1);
        DynamicDefinitionJson.Serialize(definition).ShouldContain(level == "column" ? "\"format\":1" : "\"later\":1");
        DynamicDefinitionJson.SerializeColumns([column]).ShouldContain(level == "column" ? "\"later\":1" : "\"sinceVersion\":1");
    }

    [Theory]
    [InlineData("\"type\":99")]
    [InlineData("\"type\":3")]
    [InlineData("\"type\":\"3\"")]
    [InlineData("\"type\":\"Text\",\"required\":2")]
    [InlineData("\"type\":\"Text\",\"facet\":1")]
    public void An_enum_written_as_a_number_is_refused_also_with_the_enum_converter_of_an_app(string members)
    {
        var text = $$"""{"properties":[{"id":"0196b2a0-0000-7000-8000-000000000001","name":"Number",{{members}}}]}""";
        var app = new JsonSerializerOptions(JsonSerializerDefaults.Web) { Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() } };

        Should.Throw<JsonException>(() => DynamicDefinitionJson.Parse(text));
        Should.Throw<JsonException>(() => JsonSerializer.Deserialize<DynamicSchemaDefinition>(text, app));
        Should.Throw<JsonException>(() => JsonSerializer.Deserialize<DynamicSchemaDefinition>(text, JsonSerializerOptions.Web));
        if (!members.Contains("\"3\"", StringComparison.Ordinal))
        {
            Should.Throw<JsonException>(() => DynamicDefinitionJson.Parse(text)).ShouldNotBeOfType<DynamicDefinitionNewerException>();
        }
    }

    [Fact]
    public void An_undefined_enum_value_is_not_written()
    {
        var definition = new DynamicSchemaDefinition(properties: [new DynamicPropertyDefinition(NumberId, "Number", (DynamicPropertyType)99)]);

        Should.Throw<JsonException>(() => DynamicDefinitionJson.Serialize(definition));
        Should.Throw<JsonException>(() => JsonSerializer.Serialize(DynamicSchemaJobStatus.Failed + 9, JsonSerializerOptions.Web));
        JsonSerializer.Serialize(DynamicSchemaJobKind.RemoveColumns, JsonSerializerOptions.Web).ShouldBe("\"RemoveColumns\"");
        Should.Throw<JsonException>(() => JsonSerializer.Deserialize<DynamicGroupingStyle>("1", JsonSerializerOptions.Web));
    }

    [Theory]
    [InlineData("""{"properties":[{"name":"Number","type":"Text"}]}""")]
    [InlineData("""{"properties":[{"id":"0196b2a0-0000-7000-8000-000000000001","type":"Text"}]}""")]
    [InlineData("""{"properties":[{"id":"0196b2a0-0000-7000-8000-000000000001","name":"Number"}]}""")]
    [InlineData("""{"properties":[{"id":"0196b2a0-0000-7000-8000-000000000001","name":null,"type":"Text"}]}""")]
    [InlineData("""{"properties":[{"id":null,"name":"Number","type":"Text"}]}""")]
    [InlineData("""{"properties":[null]}""")]
    [InlineData("""{"groups":[null]}""")]
    [InlineData("""{"groups":[{"titles":{},"order":1}]}""")]
    [InlineData("""{"groups":[{"name":"General","titles":{"en":null},"order":1}]}""")]
    [InlineData("""{"properties":[{"id":"0196b2a0-0000-7000-8000-000000000001","name":"Number","type":"Text","titles":null}]}""")]
    [InlineData("""{"properties":[{"id":"0196b2a0-0000-7000-8000-000000000001","name":"Number","type":"Choice","choices":[null]}]}""")]
    [InlineData("""{"properties":[{"id":"0196b2a0-0000-7000-8000-000000000001","name":"Number","type":"Reference","reference":{"belongsTo":true}}]}""")]
    [InlineData("""{"format":0}""")]
    [InlineData("null")]
    [InlineData("[]")]
    public void A_text_that_is_no_definition_is_refused(string text) =>
        Should.Throw<JsonException>(() => DynamicDefinitionJson.Parse(text)).ShouldNotBeOfType<DynamicDefinitionNewerException>();

    [Fact]
    public void The_other_stored_json_of_a_schema_round_trips_with_the_same_options()
    {
        var (a, b) = (Guid.Parse("0196b2a0-0000-7000-8000-0000000000a1"), Guid.Parse("0196b2a0-0000-7000-8000-0000000000a2"));
        IReadOnlyList<DynamicColumn> columns =
        [
            new(a, NumberId, "Number", DynamicPropertyType.Text, 30, 1),
            new(b, VolumeId, "Customer", DynamicPropertyType.Reference, null, 2, Target: "Customer", BelongsTo: true),
        ];

        var text = JsonSerializer.Serialize(columns, DynamicDefinitionJson.Options);

        text.ShouldBe($$"""[{"id":"{{a}}","propertyId":"{{NumberId}}","name":"Number","type":"Text","maxLength":30,"sinceVersion":1,"belongsTo":false},{"id":"{{b}}","propertyId":"{{VolumeId}}","name":"Customer","type":"Reference","maxLength":null,"sinceVersion":2,"target":"Customer","belongsTo":true}]""");
        JsonSerializer.Deserialize<IReadOnlyList<DynamicColumn>>(text, DynamicDefinitionJson.Options).ShouldBe(columns);
        // a column list written before the reference members existed
        JsonSerializer.Deserialize<IReadOnlyList<DynamicColumn>>(text.Replace(",\"belongsTo\":false", "", StringComparison.Ordinal), DynamicDefinitionJson.Options).ShouldBe(columns);
        Should.Throw<JsonException>(() => JsonSerializer.Deserialize<IReadOnlyList<DynamicColumn>>("""[{"name":"Number","type":"Text","sinceVersion":1}]""", DynamicDefinitionJson.Options));

        IReadOnlyList<Guid> tenants = [a, b];
        JsonSerializer.Deserialize<IReadOnlyList<Guid>>(JsonSerializer.Serialize(tenants, DynamicDefinitionJson.Options), DynamicDefinitionJson.Options).ShouldBe(tenants);
        var titles = new Dictionary<string, string> { ["en"] = "Move", ["de"] = "Umzug" };
        var titleText = JsonSerializer.Serialize<IReadOnlyDictionary<string, string>>(titles, DynamicDefinitionJson.Options);
        titleText.ShouldBe("""{"de":"Umzug","en":"Move"}""");
        JsonSerializer.Deserialize<IReadOnlyDictionary<string, string>>(titleText, DynamicDefinitionJson.Options).ShouldBe(titles, ignoreOrder: true);
    }

    [Fact]
    public void The_dtos_round_trip_as_an_api_sends_them()
    {
        var api = new JsonSerializerOptions(JsonSerializerDefaults.Web) { Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() } };
        var definition = Move();
        var titles = new Dictionary<string, string> { ["en"] = "Move" };
        var schema = new DynamicSchemaDto(Guid.NewGuid(), "Move", "Moves", titles, null, "{{Number}}", DynamicGroupingStyle.Tabs, DynamicPermissionMode.Owner, DynamicSchemaSource.Code,
            true, true, false, true, true, JsonSerializer.SerializeToElement(new { sort = "Number" }), [VolumeId], null, definition, 2, null, DateTimeOffset.UnixEpoch, null, 17, 3);
        var description = new DynamicSchemaDescriptionDto("Move", "Moves", titles, null, null, DynamicGroupingStyle.Dock,
            new("Dynamic.Move.View", "Dynamic.Move.Create", "Dynamic.Move.Edit", "Dynamic.Move.Delete", "Dynamic.Move.Import", "Dynamic.Move.Export"),
            true, false, true, null, 1,
            [new(1, definition, new Dictionary<Guid, string> { [NumberId] = "Number", [VolumeId] = "Volume" })],
            [new(Guid.NewGuid(), NumberId, "Number", DynamicPropertyType.Text, 30, 1)]);
        var job = new DynamicSchemaJobDto(Guid.NewGuid(), DynamicSchemaJobKind.RemoveColumns, "Move", DynamicSchemaJobStatus.Completed, 3, 3, 0, null, DateTimeOffset.UnixEpoch, null, null);
        var version = new DynamicSchemaVersionDto(1, definition, DateTimeOffset.UnixEpoch, NumberId, "first");

        var schemaText = JsonSerializer.Serialize(schema, api);
        var readSchema = JsonSerializer.Deserialize<DynamicSchemaDto>(schemaText, api)!;
        readSchema.ShouldSatisfyAllConditions(
            s => s.ConcurrencyToken.ShouldBe(17u),
            s => s.Records.ShouldBe(3),
            s => s.GroupingStyle.ShouldBe(DynamicGroupingStyle.Tabs),
            s => s.TenantIds.ShouldBe([VolumeId]),
            s => s.ListDefaults!.Value.GetProperty("sort").GetString().ShouldBe("Number"),
            s => DynamicDefinitionJson.Serialize(s.Draft!).ShouldBe(DynamicDefinitionJson.Serialize(definition)));
        schemaText.ShouldContain("\"groupingStyle\":\"Tabs\"");
        JsonSerializer.Serialize(readSchema, api).ShouldBe(schemaText);

        var descriptionText = JsonSerializer.Serialize(description, api);
        var readDescription = JsonSerializer.Deserialize<DynamicSchemaDescriptionDto>(descriptionText, api)!;
        readDescription.Versions.ShouldHaveSingleItem().Members.ShouldBe(new Dictionary<Guid, string> { [NumberId] = "Number", [VolumeId] = "Volume" }, ignoreOrder: true);
        readDescription.Columns.ShouldBe(description.Columns);
        readDescription.Permissions.ShouldBe(description.Permissions);
        JsonSerializer.Serialize(readDescription, api).ShouldBe(descriptionText);

        JsonSerializer.Deserialize<DynamicSchemaJobDto>(JsonSerializer.Serialize(job, api), api).ShouldBe(job);
        JsonSerializer.Serialize(job, api).ShouldContain("\"status\":\"Completed\"");
        var readVersion = JsonSerializer.Deserialize<DynamicSchemaVersionDto>(JsonSerializer.Serialize(version, api), api)!;
        (readVersion with { Definition = definition }).ShouldBe(version);
    }

    [Fact]
    public void Value_list_time_series_formula_and_seam_members_survive_the_round_trip()
    {
        var definition = new DynamicSchemaDefinition([],
        [
            new DynamicPropertyDefinition(VolumeId, "Double", DynamicPropertyType.Number)
            {
                Formula = "{Volume} * 2",
                ValueList = "Countries",
                TimeSeries = new DynamicTimeSeries("Start", "owner.End", DynamicSeriesAggregate.Last),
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
            p => p.ValueList.ShouldBe("Countries"),
            p => p.TimeSeries.ShouldBe(new DynamicTimeSeries("Start", "owner.End", DynamicSeriesAggregate.Last)),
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
        DynamicEntitiesPermissions.Group("Move").ShouldBe("Dynamic.Move");
        new[]
        {
            DynamicEntitiesPermissions.View("Move"), DynamicEntitiesPermissions.Create("Move"), DynamicEntitiesPermissions.Edit("Move"),
            DynamicEntitiesPermissions.Delete("Move"), DynamicEntitiesPermissions.Import("Move"), DynamicEntitiesPermissions.Export("Move"),
        }.ShouldBe(["Dynamic.Move.View", "Dynamic.Move.Create", "Dynamic.Move.Edit", "Dynamic.Move.Delete", "Dynamic.Move.Import", "Dynamic.Move.Export"]);
    }
}
