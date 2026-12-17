using System.Text.Json.Nodes;
using Coworkee.Contracts.Identity;

namespace Coworkee.Identity.Tests;

/// <summary>The one rule set of the user fields (Contracts), as the auth server, the API and the client run it.</summary>
public sealed class UserFieldRulesTests
{
    private static readonly UserFieldDefinition Company = new UserFieldDefinition("company", "Company", UserFieldType.Text)
        { Registration = UserFieldRegistration.Required, Required = true }.Normalized();

    private static readonly UserFieldDefinition JobTitle = new UserFieldDefinition("jobTitle", "Job title", UserFieldType.Text)
        { Registration = UserFieldRegistration.Required, Step = UserFieldStep.Account }.Normalized();

    private static readonly UserFieldDefinition Terms = new UserFieldDefinition("terms", "I agree to the [terms].", UserFieldType.Consent)
        { Registration = UserFieldRegistration.Required, Required = true, Version = 2 }.Normalized();

    private static readonly UserFieldDefinition Badge = new("badge", "Badge", UserFieldType.Text) { Profile = UserFieldProfile.ReadOnly, MaxLength = 20 };

    private static JsonObject Json(string json) => JsonNode.Parse(json)!.AsObject();

    private static IReadOnlyList<(string Key, string Message)> Problems(IReadOnlyList<UserFieldDefinition> fields, string incoming, string stored, UserFieldEditor editor, UserFieldStep? step = null) =>
        [.. UserFieldRules.Check(fields, Json(incoming), Json(stored), editor, step).Select(p => (p.Key, p.Message))];

    [Fact]
    public void Registration_requires_its_step_fields_only() =>
        Problems([Company, JobTitle], "{}", "{}", UserFieldEditor.Registration, UserFieldStep.Profile).ShouldBe([("company", "Fill in {0}.")]);

    [Fact]
    public void Built_in_names_keep_their_messages_and_every_address_part_its_problem()
    {
        var problems = UserFieldRules.Check(BuiltInUserFields.Defaults(requireAddress: true), Json("""{"firstName":"Nia"}"""), [], UserFieldEditor.Registration, UserFieldStep.Profile);

        problems.Select(p => p.Key).ShouldBe(["lastName", "street", "zipCode", "city", "country"]);
        problems.Select(p => p.Message).Distinct().ShouldBe(["Enter your last name.", "Enter your complete address."]);
    }

    [Fact]
    public void Fields_with_the_same_label_each_keep_their_problem()
    {
        var other = Company with { Key = "firm" };

        Problems([Company, other], "{}", "{}", UserFieldEditor.Registration, UserFieldStep.Profile).ShouldBe([("company", "Fill in {0}."), ("firm", "Fill in {0}.")]);
    }

    [Fact]
    public void Admins_cannot_set_consents_and_are_not_held_to_required()
    {
        Problems([Company, Terms], """{"terms":true}""", "{}", UserFieldEditor.Admin).ShouldBe([("terms", "Only the user gives or withdraws a consent.")]);
        Problems([Company, Terms], """{"company":""}""", """{"company":"Acme"}""", UserFieldEditor.Admin).ShouldBeEmpty();
    }

    [Fact]
    public void Self_cannot_change_read_only_or_clear_required()
    {
        Problems([Badge], """{"badge":"B-2"}""", """{"badge":"B-1"}""", UserFieldEditor.Self).ShouldBe([("badge", "{0} cannot be changed here.")]);
        Problems([Badge], """{"badge":"B-1"}""", """{"badge":"B-1"}""", UserFieldEditor.Self).ShouldBeEmpty();
        Problems([Company], """{"company":""}""", """{"company":"Acme"}""", UserFieldEditor.Self).ShouldBe([("company", "Fill in {0}.")]);
        Problems([Terms], """{"terms":false}""", "{}", UserFieldEditor.Self).ShouldBe([("terms", "Accept \"{0}\" to continue.")]);
    }

