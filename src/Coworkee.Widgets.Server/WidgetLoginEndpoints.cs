using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using Coworkee.Application.Localization;
using Coworkee.Application.Messaging;
using Coworkee.AspNetCore.Http;
using Coworkee.Contracts.Configuration;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;

namespace Coworkee.Widgets.Server;

/// <summary>
/// The popup sign-in of widgets on other sites: the login page <c>{BasePath}/login</c> (code + PKCE against the auth server, the consent per site,
/// the token to the opener at the checked site only), the origin check before it signs in and the user's consents.
/// </summary>
internal static partial class WidgetLoginEndpoints
{
    public static void Map(IEndpointRouteBuilder app, string basePath)
    {
        app.MapGet(basePath.TrimEnd('/') + "/login", Login).WithTags("Widgets").AllowAnonymous();
        var widgets = app.MapCoworkeeApi("/api/v1/widgets").WithTags("Widgets");
        widgets.MapGet("/origins/check", (string? origin, string? key, IDispatcher d, CancellationToken ct) => d.SendAsync(new CheckWidgetOrigin(origin, key), ct).ToHttpResult())
            .AllowWidgetAnonymous();
        widgets.MapGet("/consents", (string? origin, IDispatcher d, CancellationToken ct) => d.SendAsync(new GetWidgetConsent(origin), ct).ToHttpResult()).RequireAuthorization();
        widgets.MapPut("/consents", (string? origin, IDispatcher d, CancellationToken ct) => d.SendAsync(new GrantWidgetConsent(origin), ct).ToHttpResult()).RequireAuthorization();
    }

    private static readonly Lazy<string> Template = new(() =>
    {
        using var reader = new StreamReader(typeof(WidgetLoginEndpoints).Assembly.GetManifestResourceStream("Coworkee.Widgets.Server.Assets.login.html")!);
        return reader.ReadToEnd();
    });

    // nothing of the query reaches the page: the script reads origin, key and silent itself; culture only picks the texts
    private static IResult Login(HttpContext context, IOptions<WidgetServerOptions> options, IConfiguration configuration, IEnumerable<ITextTranslator> translators, string? culture)
    {
        var widgets = options.Value;
        var auth = configuration.GetSection(ApiAuthenticationOptions.Section).Get<ApiAuthenticationOptions>() ?? new ApiAuthenticationOptions();
        var root = GetWidgetsInfoHandler.PublicRoot(widgets, context.Request);
        var language = Culture(culture);
        string T(string text) => translators.Translate(text, language);
        var config = JsonSerializer.Serialize(new
        {
            authority = auth.Authority.TrimEnd('/'),
            clientId = widgets.ClientId,
            scope = ("openid " + auth.Audience).TrimEnd(),
            redirectUri = root + widgets.BasePath.TrimEnd('/') + "/login",
            api = root,
            appName = CheckWidgetOriginHandler.AppName(widgets, context.Request),
            texts = new
            {
                title = T("Sign in"),
                working = T("Signing in…"),
                refused = T("This site may not sign in to {0}"),
                consent = T("{0} wants to use {1} as {2}"),
                allow = T("Allow"),
                deny = T("Deny"),
                failed = T("The sign-in failed. Close this window and try again."),
                done = T("You can close this window."),
            },
        });
        var nonce = Convert.ToBase64String(RandomNumberGenerator.GetBytes(16));
        // a popup, never framed (nobody may lay the Allow button under a click of their own); talks to itself and the auth server only
        var authority = Uri.TryCreate(auth.Authority, UriKind.Absolute, out var a) ? " " + a.GetLeftPart(UriPartial.Authority) : "";
        context.Response.Headers.ContentSecurityPolicy =
            $"default-src 'none'; script-src 'nonce-{nonce}'; style-src 'nonce-{nonce}'; connect-src 'self'{authority}; base-uri 'none'; form-action 'none'; frame-ancestors 'none'";
        context.Response.Headers.CacheControl = "no-store";
        context.Response.Headers["Referrer-Policy"] = "no-referrer";
        var page = Placeholder().Replace(Template.Value, m => m.Value == "__nonce__" ? nonce : config);
        return Results.Content(page, "text/html; charset=utf-8");
    }

    // the loader passes data-culture; anything that is no culture name gets English
    private static CultureInfo Culture(string? name)
    {
        if (name is { Length: > 0 } && WidgetAssetEndpoints.CulturePattern().IsMatch(name))
        {
            try
            {
                return CultureInfo.GetCultureInfo(name);
            }
            catch (CultureNotFoundException)
            {
            }
        }

        return CultureInfo.GetCultureInfo("en");
    }

    [GeneratedRegex(@"/\*config\*/null|__nonce__")]
    private static partial Regex Placeholder();
}
