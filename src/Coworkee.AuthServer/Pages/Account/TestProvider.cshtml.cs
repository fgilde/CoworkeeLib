using System.Security.Claims;
using Coworkee.AuthServer.External;
using Coworkee.Identity;
using Coworkee.Identity.Domain;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Coworkee.AuthServer.Pages.Account;

/// <summary>
/// Lets a system administrator sign in at a provider and shows what it sends back, for providers not offered as a sign-in method too.
/// Nothing is signed in, linked or logged: the external cookie is read once and removed, the administrator's own session stays untouched.
/// </summary>
[Authorize(AuthenticationSchemes = "Identity.Application")]
public sealed class TestProviderModel(ExternalSchemes schemes, UserManager<User> users) : PageModel
{
    public string Provider { get; private set; } = string.Empty;

    public string? Error { get; private set; }

    public string? Subject { get; private set; }

    public string? Email { get; private set; }

    public bool EmailVerified { get; private set; }

    public string? GivenName { get; private set; }

    public string? FamilyName { get; private set; }

    public async Task<IActionResult> OnGetAsync(string? scheme)
    {
        if (await FindAsync(scheme) is not { } provider)
        {
            return NotFound();
        }

        Response.Headers.CacheControl = "no-store";
        return Challenge(new AuthenticationProperties { RedirectUri = Url.Page("TestProvider", "Result", new { scheme = provider.Scheme }) }, provider.Scheme);
    }

    public async Task<IActionResult> OnGetResultAsync(string? scheme, string? remoteError)
    {
        if (await FindAsync(scheme) is not { } provider)
        {
            return NotFound();
        }

        Response.Headers.CacheControl = "no-store";
        Provider = provider.Options.DisplayName ?? provider.Scheme;
        var external = remoteError is null ? await HttpContext.AuthenticateAsync(IdentityConstants.ExternalScheme) : null;
        await HttpContext.SignOutAsync(IdentityConstants.ExternalScheme);
        if (external?.Principal is not { } principal)
        {
            Error = remoteError ?? AuthTexts.T("The sign-in provider did not confirm the sign-in.");
            return Page();
        }

        Subject = principal.FindFirstValue(ClaimTypes.NameIdentifier);
        Email = ExternalProviderPresets.Email(provider.Options.Type, principal);
        EmailVerified = ExternalProviderPresets.EmailVerified(provider.Options.Type, principal);
        GivenName = principal.FindFirstValue(ClaimTypes.GivenName);
        FamilyName = principal.FindFirstValue(ClaimTypes.Surname);
        return Page();
    }

    private async Task<EffectiveProvider?> FindAsync(string? scheme)
    {
        var user = await users.GetUserAsync(User);
        return user is not null && scheme is not null && await SystemAdmins.IsSystemAdminAsync(HttpContext.RequestServices, user.Id, user.TenantId, HttpContext.RequestAborted)
            ? schemes.Find(scheme!) : null;
    }
}