    [Fact]
    public void Stored_values_that_no_longer_fit_pass_unchanged()
    {
        var shortText = new UserFieldDefinition("code", "Code", UserFieldType.Text) { MaxLength = 5 };
        var country = new UserFieldDefinition("country", "Country", UserFieldType.Country) { Source = UserFieldSource.BuiltIn };

        Problems([shortText], """{"code":"abcdefgh"}""", """{"code":"abcdefgh"}""", UserFieldEditor.Self).ShouldBeEmpty();
        Problems([shortText], """{"code":"abcdefghi"}""", """{"code":"abcdefgh"}""", UserFieldEditor.Self).ShouldBe([("code", "{0} has at most {1} characters.")]);
        Problems([country], """{"country":"Germany"}""", """{"country":"Germany"}""", UserFieldEditor.Self).ShouldBeEmpty();
    }

    [Theory]
    [InlineData(UserFieldType.Number, "\"x\"", "{0} is a number.")]
    [InlineData(UserFieldType.Number, "0", "{0} is at least {1}.")]
    [InlineData(UserFieldType.Number, "11", "{0} is at most {1}.")]
    [InlineData(UserFieldType.Date, "\"13.12.2026\"", "{0} is a date.")]
    [InlineData(UserFieldType.Boolean, "\"yes\"", "{0} is yes or no.")]
    [InlineData(UserFieldType.Choice, "\"z\"", "Choose one of the offered values for {0}.")]
    [InlineData(UserFieldType.Country, "\"XX\"", "Choose a country for {0}.")]
    [InlineData(UserFieldType.Phone, "\"abc\"", "{0} is a phone number: digits, spaces and + ( ) - / . only.")]
    [InlineData(UserFieldType.Email, "\"a@\"", "{0} is an email address.")]
    [InlineData(UserFieldType.Url, "\"ftp://x\"", "{0} is a web address starting with http:// or https://.")]
    [InlineData(UserFieldType.Text, "5", "{0} is text.")]
    public void Every_type_checks_its_format(UserFieldType type, string value, string message)
    {
        var field = new UserFieldDefinition("value", "Value", type) { Min = 1, Max = 10, Choices = [new("a", "A"), new("b", "B")] }.Normalized();

        Problems([field], $$"""{"value":{{value}}}""", "{}", UserFieldEditor.Admin).ShouldBe([("value", message)]);
    }

    [Fact]
    public void Valid_values_of_every_type_pass()
    {
        UserFieldDefinition[] fields =
        [
            new("number", "Number", UserFieldType.Number) { Min = 1, Max = 10 }, new("date", "Date", UserFieldType.Date), new("flag", "Flag", UserFieldType.Boolean),
            new("choice", "Choice", UserFieldType.Choice) { Choices = [new("a", "A")] }, new("land", "Land", UserFieldType.Country),
            new UserFieldDefinition("phone", "Phone", UserFieldType.Phone).Normalized(), new UserFieldDefinition("mail", "Mail", UserFieldType.Email).Normalized(),
            new UserFieldDefinition("site", "Site", UserFieldType.Url).Normalized(),
        ];

        Problems(fields, """{"number":1.5,"date":"2026-12-13","flag":true,"choice":"a","land":"DE","phone":"+49 (0) 30/123-4.5","mail":"a@b.test","site":"https://x.test"}""",
            "{}", UserFieldEditor.Admin).ShouldBeEmpty();
    }

    [Fact]
    public void Unknown_keys_are_refused()
    {
        Problems([Company], """{"nope":"x"}""", "{}", UserFieldEditor.Admin).ShouldBe([("nope", "There is no user field {0}.")]);
        // a value kept as stored is no change
        Problems([Company], """{"nope":"x"}""", """{"nope":"x"}""", UserFieldEditor.Admin).ShouldBeEmpty();
    }

