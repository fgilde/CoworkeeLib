using Coworkee.Settings;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Coworkee.AuthServer.Pages.Account.Manage;

[Authorize(AuthenticationSchemes = "Identity.Application")]
public sealed class IndexModel(ISettingProvider settings, External.SignInMethodResolver methods) : PageModel
{
    public bool ShowsPasskeys { get; private set; }

    public async Task OnGetAsync() => ShowsPasskeys = await Passkeys.EnabledAsync(methods, settings, HttpContext.RequestAborted);
}
