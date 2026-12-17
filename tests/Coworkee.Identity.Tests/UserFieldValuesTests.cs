using System.Globalization;
using System.Text.Json.Nodes;
using Coworkee.Contracts.Identity;

namespace Coworkee.Identity.Tests;

/// <summary>The value conventions of the user fields (Contracts): JSON in <c>Properties</c>, form text, consents.</summary>
public sealed class UserFieldValuesTests
{
    private static readonly UserFieldDefinition Terms = new("terms", "Terms", UserFieldType.Consent) { Version = 2 };

    [Fact]
    public void Merge_removes_nulls_and_keeps_other_keys()
    {
        var merged = UserFieldValues.Merge(UserFieldValues.Parse("""{"a":"x","b":1,"c":true}"""), JsonNode.Parse("""{"a":null,"b":2,"d":"new"}""")!.AsObject());

        merged.ToJsonString().ShouldBe("""{"b":2,"c":true,"d":"new"}""");
    }

    [Fact]
    public void Serialize_is_null_for_no_values()
    {
        UserFieldValues.Serialize([]).ShouldBeNull();
        UserFieldValues.Serialize(UserFieldValues.Parse(null)).ShouldBeNull();
        UserFieldValues.Parse("not json").Count.ShouldBe(0);
        UserFieldValues.Parse("[1]").Count.ShouldBe(0);
        UserFieldValues.Serialize(new JsonObject { ["company"] = "Acme" }).ShouldBe("""{"company":"Acme"}""");
    }

