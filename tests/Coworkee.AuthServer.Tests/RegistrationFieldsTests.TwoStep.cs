using Coworkee.AuthServer.Registration;
using Coworkee.Contracts.Configuration;
using Coworkee.Contracts.Identity;

namespace Coworkee.AuthServer.Tests;

/// <summary>One full-name field and fields on the account step: the two-step registration of the Realtime app (CoShipee).</summary>
public sealed partial class RegistrationFieldsTests
{
    [Theory]
    [InlineData("Ada", "Ada", null)]
    [InlineData("Ada  van Dyk", "Ada", "van Dyk")]
    [InlineData(" Ada Lovelace ", "Ada", "Lovelace")]
    [InlineData("  ", null, null)]
    public void A_full_name_splits_at_its_first_blank(string fullName, string? first, string? last) =>
        RegistrationInput.SplitName(fullName).ShouldBe((first, last));

    [Fact]
    public async Task The_realtime_registration_takes_two_steps_with_a_full_name()
    {
        (Registration.RequireAddress, Registration.NameEntry) = (false, NameEntry.Single);
        Fields.BuiltIn("firstName").OnRegistration(UserFieldStep.Account).BuiltIn("lastName").OnRegistration(UserFieldStep.Account)
            .Text("company", "Company").MaxLength(100).OnRegistration().Text("jobTitle", "Job title").MaxLength(100).OnRegistration()
            .Text("location", "Location").MaxLength(100).OnRegistration()
            .BuiltIn("country").Type(UserFieldType.Country).OnRegistration().Order(125).BuiltIn("phoneNumber").OnRegistration().Order(126)
            .Consent("termsAgreed", "I agree to the [terms of use] and the processing of my data per the privacy policy.", link: "/terms", version: 1).Required().OnRegistration()
            .Consent("marketingOpt", "I agree to receive marketing communication.").OnRegistration();
        var wizard = await new RegistrationWizard(app.Browser()).StartAsync();

        Steps(wizard.Html).ShouldBe(["Account", "Personal data", "Documents"]);
        Order(wizard.Html, "id=\"name\"", "id=\"email\"", "id=\"password\"", "id=\"confirm\"");
        Input(wizard.Html, "name").ShouldBe("<input id=\"name\" type=\"text\" autocomplete=\"name\" required autofocus name=\"Input.FullName\" value=\"\" />");
        Input(wizard.Html, "email").ShouldNotContain("autofocus");
        wizard.Html.ShouldNotContain("id=\"first\"");
        wizard.Html.ShouldNotContain("id=\"last\"");

        await wizard.NextAsync(("Input.FullName", "Ada Lovelace"), ("Input.Email", "ada@acme.test"), ("Input.Password", "Passw0rd!x"), ("Input.ConfirmPassword", "Passw0rd!x"));
        wizard.Step.ShouldBe("profile");
        Order(wizard.Html, "id=\"field-company\"", "id=\"field-jobTitle\"", "id=\"field-location\"", "<select id=\"country\"", "id=\"phone\"", "id=\"field-termsAgreed\"",
            "id=\"field-marketingOpt\"");
        wizard.Html.ShouldContain("I agree to the <a href=\"/terms\" target=\"_blank\" rel=\"noopener\">terms of use</a> and the processing of my data per the privacy policy.");
        Input(wizard.Html, "field-termsAgreed").ShouldContain("type=\"checkbox\"");
        Input(wizard.Html, "field-marketingOpt").ShouldContain("type=\"checkbox\"");

        (string, string)[] profile = [("Input.Properties[company]", "Acme"), ("Input.Properties[jobTitle]", "Engineer"), ("Input.Properties[location]", "London"),
            ("Input.Country", "DE"), ("Input.PhoneNumber", "+44 1")];
        await wizard.NextAsync(profile);
        wizard.Step.ShouldBe("profile");
        wizard.Errors.ShouldBe(["Accept \"I agree to the terms of use and the processing of my data per the privacy policy.\" to continue."]);

        await wizard.NextAsync([.. profile, ("Input.Properties[termsAgreed]", "true")]);
        wizard.Step.ShouldBe("documents");
        await wizard.SubmitAsync(Passport);

        var user = await UserAsync("ada@acme.test");
        (user.FirstName, user.LastName, user.Country, user.PhoneNumber).ShouldBe(("Ada", "Lovelace", "DE", "+44 1"));
        var values = UserFieldValues.Parse(user.Properties);
        (values["company"]!.GetValue<string>(), values["jobTitle"]!.GetValue<string>(), values["location"]!.GetValue<string>()).ShouldBe(("Acme", "Engineer", "London"));
        UserFieldValues.Consent(values["termsAgreed"])!.Accepted.ShouldBeTrue();
        UserFieldValues.Consent(values["marketingOpt"])!.Accepted.ShouldBeFalse();
    }

    [Fact]
    public async Task A_name_without_a_space_is_a_first_name()
    {
        Registration.NameEntry = NameEntry.Single;
        var wizard = await StartProfileAsync();
        wizard.Html.ShouldContain("id=\"name\"");

        await wizard.NextAsync(("Input.Street", "Main 1"), ("Input.ZipCode", "12345"), ("Input.City", "Town"), ("Input.Country", "Germany"));
        wizard.Errors.ShouldBe(["Enter your name."]);
        await wizard.NextAsync(("Input.FullName", "Ada"), ("Input.Street", "Main 1"), ("Input.ZipCode", "12345"), ("Input.City", "Town"), ("Input.Country", "Germany"));
        wizard.Html.ShouldContain("<dt>Name</dt><dd>Ada </dd>");
        await wizard.SubmitAsync(Passport);

        var user = await UserAsync("nia@acme.test");
        (user.FirstName, user.LastName).ShouldBe(("Ada", null));
    }

    [Fact]
    public async Task Separate_stays_the_default()
    {
        var wizard = await StartProfileAsync();

        wizard.Html.ShouldContain("id=\"first\"");
        wizard.Html.ShouldContain("id=\"last\"");
        wizard.Html.ShouldNotContain("id=\"name\"");
    }

    private static void Order(string html, params string[] parts)
    {
        var positions = parts.Select(p => (Part: p, At: html.IndexOf(p, StringComparison.Ordinal))).ToList();
        positions.ShouldAllBe(p => p.At >= 0);
        positions.Select(p => p.Part).ShouldBe(positions.OrderBy(p => p.At).Select(p => p.Part));
    }
}
