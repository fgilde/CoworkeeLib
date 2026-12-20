using Bunit;
using Coworkee.Client.Blazor.DynamicEntities.Components;
using Coworkee.Contracts.DynamicEntities;
using Microsoft.Extensions.DependencyInjection;

namespace Coworkee.Client.Blazor.DynamicEntities.Tests;

/// <summary>How the list, the facets and the detail show a value of a value list and a time series.</summary>
public sealed class ValueDisplayTests : DynamicTestBase
{
    private static readonly Guid Germany = Guid.Parse("0a6c3d1e-0000-4000-8000-000000000001");

    private static DynamicValueListDescriptionDto Countries => new("Countries", new Dictionary<string, string> { ["en"] = "Countries" },
        [new(Germany, "Germany", new Dictionary<string, string> { ["en"] = "Germany", ["de"] = "Deutschland" }, null, null)]);

    [Fact]
    public void A_value_shows_its_title_and_an_unknown_key_as_it_is()
    {
        var l = Services.GetRequiredService<Localization.CoworkeeLocalizer>();
        var property = Schemas.Property(40, "Country", DynamicPropertyType.ValueList) with { ValueList = "Countries" };
        var schema = Schemas.Move() with { ValueLists = [Countries] };

        var list = DynamicTexts.List(schema, property);

        DynamicTexts.Value(list, Germany, l).ShouldBe("Germany");
        DynamicTexts.Value(list, null, l).ShouldBeNull();
        var unknown = Guid.NewGuid();
        DynamicTexts.Value(list, unknown, l).ShouldBe(unknown.ToString());
    }

    [Theory]
    [InlineData("""{"2026-01":10.50000000,"2026-02":2}""", DynamicSeriesAggregate.Sum, "12.5")]
    [InlineData("""{"2026-01":10,"2026-02":2}""", DynamicSeriesAggregate.Average, "6")]
    [InlineData("""{"2026-01":10,"2026-02":2}""", DynamicSeriesAggregate.Last, "2")]
    [InlineData("{}", DynamicSeriesAggregate.Sum, null)]
    [InlineData("no series", DynamicSeriesAggregate.Sum, null)]
    public void A_time_series_in_the_list_is_the_aggregate_of_its_months(string json, DynamicSeriesAggregate aggregate, string? expected)
    {
        var culture = System.Globalization.CultureInfo.CurrentCulture;
        System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.InvariantCulture;
        try
        {
            DynamicColumns.Series(json, aggregate).ShouldBe(expected);
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentCulture = culture;
        }
    }

    [Fact]
    public void A_facet_option_of_a_value_list_shows_the_title_once_the_schemas_are_loaded()
    {
        Described[0] = Schemas.Move() with { ValueLists = [Countries] };

        var title = Render<DynamicValueTitle>(p => p.Add(t => t.Value, Germany.ToString()).Add(t => t.Label, Germany.ToString()));

        title.WaitForAssertion(() => title.Markup.ShouldBe("Germany"));
        // a key of no loaded list stays as the server named it
        var other = Render<DynamicValueTitle>(p => p.Add(t => t.Label, "Austria"));
        other.Markup.ShouldBe("Austria");
    }

    [Fact]
    public void The_registration_adds_the_renderer_of_the_facet_display_of_value_lists()
    {
        var services = new ServiceCollection();
        var options = new CoworkeeClientOptions();
        services.AddSingleton(options);

        services.AddCoworkeeDynamicEntities(new Uri("https://app.test/"));

        options.ValueRenderers.Find(DynamicEntitiesTopics.ValueDisplay).ShouldNotBeNull();
    }
}
