using System.Net;
using System.Text.Json.Nodes;
using Coworkee.Account;
using Coworkee.Contracts.Configuration;
using Coworkee.Contracts.Identity;
using Coworkee.Identity.Domain;
using Coworkee.Identity.Users.Fields;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Coworkee.AuthServer.Tests;

/// <summary>The registration asks for the user fields on their steps and checks them on the server; without fields it is the registration of before.</summary>
public sealed partial class RegistrationFieldsTests(AuthApp app) : IAsyncLifetime
{
    private static readonly (string, string, string, int) Passport = ("Document0", "passport.png", "image/png", 10);

    private UserFieldOptions Code => app.App.Services.GetRequiredService<IOptionsMonitor<UserFieldOptions>>().CurrentValue;

    private RegistrationOptions Registration => app.App.Services.GetRequiredService<IOptionsMonitor<RegistrationOptions>>().CurrentValue;

    private UserFieldsBuilder Fields => new(Code);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await app.SetupAsync();
        await app.SetSettingAsync(AccountSettings.AllowRegistration, "true");
    }

    public async ValueTask DisposeAsync()
    {
        Code.Fields.Clear();
        Code.BuiltIns.Clear();
        (Registration.RequireAddress, Registration.NameEntry) = (true, NameEntry.Separate);
        await app.App.Services.GetRequiredService<HybridCache>().RemoveByTagAsync(UserFieldCatalog.CacheTag, Ct);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Upgrading_changes_nothing_on_the_registration(bool requireAddress)
    {
        Registration.RequireAddress = requireAddress;
        var wizard = await new RegistrationWizard(app.Browser()).StartAsync();
        Segment(wizard.Html).ShouldBe(Pinned(AccountStep, "\n\n    "));

        await wizard.NextAsync(("Input.Email", "nia@acme.test"), ("Input.Password", "Passw0rd!x"), ("Input.ConfirmPassword", "Passw0rd!x"));
        Segment(wizard.Html).ShouldBe(Pinned(requireAddress ? ProfileStep : ProfileStepWithoutAddress, "\n\n    "));

        await wizard.NextAsync(("Input.FirstName", "Nia"), ("Input.LastName", "New"), ("Input.PhoneNumber", "+49 1"), ("Input.Street", "Main 1"),
            ("Input.ZipCode", "12345"), ("Input.City", "Town"), ("Input.Country", "Germany"));
        var summary = Segment(wizard.Html);
        summary[..summary.IndexOf("<p>Please add", StringComparison.Ordinal)].ShouldBe(Pinned(requireAddress ? SummaryStep : SummaryStepWithoutAddress, "\n\n"));

        await wizard.SubmitAsync(Passport);
        wizard.Errors.ShouldBeEmpty();
        (await UserAsync("nia@acme.test")).Properties.ShouldBeNull();
    }

    [Fact]
    public async Task App_fields_show_on_their_step_and_are_stored()
    {
        Fields.Text("company", "Company").Required().OnRegistration().Boolean("newsletter", "Newsletter").OnRegistration();
        var wizard = await StartProfileAsync();

        wizard.Html.ShouldContain("id=\"field-company\"");
        Input(wizard.Html, "field-company").ShouldContain("required");
        Input(wizard.Html, "field-company").ShouldContain("maxlength=\"200\"");
        await NextProfileAsync(wizard, ("Input.Properties[newsletter]", "true"));
        wizard.Errors.ShouldBe(["Fill in Company."]);

        await NextProfileAsync(wizard, ("Input.Properties[company]", " Acme "), ("Input.Properties[newsletter]", "true"));
        wizard.Html.ShouldContain("<dt>Company</dt><dd>Acme</dd>");
        wizard.Html.ShouldContain("<dt>Newsletter</dt><dd>Yes</dd>");
        await wizard.SubmitAsync(Passport);

        JsonNode.DeepEquals(JsonNode.Parse((await UserAsync("nia@acme.test")).Properties!), JsonNode.Parse("""{"company":"Acme","newsletter":true}""")).ShouldBeTrue();
    }

    [Fact]
    public async Task A_missing_required_consent_is_refused_on_the_server()
    {
        Fields.Consent("terms", "I agree to the terms.").Required().OnRegistration();
        var wizard = await StartProfileAsync();

        await NextProfileAsync(wizard);
        wizard.Step.ShouldBe("profile");
        wizard.Errors.ShouldBe(["Accept \"I agree to the terms.\" to continue."]);

        await NextProfileAsync(wizard, ("Input.Properties[terms]", "true"));
        wizard.Step.ShouldBe("documents");
        await wizard.SubmitAsync(Passport);
        var terms = UserFieldValues.Consent(UserFieldValues.Parse((await UserAsync("nia@acme.test")).Properties)["terms"]);
        terms.ShouldNotBeNull();
        (terms.Accepted, terms.Version).ShouldBe((true, 1));
    }

    [Fact]
    public async Task Hidden_fields_are_neither_shown_nor_taken()
    {
        Fields.Text("secret", "Secret").Text("company", "Company").OnRegistration();
        var wizard = await StartProfileAsync();
        wizard.Html.ShouldNotContain("field-secret");

        await NextProfileAsync(wizard, ("Input.Properties[secret]", "x"), ("Input.Properties[company]", "Acme"));
        await wizard.SubmitAsync(Passport);

        (await UserAsync("nia@acme.test")).Properties.ShouldBe("""{"company":"Acme"}""");
    }

    [Fact]
    public async Task Numbers_and_dates_are_read_invariant_in_any_language()
    {
        Fields.Number("seats", "Seats").OnRegistration().Date("since", "Customer since").OnRegistration();
        using var browser = app.Browser();
        browser.DefaultRequestHeaders.AcceptLanguage.ParseAdd("de-DE");
        var wizard = await StartProfileAsync(browser);

        await NextProfileAsync(wizard, ("Input.Properties[seats]", "1,5"), ("Input.Properties[since]", "2026-12-13"));
        wizard.Errors.ShouldBe(["Seats ist eine Zahl."]);

        await NextProfileAsync(wizard, ("Input.Properties[seats]", "1.5"), ("Input.Properties[since]", "2026-12-13"));
        await wizard.SubmitAsync(Passport);
        var values = UserFieldValues.Parse((await UserAsync("nia@acme.test")).Properties);
        values["seats"]!.GetValue<decimal>().ShouldBe(1.5m);
        values["since"]!.GetValue<string>().ShouldBe("2026-12-13");
    }

    [Fact]
    public async Task Choice_and_country_offer_their_values_and_refuse_others()
    {
        Fields.Choice("plan", "Plan", "Gold", "Silver").OnRegistration().Country("homeCountry", "Home country").OnRegistration();
        using var browser = app.Browser();
        browser.DefaultRequestHeaders.AcceptLanguage.ParseAdd("de-DE");
        var wizard = await StartProfileAsync(browser);

        wizard.Html.ShouldContain("<option value=\"Gold\">Gold</option>");
        WebUtility.HtmlDecode(wizard.Html).ShouldContain("<option value=\"DE\">Deutschland</option>");
        await NextProfileAsync(wizard, ("Input.Properties[plan]", "Iron"), ("Input.Properties[homeCountry]", "XX"));
        wizard.Errors.Count.ShouldBe(2);
        wizard.Step.ShouldBe("profile");

        await NextProfileAsync(wizard, ("Input.Properties[plan]", "Gold"), ("Input.Properties[homeCountry]", "DE"));
        wizard.Step.ShouldBe("documents");
    }

    [Fact]
    public async Task A_profile_step_without_fields_is_skipped()
    {
        Registration.RequireAddress = false;
        Fields.BuiltIn(BuiltInUserFields.FirstName).OnRegistration(UserFieldStep.Account).BuiltIn(BuiltInUserFields.LastName).OnRegistration(UserFieldStep.Account)
            .BuiltIn(BuiltInUserFields.PhoneNumber).OnRegistration(UserFieldStep.Account);
        Registration.RequireDocuments = false;
        try
        {
            var wizard = await new RegistrationWizard(app.Browser()).StartAsync();

            Steps(wizard.Html).ShouldBe(["Account", "Summary"]);
            await wizard.NextAsync(("Input.FirstName", "Nia"), ("Input.LastName", "New"), ("Input.Email", "nia@acme.test"), ("Input.Password", "Passw0rd!x"),
                ("Input.ConfirmPassword", "Passw0rd!x"));
            wizard.Step.ShouldBe("summary");
            await wizard.SubmitAsync();
            (await UserAsync("nia@acme.test")).FirstName.ShouldBe("Nia");
        }
        finally
        {
            Registration.RequireDocuments = true;
        }
    }

    [Fact]
    public async Task Fields_reach_the_page_without_restart()
    {
        var wizard = await StartProfileAsync();
        wizard.Html.ShouldNotContain("field-badge");

        await app.InDbAsync(db =>
        {
            db.Add(new UserField { Key = "badge", Source = UserFieldSource.Ui, Type = UserFieldType.Text, Label = "Badge", Registration = UserFieldRegistration.Optional });
            return db.SaveChangesAsync(Ct);
        });
        await app.App.Services.GetRequiredService<HybridCache>().RemoveByTagAsync(UserFieldCatalog.CacheTag, Ct);

        (await StartProfileAsync()).Html.ShouldContain("id=\"field-badge\"");
    }

    private async Task<RegistrationWizard> StartProfileAsync(HttpClient? browser = null)
    {
        var wizard = await new RegistrationWizard(browser ?? app.Browser()).StartAsync();
        await wizard.NextAsync(("Input.Email", "nia@acme.test"), ("Input.Password", "Passw0rd!x"), ("Input.ConfirmPassword", "Passw0rd!x"));
        wizard.Step.ShouldBe("profile");
        return wizard;
    }

    private static Task<RegistrationWizard> NextProfileAsync(RegistrationWizard wizard, params (string Name, string Value)[] fields) =>
        wizard.NextAsync([("Input.FirstName", "Nia"), ("Input.LastName", "New"), ("Input.Street", "Main 1"), ("Input.ZipCode", "12345"), ("Input.City", "Town"),
            ("Input.Country", "Germany"), .. fields]);

    private Task<User> UserAsync(string email) => app.InDbAsync(db => db.Set<User>().SingleAsync(u => u.Email == email, Ct));

    /// <summary>The markup between the hidden state and the buttons: what the steps render.</summary>
    private static string Segment(string html)
    {
        var start = html.IndexOf('>', html.IndexOf("name=\"State\"", StringComparison.Ordinal)) + 1;
        return html[start..html.IndexOf("<div class=\"actions\">", start, StringComparison.Ordinal)].ReplaceLineEndings("\n");
    }

    /// <summary>A pinned step as the page writes it: Register.cshtml's blanks around it, line ends as the checkout has them (Razor writes the file's).</summary>
    private static string Pinned(string markup, string after) => ("\n    " + markup + after).ReplaceLineEndings("\n");

    private static string Input(string html, string id)
    {
        var start = html.IndexOf($"id=\"{id}\"", StringComparison.Ordinal);
        return html[html.LastIndexOf('<', start)..(html.IndexOf('>', start) + 1)];
    }

    private static IReadOnlyList<string> Steps(string html) =>
        [.. System.Text.RegularExpressions.Regex.Matches(html[html.IndexOf("class=\"steps\"", StringComparison.Ordinal)..html.IndexOf("</ol>", StringComparison.Ordinal)], "<li[^>]*>([^<]+)</li>")
            .Select(m => m.Groups[1].Value)];

    // the markup of 76c8e4b6 (before the user fields) without its surrounding blanks, which Register.cshtml writes
    private const string AccountStep = """
<label for="email">Email</label>
<input id="email" type="email" autocomplete="email" required autofocus data-val="true" data-val-required="The Email field is required." name="Input.Email" value="" />
<label for="password">Password</label>
<input id="password" type="password" autocomplete="new-password" required data-val="true" data-val-required="The Password field is required." name="Input.Password" />
<p class="hint" data-password-rules>At least 8 characters, a digit, a lowercase letter, an uppercase letter, a special character.</p>

<label for="confirm">Repeat password</label>
<input id="confirm" type="password" autocomplete="new-password" required data-val="true" data-val-required="The ConfirmPassword field is required." name="Input.ConfirmPassword" />
""";

    private const string ProfileStep = """
<label for="first">First name</label>
<input id="first" type="text" autocomplete="given-name" required autofocus name="Input.FirstName" value="" />
<label for="last">Last name</label>
<input id="last" type="text" autocomplete="family-name" required name="Input.LastName" value="" />
<label for="phone">Phone</label>
<input id="phone" type="tel" autocomplete="tel" name="Input.PhoneNumber" value="" />
  <label for="street">Street</label>
  <input id="street" type="text" autocomplete="street-address" required name="Input.Street" value="" />
  <div class="row">
    <div>
      <label for="zip">Zip code</label>
      <input id="zip" type="text" autocomplete="postal-code" required name="Input.ZipCode" value="" />
    </div>
    <div>
      <label for="city">City</label>
      <input id="city" type="text" autocomplete="address-level2" required name="Input.City" value="" />
    </div>
  </div>
  <label for="country">Country</label>
  <input id="country" type="text" autocomplete="country-name" required name="Input.Country" value="" />
""";

    private const string ProfileStepWithoutAddress = """
<label for="first">First name</label>
<input id="first" type="text" autocomplete="given-name" required autofocus name="Input.FirstName" value="" />
<label for="last">Last name</label>
<input id="last" type="text" autocomplete="family-name" required name="Input.LastName" value="" />
<label for="phone">Phone</label>
<input id="phone" type="tel" autocomplete="tel" name="Input.PhoneNumber" value="" />
""";

    private const string SummaryStep = """
<dl class="summary">
  <dt>Email</dt><dd>nia@acme.test</dd>
  <dt>Name</dt><dd>Nia New</dd>
    <dt>Phone</dt><dd>&#x2B;49 1</dd>
    <dt>Address</dt><dd>Main 1, 12345 Town, Germany</dd>
</dl>
""";

    private const string SummaryStepWithoutAddress = """
<dl class="summary">
  <dt>Email</dt><dd>nia@acme.test</dd>
  <dt>Name</dt><dd>Nia New</dd>
    <dt>Phone</dt><dd>&#x2B;49 1</dd>
</dl>
""";
}
