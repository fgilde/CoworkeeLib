using System.Text.Json;

namespace Coworkee.Widgets.Tests;

public sealed class WidgetAttributeMapperTests
{
    private static readonly WidgetRegistration List = new WidgetRegistry().Add<ListWidget>("cw-list").All[0];
    private static readonly JsonSerializerOptions Json = JsonSerializerOptions.Web;

    [Fact]
    public void Same_rules_as_the_loader()
    {
        var (parameters, error) = WidgetAttributeMapper.ToParameters(List, new Dictionary<string, string?>
        {
            ["page-size"] = "25", ["dense"] = "", ["columns"] = """{"x":1}""", ["mode"] = "COMPACT", ["bogus"] = "1", ["GROUP"] = "g",
        }, Json);

        error.ShouldBeNull();
        parameters.Keys.Order().ShouldBe(["Columns", "Dense", "Group", "Mode", "PageSize"]);
        parameters["PageSize"].ShouldBe(25);
        parameters["Dense"].ShouldBe(true);
        parameters["Columns"].ShouldBe(new Columns(1));
        parameters["Mode"].ShouldBe(ListMode.Compact);
        parameters["Group"].ShouldBe("g");

        WidgetAttributeMapper.ToParameters(List, new Dictionary<string, string?> { ["dense"] = "false" }, Json).Parameters["Dense"].ShouldBe(false);

        var (bad, badError) = WidgetAttributeMapper.ToParameters(List, new Dictionary<string, string?> { ["columns"] = "{bad", ["title"] = "T" }, Json);
        bad.ContainsKey("Columns").ShouldBeFalse();
        bad["Title"].ShouldBe("T");
        badError.ShouldBe("columns");
    }

    [Fact]
    public void A_guid_is_plain_text_in_the_manifest_and_the_attribute()
    {
        var registry = new WidgetRegistry().Add<KeyWidget>("cw-key");
        var parameter = WidgetManifestBuilder.Build(registry).Widgets.Single().Parameters.Single(p => p.Name == "ProductId");
        parameter.Type.ShouldBe("string");
        parameter.Format.ShouldBe("guid");

        var id = Guid.NewGuid();
        WidgetAttributeMapper.ToParameters(registry.All[0], new Dictionary<string, string?> { ["product-id"] = id.ToString() }, Json).Parameters["ProductId"].ShouldBe(id);
        WidgetAttributeMapper.ToParameters(registry.All[0], new Dictionary<string, string?> { ["product-id"] = id.ToString("B") }, Json).Parameters["ProductId"].ShouldBe(id);
        // like a number that does not read: left out, null for the nullable parameter, no error
        WidgetAttributeMapper.ToParameters(registry.All[0], new Dictionary<string, string?> { ["product-id"] = "not a key" }, Json).ShouldSatisfyAllConditions(
            r => r.Error.ShouldBeNull(),
            r => r.Parameters["ProductId"].ShouldBeNull());
    }

    [Fact]
    public void Values_a_parameter_cannot_take_are_left_out()
    {
        var (parameters, error) = WidgetAttributeMapper.ToParameters(List, new Dictionary<string, string?>
        {
            ["page-size"] = "", ["mode"] = "wide", ["striped"] = "", ["clicked"] = "x", ["not-a-parameter"] = "x",
        }, Json);

        error.ShouldBeNull();
        parameters.Keys.ShouldBe(["Striped"]);
    }

    // a JSON parameter whose type the app's options do not know (a source generated context without it) is an error, not a crash
    [Fact]
    public void A_json_type_the_options_cannot_read_is_reported_not_thrown()
    {
        var withoutColumns = new JsonSerializerOptions { TypeInfoResolver = AppJson.Default };

        var (parameters, error) = WidgetAttributeMapper.ToParameters(List, new Dictionary<string, string?> { ["columns"] = """{"x":1}""", ["page-size"] = "3" }, withoutColumns);

        error.ShouldBe("columns");
        parameters.ContainsKey("Columns").ShouldBeFalse();
        parameters["PageSize"].ShouldBe(3);
        // an empty JSON attribute means no value
        WidgetAttributeMapper.ToParameters(List, new Dictionary<string, string?> { ["columns"] = " " }, Json).ShouldSatisfyAllConditions(
            r => r.Error.ShouldBeNull(),
            r => r.Parameters["Columns"].ShouldBeNull());
    }
}
