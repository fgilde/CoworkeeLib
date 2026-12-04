using System.Net;
using Coworkee.Account;
using Coworkee.Contracts.Auditing;
using Coworkee.Contracts.Identity;
using Coworkee.Identity.Domain;
using Coworkee.Identity.Users;
using Coworkee.Infrastructure.Auditing;
using Coworkee.Notifications;
using Microsoft.EntityFrameworkCore;

namespace Coworkee.AuthServer.Tests;

public sealed partial class RegistrationTests
{
    [Fact]
    public async Task A_confirmed_new_account_gets_neither_a_session_nor_tokens_until_an_administrator_activates_it()
    {
        await app.SetSettingAsync(AccountSettings.RegistrationRequiresEmailConfirmation, "false");
        var wizard = await new RegistrationWizard(app.Browser()).FillAsync("wait@acme.test");

        await wizard.SubmitAsync(Passport);

        wizard.Html.ShouldContain("An administrator activates new accounts.");
        wizard.Html.ShouldNotContain("Your account is ready.");
        var user = await app.InDbAsync(db => db.Set<User>().SingleAsync(u => u.Email == "wait@acme.test", Ct));
        (user.IsActive, user.EmailConfirmed).ShouldBe((false, true));
        app.Mails.Sent.Select(m => (m.Template, m.To)).ShouldBe([("Identity.RegistrationPending", "wait@acme.test")]);
        (await app.InDbAsync(db => db.Set<Notification>().SingleAsync(n => n.Type == Registration.AccountRegistration.NotificationType, Ct)))
            .UserId.ShouldBe(_setup.AdminUserId);

        // the right password learns why, a wrong one gets the usual answer; neither leaves a cookie the authorization would take
        var flow = new OidcFlow(app);
        var (refused, html) = await flow.PostFormAsync("/Account/Login?ReturnUrl=" + Uri.EscapeDataString(flow.AuthorizeUrl),
            new() { ["Input.Email"] = "wait@acme.test", ["Input.Password"] = "Passw0rd!x" });
        refused.StatusCode.ShouldBe(HttpStatusCode.OK);
        WebUtility.HtmlDecode(html).ShouldContain("This account is not active yet or was deactivated.");
        var (_, wrong) = await flow.PostFormAsync("/Account/Login", new() { ["Input.Email"] = "wait@acme.test", ["Input.Password"] = "Wr0ng!pass" });
        WebUtility.HtmlDecode(wrong).ShouldContain("Email or password is not correct.");
        WebUtility.HtmlDecode(wrong).ShouldNotContain("not active yet");
        (await app.InDbAsync(db => db.Set<SecurityEvent>().AsNoTracking().Where(e => e.Action == SecurityActions.SignIn && e.UserId == user.Id)
                .OrderBy(e => e.At).ThenBy(e => e.Id).Select(e => e.Reason).ToListAsync(Ct)))
            .ShouldBe(["Inactive", "NotAllowed"]);
        using (var authorize = await flow.AuthorizeAsync())
        {
            authorize.StatusCode.ShouldBe(HttpStatusCode.Redirect);
            authorize.Headers.Location!.OriginalString.ShouldContain("/Account/Login");
        }

        (await OidcFlow.SendAsync(app, _setup.AdminUserId, _setup.TenantId, new UpdateUser(user.Id, new UpdateUserRequest("Nia", "New", IsActive: true))))
            .IsSuccess.ShouldBeTrue();

        app.Mails.Sent.ShouldContain(m => m.Template == "Identity.RegistrationApproved" && m.To == "wait@acme.test");
        (await new OidcFlow(app).SignInAsync("wait@acme.test", "Passw0rd!x")).GetProperty("access_token").GetString().ShouldNotBeNullOrEmpty();
    }

    [Fact]
    public async Task The_activation_setting_an_administrator_changes_counts_for_the_next_registration_of_the_running_auth_server()
    {
        // the default needs activation; the first registration has the settings in the cache of the auth server
        await (await new RegistrationWizard(app.Browser()).FillAsync("first@acme.test")).SubmitAsync(Passport);
        (await app.InDbAsync(db => db.Set<User>().SingleAsync(u => u.Email == "first@acme.test", Ct))).IsActive.ShouldBeFalse();

        await app.SetSettingAsync(AccountSettings.RegistrationRequiresActivation, "false");
        await (await new RegistrationWizard(app.Browser()).FillAsync("second@acme.test")).SubmitAsync(Passport);

        (await app.InDbAsync(db => db.Set<User>().SingleAsync(u => u.Email == "second@acme.test", Ct))).IsActive.ShouldBeTrue();
    }
}
