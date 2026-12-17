using System.Net;
using System.Security.Claims;
using Coworkee.Account;
using Coworkee.AuthServer.External;
using Coworkee.Contracts.Configuration;
using Coworkee.Contracts.Identity;
using Coworkee.Identity.Domain;
using Coworkee.Identity.Users.Fields;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Coworkee.AuthServer.Tests;

/// <summary>A new provider user completes the required user fields the provider did not fill before the account is created.</summary>
public sealed class ExternalCompletionTests(AuthApp app) : IAsyncLifetime
{
    private UserFieldOptions Code => app.App.Services.GetRequiredService<IOptionsMonitor<UserFieldOptions>>().CurrentValue;

    private RegistrationOptions Registration => app.App.Services.GetRequiredService<IOptionsMonitor<RegistrationOptions>>().CurrentValue;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await app.SetupAsync();
        await app.SetSettingAsync(AccountSettings.AllowRegistration, "true");
        await app.SetSettingAsync(AccountSettings.RegistrationRequiresActivation, "false");
        // nothing else to complete: no address, no documents
        (Registration.RequireAddress, Registration.RequireDocuments) = (false, false);
    }

    public async ValueTask DisposeAsync()
    {
        Code.Fields.Clear();
        Code.BuiltIns.Clear();
        (Registration.RequireAddress, Registration.RequireDocuments, Registration.NameEntry) = (true, true, NameEntry.Separate);
        await app.App.Services.GetRequiredService<HybridCache>().RemoveByTagAsync(UserFieldCatalog.CacheTag, Ct);
    }

    [Fact]
    public async Task A_provider_user_completes_missing_required_fields()
    {
        await app.InDbAsync(db =>
        {
            db.Add(new UserField { Key = "company", Source = UserFieldSource.Ui, Type = UserFieldType.Text, Label = "Company", Registration = UserFieldRegistration.Required });
            return db.SaveChangesAsync(Ct);
        });
        await app.App.Services.GetRequiredService<HybridCache>().RemoveByTagAsync(UserFieldCatalog.CacheTag, Ct);
        using var browser = app.Browser();

        var wizard = await CompletionAsync(browser, "kc-c1", "nora@acme.test");
        wizard.Step.ShouldBe("profile");
        wizard.Html.ShouldContain("id=\"field-company\"");
        await wizard.NextAsync(("Input.FirstName", "Nora"), ("Input.LastName", "Kim"));
        wizard.Errors.ShouldBe(["Fill in Company."]);
        await wizard.NextAsync(("Input.FirstName", "Nora"), ("Input.LastName", "Kim"), ("Input.Properties[company]", "Acme"));
        wizard.Step.ShouldBe("summary");
        await wizard.SubmitAsync();

        (wizard.Status, wizard.Location).ShouldBe((HttpStatusCode.Redirect, "/home"));
        var user = await UserAsync("nora@acme.test");
        user.Properties.ShouldBe("""{"company":"Acme"}""");
        (await app.InDbAsync(db => db.Set<IdentityUserLogin<Guid>>().AnyAsync(l => l.UserId == user.Id && l.ProviderKey == "kc-c1", Ct))).ShouldBeTrue();
        (await browser.GetStringAsync("/test/whoami", Ct)).ShouldBe("nora@acme.test");
    }

    [Fact]
    public async Task A_required_consent_sends_a_provider_user_through_completion()
    {
        new UserFieldsBuilder(Code).Consent("terms", "I agree to the [terms].", link: "/terms", version: 2).Required().OnRegistration();
        (await FindOrCreateAsync("kc-c2", "otto@acme.test")).Error!.Code.ShouldBe(ExternalSignIn.CompletionRequired);
        using var browser = app.Browser();

        var wizard = await CompletionAsync(browser, "kc-c2", "otto@acme.test");
        wizard.Html.ShouldContain("id=\"field-terms\"");
        await wizard.NextAsync(("Input.FirstName", "Otto"), ("Input.LastName", "Org"));
        wizard.Errors.ShouldBe(["Accept \"I agree to the terms.\" to continue."]);
        await wizard.NextAsync(("Input.FirstName", "Otto"), ("Input.LastName", "Org"), ("Input.Properties[terms]", "true"));
        await wizard.SubmitAsync();

        var terms = UserFieldValues.Consent(UserFieldValues.Parse((await UserAsync("otto@acme.test")).Properties)["terms"])!;
        (terms.Accepted, terms.Version).ShouldBe((true, 2));
        terms.At.ShouldBe(DateTimeOffset.UtcNow, TimeSpan.FromMinutes(1));
    }

    [Fact]
    public async Task Optional_fields_do_not_stop_a_provider_user()
    {
        new UserFieldsBuilder(Code).Text("company", "Company").OnRegistration().Consent("news", "I want the newsletter.").OnRegistration();

        var created = await FindOrCreateAsync("kc-c3", "ida@acme.test");

        created.IsSuccess.ShouldBeTrue();
        (await UserAsync("ida@acme.test")).Properties.ShouldBeNull();
    }

    [Fact]
    public async Task Account_step_fields_move_to_the_completion_step()
    {
        Registration.NameEntry = NameEntry.Single;
        new UserFieldsBuilder(Code).BuiltIn(BuiltInUserFields.FirstName).OnRegistration(UserFieldStep.Account).BuiltIn(BuiltInUserFields.LastName)
            .OnRegistration(UserFieldStep.Account).Text("company", "Company").Required().OnRegistration(UserFieldStep.Account);
        using var browser = app.Browser();

        var wizard = await CompletionAsync(browser, "kc-c4", "gia@acme.test");

        wizard.Step.ShouldBe("profile");
        wizard.Html.ShouldContain("<input id=\"name\" type=\"text\" autocomplete=\"name\" required autofocus name=\"Input.FullName\" value=\"Given Family\" />");
        wizard.Html.ShouldContain("id=\"field-company\"");
        await wizard.NextAsync(("Input.FullName", "Gia Family"), ("Input.Properties[company]", "Acme"));
        await wizard.SubmitAsync();
        var user = await UserAsync("gia@acme.test");
        (user.FirstName, user.LastName, user.Properties).ShouldBe(("Gia", "Family", """{"company":"Acme"}"""));
    }

    /// <summary>Signs in with the provider (first and last name given) and opens the completion step it redirects to.</summary>
    private async Task<RegistrationWizard> CompletionAsync(HttpClient browser, string subject, string email)
    {
        (await browser.GetAsync($"/test/external?sub={subject}&email={email}&given=Given&family=Family", Ct)).EnsureSuccessStatusCode();
        using var callback = await browser.GetAsync("/Account/ExternalLogin?handler=Callback&returnUrl=%2Fhome", Ct);
        callback.StatusCode.ShouldBe(HttpStatusCode.Redirect);
        return await new RegistrationWizard(browser).StartAsync(callback.Headers.Location!.OriginalString);
    }

    private async Task<Coworkee.Core.Results.Result<User>> FindOrCreateAsync(string subject, string email)
    {
        var login = new ExternalLoginInfo(new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(ClaimTypes.NameIdentifier, subject), new Claim(ClaimTypes.Email, email), new Claim("email_verified", "true"),
            new Claim(ClaimTypes.GivenName, "Given"), new Claim(ClaimTypes.Surname, "Family"),
        ], "keycloak")), "keycloak", subject, "keycloak");
        await using var scope = app.App.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<ExternalSignIn>().FindOrCreateAsync(login, Ct);
    }

    private Task<User> UserAsync(string email) => app.InDbAsync(db => db.Set<User>().SingleAsync(u => u.Email == email, Ct));
}
