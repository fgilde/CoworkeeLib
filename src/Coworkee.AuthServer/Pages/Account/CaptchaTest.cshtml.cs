using Coworkee.Account.Captcha;
using Coworkee.Contracts.Captcha;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Coworkee.AuthServer.Pages.Account;

/// <summary>
/// The widget of a provider configuration for the test on the admin page's captcha section: the page frames
/// <c>/Account/CaptchaTest?type=&amp;siteKey=&amp;theme=&amp;origin=</c> (through /bff/captcha-test), and every solved token goes back to
/// <c>origin</c> by postMessage; the app's API verifies it against the stored configuration. Only the public site key comes along, no secret and
/// no stored configuration is read. Like the sign-in preview it answers only inside a frame of a registered client's origin (frame-ancestors), so the
/// app's own content security policy never needs a provider's origins.
/// </summary>
public sealed class CaptchaTestModel : PageModel
{
    public const string Path = "/Account/CaptchaTest";

    public CaptchaChallenge Captcha { get; private set; } = null!;

    /// <summary>light, dark or system, as the admin page shows itself.</summary>
    public string Theme { get; private set; } = "system";

    public string Origin { get; private set; } = string.Empty;

    public IActionResult OnGet(string? type, string? siteKey, string? theme, string? origin)
    {
        if (Request.Headers["Sec-Fetch-Dest"] != "iframe" || !Enum.GetNames<CaptchaProviderType>().Contains(type)
            || siteKey is not { Length: > 0 and <= 500 } || siteKey.Any(char.IsControl)
            || !Uri.TryCreate(origin, UriKind.Absolute, out var parent) || parent.Scheme is not ("https" or "http"))
        {
            return NotFound();
        }

        Theme = theme is "light" or "dark" ? theme : "system";
        Origin = parent.GetLeftPart(UriPartial.Authority);
        var provider = Enum.Parse<CaptchaProviderType>(type!);
        Captcha = new CaptchaChallenge(provider, siteKey, CaptchaSettings.TestAction, CaptchaProviderInfo.For(provider));
        ViewData["CaptchaTheme"] = Theme;
        return Page();
    }
}
