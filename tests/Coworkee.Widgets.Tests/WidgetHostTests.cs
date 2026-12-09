namespace Coworkee.Widgets.Tests;

public sealed class WidgetHostTests
{
    [Fact]
    public void Unknown_culture_falls_back_to_english()
    {
        WidgetCulture.From("xx").Name.ShouldBe("en");
        WidgetCulture.From(null).Name.ShouldBe("en");
        WidgetCulture.From("de-DE").Name.ShouldBe("de-DE");
    }
}
