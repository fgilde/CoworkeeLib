using System.Globalization;
using System.Text.Json;
using Coworkee.Contracts.Alerts;

namespace Coworkee.Alerts.Tests;

/// <summary>When a change is big enough for a Changed rule, whatever form the old and new values come in (CLR values, ISO text, outbox JSON).</summary>
public sealed class AlertRowsTests
{
    private static readonly DateTimeOffset Monday = new(2026, 12, 7, 10, 0, 0, TimeSpan.Zero);

    private static AlertRule Rule(TimeSpan? period = null, decimal? amount = null) =>
        new() { Name = "r", EntitySet = "Parcels", Condition = AlertCondition.Changed, DateField = "Eta", Period = period, Amount = amount };

    public static TheoryData<string, object?, object?, TimeSpan?, decimal?, bool> Changes => new()
    {
        { "date moved more than the period", Monday, Monday.AddDays(3), TimeSpan.FromDays(2), null, true },
        { "date moved back more than the period", Monday, Monday.AddDays(-3), TimeSpan.FromDays(2), null, true },
        { "date moved exactly the period", Monday, Monday.AddDays(2), TimeSpan.FromDays(2), null, false },
        { "date moved less", Monday, Monday.AddHours(5), TimeSpan.FromDays(2), null, false },
        { "DateTime without kind is UTC", Monday.UtcDateTime, DateTime.SpecifyKind(Monday.UtcDateTime.AddDays(3), DateTimeKind.Unspecified), TimeSpan.FromDays(2), null, true },
        { "DateOnly", DateOnly.FromDateTime(Monday.UtcDateTime), DateOnly.FromDateTime(Monday.UtcDateTime).AddDays(5), TimeSpan.FromDays(2), null, true },
        { "ISO text", Monday.ToString("O"), Monday.AddDays(3).ToString("O"), TimeSpan.FromDays(2), null, true },
        { "outbox JSON dates", Json(Monday), Json(Monday.AddDays(3)), TimeSpan.FromDays(2), null, true },
        { "a first date is no move", null, Monday, TimeSpan.FromDays(2), null, false },
        { "a removed date is no move", Monday, null, TimeSpan.FromDays(2), null, false },
        { "number by more than the amount", 10, 16, null, 5m, true },
        { "number by the amount", 10m, 15m, null, 5m, false },
        { "outbox JSON numbers", Json(10.5m), Json(20m), null, 5m, true },
        { "numeric text", "10", "20", null, 5m, true },
        { "any change without a threshold", "Open", "Closed", null, null, true },
        { "the same value", "Open", "Open", null, null, false },
        { "the same date in another form", Monday, Monday.ToString("O"), null, null, false },
        { "set for the first time without a threshold", null, "Open", null, null, true },
    };

    [Theory]
    [MemberData(nameof(Changes))]
    public void A_change_exceeds_the_rule_only_when_it_is_big_enough(string name, object? before, object? after, TimeSpan? period, decimal? amount, bool expected) =>
        AlertRows.Exceeds(Rule(period, amount), before, after).ShouldBe(expected, name);

    [Fact]
    public void Values_are_read_as_the_type_of_their_property()
    {
        // text stays text: "00123" is no number and an ISO-looking reference no date
        AlertRows.Exceeds(Rule(), "00123", "123", typeof(string)).ShouldBeTrue();
        AlertRows.Exceeds(Rule(), Json("2026-12-07"), Json("2026-12-07T00:00:00Z"), typeof(string)).ShouldBeTrue();
        AlertRows.Text("00123", typeof(string)).ShouldBe("00123");
        // enums by name, also as numbers from JSON
        AlertRows.Text(Json(1), typeof(AlertSeverity)).ShouldBe("Warning");
        AlertRows.Text(AlertSeverity.Critical).ShouldBe("Critical");
        AlertRows.Exceeds(Rule(), Json(1), Json("Warning"), typeof(AlertSeverity)).ShouldBeFalse();
        // a date property still reads ISO text, a number property numeric text
        AlertRows.Exceeds(Rule(TimeSpan.FromDays(1)), Monday.ToString("O"), Monday.AddDays(2).ToString("O"), typeof(DateTimeOffset?)).ShouldBeTrue();
        AlertRows.Exceeds(Rule(amount: 1), "1", "5", typeof(int)).ShouldBeTrue();
        AlertRows.Text(Json("2026-12-07"), typeof(DateOnly?)).ShouldBe("2026-12-07");
    }

    [Fact]
    public void Values_show_as_alerts_write_them()
    {
        AlertRows.Text(new DateTimeOffset(2026, 12, 7, 12, 30, 0, TimeSpan.FromHours(2))).ShouldBe("2026-12-07 10:30 UTC");
        AlertRows.Text(new DateOnly(2026, 12, 7)).ShouldBe("2026-12-07");
        // numbers invariant and without the zeros of a scale: the database adds them to the old value of a change (119.0000), the new one has none
        var culture = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = new CultureInfo("de-DE");
        try
        {
            AlertRows.Text(12.50m).ShouldBe("12.5");
        }
        finally
        {
            CultureInfo.CurrentCulture = culture;
        }

        AlertRows.Text(119.0000m).ShouldBe("119");
        AlertRows.Text(Json(119.0000m)).ShouldBe("119");
        AlertRows.Text(-0.000001m).ShouldBe("-0.000001");
        AlertRows.Text(1500m).ShouldBe("1500");
        AlertRows.Text(Json(3)).ShouldBe("3");
        AlertRows.Text(null).ShouldBeNull();
    }

    [Fact]
    public void Overdue_and_stale_read_the_period_back_from_now_and_the_empty_field()
    {
        var overdue = AlertRows.Time<Parcel>(new AlertRule { Name = "r", EntitySet = "Parcels", Condition = AlertCondition.Overdue, DateField = "eta", EmptyField = "ata", Period = TimeSpan.FromDays(1) }, Monday)!
            .Compile();
        overdue(new Parcel { Name = "late", Eta = Monday.AddDays(-2) }).ShouldBeTrue();
        overdue(new Parcel { Name = "arrived", Eta = Monday.AddDays(-2), Ata = Monday }).ShouldBeFalse();
        overdue(new Parcel { Name = "grace", Eta = Monday.AddHours(-20) }).ShouldBeFalse();
        overdue(new Parcel { Name = "none" }).ShouldBeFalse();

        var stale = AlertRows.Time<Parcel>(new AlertRule { Name = "r", EntitySet = "Parcels", Condition = AlertCondition.Stale, DateField = "UpdatedAt", Period = TimeSpan.FromDays(5) }, Monday)!
            .Compile();
        stale(new Parcel { Name = "old", UpdatedAt = Monday.UtcDateTime.AddDays(-6) }).ShouldBeTrue();
        stale(new Parcel { Name = "fresh", UpdatedAt = Monday.UtcDateTime.AddDays(-1) }).ShouldBeFalse();

        AlertRows.Time<Parcel>(new AlertRule { Name = "r", EntitySet = "Parcels", Condition = AlertCondition.Changed, DateField = "Eta" }, Monday).ShouldBeNull();
        Should.Throw<InvalidOperationException>(() => AlertRows.Time<Parcel>(new AlertRule { Name = "r", EntitySet = "Parcels", Condition = AlertCondition.Overdue, DateField = "Gone" }, Monday));
    }

    private static JsonElement Json(object value) => JsonSerializer.SerializeToElement(value, JsonSerializerOptions.Web);
}
