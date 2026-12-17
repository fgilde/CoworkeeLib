using System.Text.Json;
using Coworkee.Contracts.Theming;
using Microsoft.AspNetCore.Http;

namespace Coworkee.AuthServer;

/// <summary>
/// The account pages with an unsaved <see cref="SignInDesign"/>, for the preview on the Sign-in page: <c>GET /Account/Preview?design={json}</c> renders the
/// real sign-in page with that design, <see cref="RegisterPath"/> the registration's account step (also while the registration is closed) and
/// <see cref="ForgotPasswordPath"/> the forgotten password page; <c>state=external</c> shows the sign-in without the password form and <c>mode=light|dark</c>
/// fixes the color mode. Only inside a frame (Sec-Fetch-Dest: iframe) of the registered clients' origins (frame-ancestors), so no link or other site can
/// show a crafted design under the auth server's address; the design passes the same checks as a saved one.
/// </summary>
public static class SignInPreview
{
    public const string Path = "/Account/Preview";

    public const string RegisterPath = "/Account/Preview/Register";

    public const string ForgotPasswordPath = "/Account/Preview/ForgotPassword";

    private const string Key = "coworkee:sign-in-preview";

    /// <summary>The checked design of a preview request; false (answer 404) for a preview request that is not a GET from a frame or has no valid design.</summary>
    public static bool TryStart(HttpContext context)
    {
        if (!HttpMethods.IsGet(context.Request.Method) || context.Request.Headers["Sec-Fetch-Dest"] != "iframe"
            || context.Request.Query["design"].ToString() is not { Length: > 0 and <= 8192 } json)
        {
            return false;
        }

        try
        {
            context.Items[Key] = AuthBrandingProvider.Checked(JsonSerializer.Deserialize<SignInDesign>(json, JsonSerializerOptions.Web) ?? new SignInDesign());
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    public static bool IsPreview(HttpContext context) =>
        context.Request.Path.Equals(Path, StringComparison.OrdinalIgnoreCase) || context.Request.Path.Equals(RegisterPath, StringComparison.OrdinalIgnoreCase)
        || context.Request.Path.Equals(ForgotPasswordPath, StringComparison.OrdinalIgnoreCase);

    /// <summary>"light" or "dark" when a started preview fixes the color mode, else null (the mode in force).</summary>
    public static string? Mode(HttpContext context) =>
        Started(context) && context.Request.Query["mode"].ToString() is "light" or "dark" ? context.Request.Query["mode"].ToString() : null;

    /// <summary>A started preview of the sign-in as it shows without the password form (only sign-in providers).</summary>
    public static bool ExternalOnly(HttpContext context) => Started(context) && context.Request.Query["state"] == "external";

    internal static SignInDesign? Design(HttpContext? context) => context?.Items[Key] as SignInDesign;

    private static bool Started(HttpContext context) => context.Items.ContainsKey(Key);
}
