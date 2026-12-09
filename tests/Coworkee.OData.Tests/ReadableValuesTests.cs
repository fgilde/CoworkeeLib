using System.ComponentModel.DataAnnotations;
using System.Globalization;
using Coworkee.OData.Transfer;
using Microsoft.Extensions.DependencyInjection;

namespace Coworkee.OData.Tests;

/// <summary>Values and set names as documents and PDF, Word and HTML exports show them to people.</summary>
public sealed class ReadableValuesTests
{
    private static readonly CultureInfo English = CultureInfo.GetCultureInfo("en-US");
    private static readonly CultureInfo German = CultureInfo.GetCultureInfo("de-DE");

    private static string German_(string text) => text switch { "Yes" => "Ja", "No" => "Nein", "In transit" => "Unterwegs", _ => text };

    public enum Stage
    {
        Booked,
        InTransit,
    }

    [Fact]
    public void Numbers_lose_trailing_zeros_and_money_keeps_two_places()
    {
        ReadableValues.Text(89.9000m, English).ShouldBe("89.9");
        ReadableValues.Text(1234.5m, German).ShouldBe("1.234,5");
        ReadableValues.Text(12m, English).ShouldBe("12");
        ReadableValues.Text(89.9000m, English, money: true).ShouldBe("89.90");
        ReadableValues.Text(0.125m, English, money: true).ShouldBe("0.125");
        ReadableValues.Text(0.1 + 0.2, English).ShouldBe("0.3");
        ReadableValues.Text(double.NaN, English).ShouldBe("NaN");
        ReadableValues.Text(42, English).ShouldBe("42");
    }

    [Fact]
    public void Times_show_in_utc_with_the_label_and_dates_and_plain_times_as_they_are()
    {
        var berlin = new DateTimeOffset(2026, 12, 8, 10, 30, 0, TimeSpan.FromHours(1));

        // ICU (Linux) puts a narrow no-break space before AM, NLS (Windows) a plain one
        ReadableValues.Text(berlin, English)!.Replace(' ', ' ').ShouldBe("12/8/2026 9:30 AM UTC");
        ReadableValues.Text(berlin, German).ShouldBe("08.12.2026 09:30 UTC");
        ReadableValues.Text(new DateTime(2026, 12, 8, 9, 30, 0, DateTimeKind.Utc), German).ShouldBe("08.12.2026 09:30 UTC");
        ReadableValues.Text(new DateTime(2026, 12, 8, 9, 30, 0, DateTimeKind.Unspecified), German).ShouldBe("08.12.2026 09:30");
        ReadableValues.Text(new DateOnly(2026, 12, 8), German).ShouldBe("08.12.2026");
        // midnight UTC is a date without time (an ETA stored as DateTimeOffset)
        ReadableValues.Text(new DateTimeOffset(2026, 12, 24, 0, 0, 0, TimeSpan.Zero), German).ShouldBe("24.12.2026");
        ReadableValues.Text(new DateTimeOffset(2026, 12, 24, 0, 0, 0, TimeSpan.FromHours(1)), German).ShouldBe("23.12.2026 23:00 UTC");
    }

    [Fact]
    public void Flags_read_yes_or_no_and_enum_members_their_label_in_the_readers_language()
    {
        ReadableValues.Text(false, English).ShouldBe("No");
        ReadableValues.Text(true, English).ShouldBe("Yes");
        ReadableValues.Text(false, German, German_).ShouldBe("Nein");
        ReadableValues.Text(Stage.InTransit, German, German_).ShouldBe("Unterwegs");
        ReadableValues.Text(null, English).ShouldBeNull();
        ReadableValues.Text("<b>", English).ShouldBe("<b>");
    }

    private sealed class Order
    {
        [Display(Name = "Order number")]
        public string Number { get; set; } = string.Empty;

        public string HouseBill { get; set; } = string.Empty;

        [DataType(DataType.Currency)]
        public decimal Total { get; set; }

        public decimal Weight { get; set; }

        public bool Paid { get; set; }
    }

    [Fact]
    public void Fields_are_named_by_their_display_name_or_in_words_and_currency_marks_money()
    {
        ReadableValues.Label(typeof(Order).GetProperty(nameof(Order.Number))!, typeof(Order)).ShouldBe("Order number");
        ReadableValues.Label(typeof(Order).GetProperty(nameof(Order.HouseBill))!, typeof(Order)).ShouldBe("House bill");

        var services = new ServiceCollection().BuildServiceProvider();
        ReadableValues.IsMoney(services, typeof(Order), typeof(Order).GetProperty(nameof(Order.Total))!).ShouldBeTrue();
        ReadableValues.IsMoney(services, typeof(Order), typeof(Order).GetProperty(nameof(Order.Weight))!).ShouldBeFalse();
        ReadableValues.IsMoney(services, typeof(Order), typeof(Order).GetProperty(nameof(Order.Paid))!).ShouldBeFalse();
    }

    [Fact]
    public void A_set_is_titled_by_its_display_name_else_its_name_in_words()
    {
        var services = new ServiceCollection();
        services.AddODataEntity<Gadget>("CmsPages", null, o => o.DisplayName("CMS pages"));
        services.AddODataEntity<Crate>("DocumentTypes");
        var registry = (ODataEntityRegistry)services.Single(d => d.ServiceType == typeof(ODataEntityRegistry)).ImplementationInstance!;

        registry.Find("CmsPages")!.Title.ShouldBe("CMS pages");
        registry.Find("DocumentTypes")!.Title.ShouldBe("Document types");
        Should.Throw<ArgumentException>(() => new ServiceCollection().AddODataEntity<Gadget>("Gadgets", null, o => o.DisplayName(" ")));
    }
}