    [Fact]
    public void Form_text_is_read_invariant()
    {
        var previous = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = new CultureInfo("de-DE");
        try
        {
            var number = new UserFieldDefinition("n", "N", UserFieldType.Number);
            UserFieldValues.TryFromText(number, "1.5", out var value).ShouldBeTrue();
            value!.GetValue<decimal>().ShouldBe(1.5m);
            UserFieldValues.TryFromText(number, "1,5", out value).ShouldBeFalse();
            value!.GetValue<string>().ShouldBe("1,5");

            var date = new UserFieldDefinition("d", "D", UserFieldType.Date);
            UserFieldValues.TryFromText(date, "2026-12-13", out value).ShouldBeTrue();
            value!.GetValue<string>().ShouldBe("2026-12-13");
            UserFieldValues.TryFromText(date, "13.12.2026", out _).ShouldBeFalse();

            var flag = new UserFieldDefinition("b", "B", UserFieldType.Boolean);
            UserFieldValues.TryFromText(flag, "on", out value).ShouldBeTrue();
            value!.GetValue<bool>().ShouldBeTrue();
            UserFieldValues.TryFromText(flag, null, out value).ShouldBeTrue();
            value!.GetValue<bool>().ShouldBeFalse();

            UserFieldValues.TryFromText(new UserFieldDefinition("t", "T", UserFieldType.Text), "  ", out value).ShouldBeTrue();
            value.ShouldBeNull();
            UserFieldValues.ToText(number, JsonValue.Create(1.5m)).ShouldBe("1.5");
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Fact]
    public void Stamp_writes_accepted_at_and_version()
    {
        var stamp = UserFieldValues.Stamp(true, 2, new DateTimeOffset(2026, 12, 13, 11, 15, 30, TimeSpan.FromHours(1)));

        stamp.ToJsonString().ShouldBe("""{"accepted":true,"at":"2026-12-13T10:15:30Z","version":2}""");
        UserFieldValues.Consent(stamp).ShouldBe(new ConsentValue(true, new DateTimeOffset(2026, 12, 13, 10, 15, 30, TimeSpan.Zero), 2));
        UserFieldValues.Consent(JsonValue.Create(true)).ShouldBeNull();
    }

    [Fact]
    public void Consent_text_round_trips()
    {
        // to the second, as stored: re-importing an export changes nothing
        var consent = new ConsentValue(true, new DateTimeOffset(2026, 12, 13, 10, 15, 30, TimeSpan.Zero), 2);

        UserFieldValues.ConsentText(consent).ShouldBe("Accepted on 2026-12-13 10:15:30 UTC, version 2");
        UserFieldValues.TryParseConsentText(UserFieldValues.ConsentText(consent), out var read).ShouldBeTrue();
        read.ShouldBe(consent);
        UserFieldValues.TryParseConsentText("not accepted ON 2026-12-01 08:00 utc, VERSION 1", out read).ShouldBeTrue();
        read.ShouldBe(new ConsentValue(false, new DateTimeOffset(2026, 12, 1, 8, 0, 0, TimeSpan.Zero), 1));
        UserFieldValues.TryParseConsentText(" ", out read).ShouldBeTrue();
        read.ShouldBeNull();
        UserFieldValues.TryParseConsentText("yes", out _).ShouldBeFalse();
        UserFieldValues.TryParseConsentText("Accepted", out _).ShouldBeFalse();
        UserFieldValues.TryParseConsentText("Accepted on 2026-12-13 10:15 UTC", out _).ShouldBeFalse();
    }

    [Fact]
    public void Imports_restore_only_recorded_consents()
    {
        JsonObject Row(JsonNode? terms) => new() { ["terms"] = terms };
        IReadOnlyList<UserFieldProblem> Check(JsonNode? terms) => UserFieldRules.Check([Terms], Row(terms), [], UserFieldEditor.Import);

        Check(UserFieldValues.ToJson(new ConsentValue(true, DateTimeOffset.UtcNow.AddDays(-3), 1))).ShouldBeEmpty();
        Check(UserFieldValues.ToJson(new ConsentValue(true, DateTimeOffset.UtcNow.AddDays(1), 1))).Single().Message.ShouldBe(UserFieldRules.ConsentImportMessage);
        Check(UserFieldValues.ToJson(new ConsentValue(true, DateTimeOffset.UtcNow.AddDays(-3), 3))).Single().Message.ShouldBe(UserFieldRules.ConsentImportMessage);
        Check(JsonValue.Create(true)).Single().Message.ShouldBe(UserFieldRules.ConsentImportMessage);
    }

    [Fact]
    public void Labels_split_at_their_brackets()
    {
        UserFieldValues.SplitLink("I agree to the [terms of use].").ShouldBe(("I agree to the ", "terms of use", "."));
        UserFieldValues.SplitLink("I agree.").ShouldBe(("I agree.", null, ""));
        UserFieldValues.PlainLabel("I agree to the [terms of use].").ShouldBe("I agree to the terms of use.");
    }

    [Fact]
    public void Normalized_upgrades_optional_registration_of_required_fields()
    {
        var field = new UserFieldDefinition("company", "Company", UserFieldType.Text) { Required = true, Registration = UserFieldRegistration.Optional }.Normalized();
        field.Registration.ShouldBe(UserFieldRegistration.Required);
        field.MaxLength.ShouldBe(200);

        new UserFieldDefinition("hidden", "Hidden", UserFieldType.Text) { Required = true }.Normalized().Registration.ShouldBe(UserFieldRegistration.Hidden);
        var consent = new UserFieldDefinition("terms", "Terms", UserFieldType.Consent) { MaxLength = 5, Min = 1, Choices = [new("a", "A")] }.Normalized();
        (consent.MaxLength, consent.Min, consent.Choices.Count).ShouldBe((null, null, 0));
        new UserFieldDefinition("notes", "Notes", UserFieldType.MultilineText).Normalized().MaxLength.ShouldBe(2000);
    }

    [Fact]
    public void Built_in_defaults_follow_require_address()
    {
        var without = BuiltInUserFields.Defaults(requireAddress: false).ToDictionary(f => f.Key);
        var with = BuiltInUserFields.Defaults(requireAddress: true).ToDictionary(f => f.Key);

        without[BuiltInUserFields.Street].Registration.ShouldBe(UserFieldRegistration.Hidden);
        with[BuiltInUserFields.Street].Registration.ShouldBe(UserFieldRegistration.Required);
        with[BuiltInUserFields.Country].RequiredMessage.ShouldBe("Enter your complete address.");
        without[BuiltInUserFields.FirstName].Registration.ShouldBe(UserFieldRegistration.Required);
        without[BuiltInUserFields.FirstName].Required.ShouldBeFalse();
        without[BuiltInUserFields.LastName].RequiredMessage.ShouldBe("Enter your last name.");
        without[BuiltInUserFields.PhoneNumber].Registration.ShouldBe(UserFieldRegistration.Optional);
        without.Values.Select(f => f.Order).ShouldBe([-20, -10, 10, 20, 30, 40, 50]);
        without.Values.Select(f => f.MaxLength).ShouldBe([100, 100, 50, 200, 20, 100, 100]);
        without.Values.ShouldAllBe(f => f.Source == UserFieldSource.BuiltIn && f.Profile == UserFieldProfile.Editable);
        BuiltInUserFields.IsBuiltIn("FirstName").ShouldBeTrue();
        CountryList.Codes.Count.ShouldBe(249);
        CountryList.Contains("DE").ShouldBeTrue();
        CountryList.Contains("de").ShouldBeFalse();
    }

    [Theory]
    [InlineData("de", "DE", "Deutschland")]
    [InlineData("de-AT", "JP", "Japan")]
    [InlineData("en-US", "DE", "Germany")]
    [InlineData("en", "JP", "Japan")]
    [InlineData("ja", "DE", "ドイツ")]
    [InlineData("zh-TW", "DE", "德國")]
    [InlineData("sw", "DE", "Germany")]
    public void Country_names_come_from_the_shipped_table_in_the_language(string culture, string code, string expected)
        => UserFieldValues.CountryName(code, new CultureInfo(culture)).ShouldBe(expected);

    [Fact]
    public void Every_country_has_a_name_in_every_shipped_language_and_sorts_by_it()
    {
        foreach (var language in new[] { "en", "de", "ar", "km", "zh", "ko", "uk" })
        {
            var culture = new CultureInfo(language);
            CountryList.Codes.ShouldAllBe(c => UserFieldValues.CountryName(c, culture) != c);
        }

        var de = new CultureInfo("de-DE");
        var sorted = CountryList.Codes.Select(c => UserFieldValues.CountryName(c, de)).Order(StringComparer.Create(de, true)).ToList();
        sorted.IndexOf("Albanien").ShouldBeLessThan(sorted.IndexOf("Deutschland"));
        sorted.IndexOf("Deutschland").ShouldBeLessThan(sorted.IndexOf("Japan"));
    }

    [Fact]
    public void Values_display_for_people()
    {
        var de = new CultureInfo("de-DE");
        string Translate(string text) => "*" + text;

        UserFieldValues.Display(new("plan", "Plan", UserFieldType.Choice) { Choices = [new("g", "Gold")] }, JsonValue.Create("g"), de, Translate).ShouldBe("*Gold");
        UserFieldValues.Display(new("land", "Land", UserFieldType.Country), JsonValue.Create("DE"), de, Translate).ShouldBe("Deutschland");
        UserFieldValues.Display(new("vip", "Vip", UserFieldType.Boolean), JsonValue.Create(true), de, Translate).ShouldBe("*Yes");
        UserFieldValues.Display(Terms, UserFieldValues.Stamp(false, 1, DateTimeOffset.UtcNow), de, Translate).ShouldBe("*Not accepted");
        UserFieldValues.Display(new("since", "Since", UserFieldType.Date), JsonValue.Create("2024-02-01"), de, Translate).ShouldBe("01.02.2024");
        UserFieldValues.Display(new("seats", "Seats", UserFieldType.Number), JsonValue.Create(12.5m), de, Translate).ShouldBe("12,5");
        UserFieldValues.Display(Terms, null, de, Translate).ShouldBe("");
    }
}
