using Coworkee.Account.Captcha;
using Coworkee.Contracts.Captcha;
using Coworkee.Contracts.Configuration;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Options;

namespace Coworkee.AuthServer.Pages.Account;

/// <summary>
/// The widget of a provider configuration for the test on the admin page's captcha section: the page frames
/// <c>/Account/CaptchaTest?type=&amp;siteKey=&amp;theme=&amp;origin=</c> (through /bff/captcha-test), and every solved token goes back to
/// <c>origin</c> by postMessage; the app's API verifies it against the stored configuration. Only the public site key comes along, no secret and
/// no stored configuration is read. Like the sign-in preview it answers only inside a frame of a registered client's origin (frame-ancestors), so the
/// app's own content security policy never needs a provider's origins. The self-hosted proof of work has no site key: the frame names the stored
/// configuration (<c>type=ProofOfWork&amp;provider=&lt;id&gt;</c>) and the page signs a puzzle with its key and the test action, which no form accepts.
/// </summary>
public sealed class CaptchaTestModel(IOptions<AuthServerOptions> options, CaptchaVerifier verifier) : PageModel
{
    public const string Path = "/Account/CaptchaTest";

    public CaptchaChallenge Captcha { get; private set; } = null!;

    /// <summary>light, dark or system, as the admin page shows itself.</summary>
    public string Theme { get; private set; } = "system";

    public string Origin { get; private set; } = string.Empty;

    public async Task<IActionResult> OnGetAsync(string? type, string? siteKey, string? theme, string? origin, Guid? provider)
    {
        var selfHosted = type == nameof(CaptchaProviderType.ProofOfWork);
        if (Request.Headers["Sec-Fetch-Dest"] != "iframe" || !Enum.GetNames<CaptchaProviderType>().Contains(type)
            || (selfHosted ? provider is null : siteKey is not { Length: > 0 and <= 500 } || siteKey.Any(char.IsControl))
            || !Uri.TryCreate(origin, UriKind.Absolute, out var parent) || parent.Scheme is not ("https" or "http"))
        {
            return NotFound();
        }

        // the tokens go only to an origin that may frame the page anyway, never to one a link names
        Origin = parent.GetLeftPart(UriPartial.Authority);
        if (!CoworkeeAuthServerModule.FrameAncestors(options.Value, await CoworkeeAuthServerModule.StoredClientsAsync(HttpContext), framed: true)
                .Contains(Origin, StringComparer.OrdinalIgnoreCase))
        {
            return NotFound();
        }

        Theme = theme is "light" or "dark" ? theme : "system";
        if (selfHosted)
        {
            if (await verifier.GetTestChallengeAsync(provider!.Value, HttpContext.RequestAborted) is not { } challenge)
            {
                return NotFound();
            }

            Captcha = challenge;
        }
        else
        {
            var kind = Enum.Parse<CaptchaProviderType>(type!);
            Captcha = new CaptchaChallenge(kind, siteKey!, CaptchaSettings.TestAction, CaptchaProviderInfo.For(kind));
        }

        ViewData["CaptchaTheme"] = Theme;
        return Page();
    }
}
