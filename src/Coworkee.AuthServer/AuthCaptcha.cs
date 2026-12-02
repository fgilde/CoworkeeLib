using Coworkee.Account.Captcha;
using Coworkee.Application.Auditing;
using Coworkee.Contracts.Auditing;
using Coworkee.Contracts.Captcha;
using Microsoft.AspNetCore.Http;
using static Coworkee.AuthServer.AuthTexts;

namespace Coworkee.AuthServer;

/// <summary>
/// The captcha of the password sign-in and the registration's last step: checked before the password or the new account, refusals and the passes of
/// <see cref="CaptchaSettings.FailOpen"/> written to the security log (the failure, never the token).
/// </summary>
internal static class AuthCaptcha
{
    /// <summary>The form error, or null when the form may go on.</summary>
    public static async Task<string?> CheckAsync(
        CaptchaVerifier verifier, ISecurityLog securityLog, CaptchaUse use, CaptchaChallenge? challenge, HttpContext context, string action, string login, string method)
    {
        // without a challenge the page showed no widget; the verifier still refuses when the chosen configuration cannot be read
        var token = challenge is null ? null : context.Request.Form[challenge.Info.ResponseField].ToString();
        var result = await verifier.VerifyAsync(use, token, context.Connection.RemoteIpAddress?.ToString(), context.RequestAborted);
        if (result.Failure is null)
        {
            return null;
        }

        await securityLog.WriteAsync(new SecurityLogEntry(action, null, null, result.Succeeded, SecurityReasons.CaptchaFailed,
            new { login, method, captcha = result.Failure, failOpen = result.Succeeded }), context.RequestAborted);
        return result.Succeeded ? null
            : result.Failure is CaptchaFailures.Unavailable or CaptchaFailures.Misconfigured ? T("The security check is not available right now. Try again later.")
            : T("Complete the security check and try again.");
    }

    /// <summary>
    /// Adds the provider's origins to the page's content security policy; only a page that shows the widget calls it. The page view is buffered, so its
    /// headers are still open; once an answer has started (a view that flushes early) the headers are read-only and the policy stays as it is.
    /// </summary>
    public static void AllowInPolicy(HttpContext context, CaptchaProviderInfo provider)
    {
        if (!context.Response.HasStarted)
        {
            context.Response.Headers.ContentSecurityPolicy = WithProvider(context.Response.Headers.ContentSecurityPolicy.ToString(), provider);
        }
    }

    internal static string WithProvider(string policy, CaptchaProviderInfo provider)
    {
        var directives = policy.Split("; ", StringSplitOptions.RemoveEmptyEntries).ToList();
        foreach (var (name, origins) in new[] { ("script-src", provider.ScriptSources), ("frame-src", provider.FrameSources), ("connect-src", provider.ConnectSources), ("style-src", provider.StyleSources) })
        {
            if (origins.Count == 0)
            {
                continue;
            }

            // a directive the policy does not name yet falls back to default-src 'self', which it keeps
            var index = directives.FindIndex(d => d.StartsWith(name + " ", StringComparison.Ordinal));
            if (index < 0)
            {
                directives.Add($"{name} 'self' {string.Join(' ', origins)}");
            }
            else
            {
                directives[index] += " " + string.Join(' ', origins);
            }
        }

        return string.Join("; ", directives);
    }
}
