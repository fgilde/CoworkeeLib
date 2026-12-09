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
    public void Values_a_parameter_cannot_take_are_left_out()
    {
        var (parameters, error) = WidgetAttributeMapper.ToParameters(List, new Dictionary<string, string?>
        {
            ["page-size"] = "", ["mode"] = "wide", ["striped"] = "", ["clicked"] = "x", ["not-a-parameter"] = "x",
        }, Json);

        error.ShouldBeNull();
        parameters.Keys.ShouldBe(["Striped"]);
    }
}
