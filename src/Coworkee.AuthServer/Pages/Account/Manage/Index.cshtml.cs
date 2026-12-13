using Coworkee.Identity.Domain;
using Coworkee.Settings;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Coworkee.AuthServer.Pages.Account.Manage;

[Authorize(AuthenticationSchemes = "Identity.Application")]
public sealed class IndexModel(ISettingProvider settings, External.SignInMethodResolver methods, UserManager<User> users) : PageModel
{
    public bool ShowsPasskeys { get; private set; }

    /// <summary>Providers are offered, or the user still has accounts of providers (offered or not) to look at and unlink.</summary>
    public bool ShowsLinkedAccounts { get; private set; }

    public async Task OnGetAsync()
    {
        var offered = await methods.ResolveAsync(HttpContext.RequestAborted);
        ShowsPasskeys = await Passkeys.EnabledAsync(offered, settings, HttpContext.RequestAborted);
        ShowsLinkedAccounts = offered.HasProviders || (await users.GetUserAsync(User) is { } user && (await users.GetLoginsAsync(user)).Count > 0);
    }
}
