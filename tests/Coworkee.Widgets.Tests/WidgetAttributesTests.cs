using System.Globalization;
using System.Text.Json;
using Coworkee.Contracts.Widgets;

namespace Coworkee.Widgets.Tests;

public sealed class WidgetAttributesTests
{
    [Fact]
    public void Kebab_boolean_number_choice_and_format()
    {
        WidgetAttributes.Kebab("PageSize").ShouldBe("page-size");
        WidgetAttributes.Kebab("ShipmentSelected").ShouldBe("shipment-selected");
        WidgetAttributes.Kebab("Group").ShouldBe("group");
        // acronyms run together, as the loader's kebab in cw.js does (/([a-z0-9])([A-Z])/): both sides must name an attribute alike
        WidgetAttributes.Kebab("APIKey").ShouldBe("apikey");
        WidgetAttributes.Kebab("OrderID").ShouldBe("order-id");
        WidgetAttributes.Kebab("Line2Total").ShouldBe("line2-total");
        WidgetAttributes.Kebab("Top10").ShouldBe("top10");

        WidgetAttributes.ParseBoolean(true, "").ShouldBe(true);
        WidgetAttributes.ParseBoolean(true, "true").ShouldBe(true);
        WidgetAttributes.ParseBoolean(true, "false").ShouldBe(false);
        WidgetAttributes.ParseBoolean(false, null).ShouldBeNull();

        var culture = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");
            WidgetAttributes.ParseNumber("1.5").ShouldBe(1.5);
            WidgetAttributes.Format("number", 1.5).ShouldBe("1.5");
        }
        finally
        {
            CultureInfo.CurrentCulture = culture;
        }

        WidgetAttributes.ParseNumber("").ShouldBeNull();
        WidgetAttributes.ParseNumber("abc").ShouldBeNull();

        WidgetAttributes.MatchChoice("COMPACT", ["Normal", "Compact"]).ShouldBe("Compact");
        WidgetAttributes.MatchChoice("wide", ["Compact"]).ShouldBeNull();

        WidgetAttributes.LooksLikeJson("  {\"x\":1}").ShouldBeTrue();
        WidgetAttributes.LooksLikeJson("[1]").ShouldBeTrue();
        WidgetAttributes.LooksLikeJson("abc").ShouldBeFalse();
        WidgetAttributes.LooksLikeJson(null).ShouldBeFalse();

        WidgetAttributes.Format("boolean", true).ShouldBe("");
        WidgetAttributes.Format("boolean", false).ShouldBeNull();
        WidgetAttributes.Format("string", null).ShouldBeNull();
        WidgetAttributes.Format("enum", ListMode.Compact).ShouldBe("Compact");
        WidgetAttributes.Format("json", new Columns(1)).ShouldBe("""{"X":1}""");
        WidgetAttributes.Format("json", JsonDocument.Parse("""{"x":1}""").RootElement).ShouldBe("""{"x":1}""");
        WidgetAttributes.Format("string", JsonDocument.Parse("\"a\"").RootElement).ShouldBe("a");
    }
}
