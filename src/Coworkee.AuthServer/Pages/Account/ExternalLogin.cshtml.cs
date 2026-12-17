using Coworkee.Application.Auditing;
using Coworkee.AuthServer.External;
using Coworkee.Contracts.Auditing;
using Coworkee.Identity.Domain;
using Coworkee.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Coworkee.AuthServer.Pages.Account;

public sealed class ExternalLoginModel(
    SignInManager<User> signIn, ExternalSignIn external, CoworkeeDbContext db, SignInMethodResolver methods, ISecurityLog securityLog) : PageModel
{
    public string? ErrorMessage { get; private set; }

    public string? ReturnUrl { get; private set; }

    public async Task<IActionResult> OnGetCallbackAsync(string? returnUrl, string? remoteError)
    {
        var offered = await methods.ResolveAsync(HttpContext.RequestAborted);
        if (!offered.HasProviders)
        {
            await HttpContext.SignOutAsync(IdentityConstants.ExternalScheme);
            return NotFound();
        }

        ReturnUrl = returnUrl;
        var login = remoteError is null ? await signIn.GetExternalLoginInfoAsync() : null;
        if (login is not null && !offered.Offers(login.LoginProvider))
        {
            // a flow started before the admin switched the provider off
            await HttpContext.SignOutAsync(IdentityConstants.ExternalScheme);
            return NotFound();
        }

        var user = login is null ? null : await external.FindOrCreateAsync(login, HttpContext.RequestAborted);
        if (user?.Error?.Code == ExternalSignIn.CompletionRequired)
        {
            // the external cookie carries the login to the completion step, which takes it over
            return RedirectToPage("Register", "External", new { returnUrl });
        }

        await HttpContext.SignOutAsync(IdentityConstants.ExternalScheme);
        if (login is null || user is null)
        {
            ErrorMessage = AuthTexts.T("The sign-in provider did not confirm the sign-in.");
            return Page();
        }

        if (!user.IsSuccess)
        {
            await securityLog.WriteAsync(new SecurityLogEntry(SecurityActions.SignIn, null, null, false, user.Error!.Code, new { method = login.LoginProvider }));
            ErrorMessage = user.Error!.Message;
            return Page();
        }

        // SignInAsync ignores the lockout; the authorize endpoint would sign the user out again, and a direct redirect start over
        if (await signIn.UserManager.IsLockedOutAsync(user.Value))
        {
            await securityLog.WriteAsync(new SecurityLogEntry(SecurityActions.SignIn, user.Value.Id, user.Value.TenantId, false, "LockedOut", new { method = login.LoginProvider }));
            ErrorMessage = LoginModel.LockedOutMessage(user.Value);
            return Page();
        }

        AuthSessions.CredentialChecked(HttpContext);
        await signIn.SignInAsync(user.Value, isPersistent: false, login.LoginProvider);
        if (AuthSessions.Refused(HttpContext))
        {
            await securityLog.WriteAsync(new SecurityLogEntry(SecurityActions.SignIn, user.Value.Id, user.Value.TenantId, false, "SessionLimit", new { method = login.LoginProvider }));
            ErrorMessage = AuthTexts.T("You are signed in on too many devices. Sign out on one of them first or ask an administrator to end a session.");
            return Page();
        }

        user.Value.LastLoginAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(HttpContext.RequestAborted);
        await securityLog.WriteAsync(new SecurityLogEntry(SecurityActions.SignIn, user.Value.Id, user.Value.TenantId, Details: new { method = login.LoginProvider }));
        return LocalRedirect(Url.IsLocalUrl(returnUrl) ? returnUrl : "/");
    }
}