    [Fact]
    public void Case_variants_of_a_key_are_unknown_keys()
    {
        // a variant would skip the field's rules and land on the field when stored
        Problems([Terms], """{"TERMS":{"accepted":true,"at":"2000-01-01T00:00:00Z","version":99}}""", "{}", UserFieldEditor.Self)
            .ShouldBe([("TERMS", "There is no user field {0}.")]);
        Problems([Badge], """{"Badge":"B-2"}""", """{"badge":"B-1"}""", UserFieldEditor.Self).ShouldBe([("Badge", "There is no user field {0}.")]);
        Problems([Badge], """{"BADGE":"B-2"}""", "{}", UserFieldEditor.Admin).ShouldBe([("BADGE", "There is no user field {0}.")]);
    }

    [Fact]
    public void The_size_is_capped()
    {
        var notes = new UserFieldDefinition("notes", "Notes", UserFieldType.MultilineText) { MaxLength = 20_000 };

        Problems([notes], $$"""{"notes":"{{new string('x', 17_000)}}"}""", "{}", UserFieldEditor.Admin).ShouldBe([("", "The user fields hold too much data.")]);
    }

    [Theory]
    [InlineData("jobTitle", true)]
    [InlineData("termsAgreed2", true)]
    [InlineData("JobTitle", false)]
    [InlineData("job-title", false)]
    [InlineData("a", false)]
    [InlineData("", false)]
    public void Keys_follow_their_rule(string key, bool valid) => UserFieldRules.IsValidKey(key).ShouldBe(valid);

    [Theory]
    [InlineData("company", true)]
    [InlineData("job_title", true)]
    [InlineData("email", false)]
    [InlineData("sub", false)]
    [InlineData("impersonator", false)]
    [InlineData("oi_x", false)]
    [InlineData("Company", false)]
    [InlineData("c", false)]
    public void Claims_follow_their_rule(string claim, bool valid) => UserFieldRules.IsValidClaim(claim).ShouldBe(valid);

    [Fact]
    public void Pending_consents_follow_the_version()
    {
        var optional = Terms with { Key = "news", Required = false, Registration = UserFieldRegistration.Optional };
        JsonNode Accepted(int version, bool accepted = true) => UserFieldValues.Stamp(accepted, version, DateTimeOffset.UtcNow);

        UserFieldRules.PendingConsents([Terms, optional], new JsonObject { ["terms"] = Accepted(1) }).ShouldBe([Terms]);
        UserFieldRules.PendingConsents([Terms, optional], new JsonObject { ["terms"] = Accepted(2) }).ShouldBeEmpty();
        UserFieldRules.PendingConsents([Terms, optional], new JsonObject { ["terms"] = Accepted(2, accepted: false) }).ShouldBe([Terms]);
        UserFieldRules.PendingConsents([Terms, optional], []).ShouldBe([Terms]);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_consent_for_new_users_only_skips_the_gate_but_not_the_registration(bool askExistingUsers)
    {
        var terms = Terms with { AskExistingUsers = askExistingUsers };
        var stale = new JsonObject { ["terms"] = UserFieldValues.Stamp(true, 1, DateTimeOffset.UtcNow) };

        UserFieldRules.PendingConsents([terms], []).Count.ShouldBe(askExistingUsers ? 1 : 0);
        UserFieldRules.PendingConsents([terms], stale).Count.ShouldBe(askExistingUsers ? 1 : 0);
        Problems([terms], "{}", "{}", UserFieldEditor.Registration, UserFieldStep.Profile).ShouldBe([("terms", "Accept \"{0}\" to continue.")]);
    }

    [Fact]
    public void The_consent_gate_asks_only_for_acceptance_whatever_the_profile_says()
    {
        var locked = Terms with { Profile = UserFieldProfile.ReadOnly };
        var hidden = Terms with { Key = "privacy", Profile = UserFieldProfile.Hidden };

        UserFieldRules.CheckGate([locked, hidden], ["terms", "privacy"]).ShouldBeEmpty();
        UserFieldRules.CheckGate([locked, hidden], ["terms"]).Select(p => (p.Key, p.Message)).ShouldBe([("privacy", "Accept \"{0}\" to continue.")]);
    }
}
