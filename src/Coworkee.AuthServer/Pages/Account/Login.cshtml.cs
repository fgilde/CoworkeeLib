using Coworkee.Account.Captcha;
using Coworkee.Application.Auditing;
using Coworkee.AuthServer.Registration;
using Coworkee.Contracts.Auditing;
using Coworkee.Contracts.Configuration;
using Coworkee.Core.Security;
using Coworkee.Identity.Domain;
using Coworkee.Infrastructure.Persistence;
using Coworkee.Settings;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Options;
using static Coworkee.AuthServer.AuthTexts;
using SignInResult = Microsoft.AspNetCore.Identity.SignInResult;

namespace Coworkee.AuthServer.Pages.Account;

public sealed class LoginModel(
    SignInManager<User> signIn, UserManager<User> users, CoworkeeDbContext db, ISettingProvider settings,
    IOptions<AuthServerOptions> options, ISecurityLog securityLog, CaptchaVerifier captcha,
    External.ExternalSchemes schemes, External.SignInMethodResolver methods) : PageModel
{
    [BindProperty]
    public LoginInput Input { get; set; } = new();

    public string? ErrorMessage { get; private set; }

    public bool AllowRegistration { get; private set; }

    /// <summary>The sign-in methods the page offers.</summary>
    public External.SignInMethodSet Methods { get; private set; } = new(true, [], false);

    /// <summary>The providers of <see cref="Methods"/>, in their order.</summary>
    public IReadOnlyList<External.EffectiveProvider> OfferedProviders { get; private set; } = [];

    public LoginMode Mode => Methods.Mode;

    public bool ShowsPasswordForm => Methods.Password;

    public bool ShowsPasskeys { get; private set; }

    /// <summary>The captcha of the password form, null without one; the page has no tenant yet, so the global choice applies.</summary>
    public CaptchaChallenge? Captcha { get; private set; }

    public bool AllowUserName => options.Value.Login.AllowUserName;

    public IReadOnlyList<(string Scheme, string DisplayName)> Providers => [.. OfferedProviders.Select(p => (p.Scheme, p.Options.DisplayName ?? p.Scheme))];

    public async Task<IActionResult> OnPostExternalAsync(string provider, string? returnUrl)
    {
        await ResolveAsync();
        return OfferedProviders.FirstOrDefault(p => string.Equals(p.Scheme, provider, StringComparison.OrdinalIgnoreCase)) is { } offered
            ? ChallengeProvider(offered.Scheme, returnUrl)
            : NotFound();
    }

    public async Task<IActionResult> OnGetAsync(string? returnUrl)
    {
        await ResolveAsync();
        // the only method is a provider: straight there, unless the admin's preview shows the page or the visitor comes back from it (direct=0)
        if (OfferedProviders is [var only] && !Methods.Password && !SignInPreview.IsPreview(HttpContext) && Request.Query["direct"] != "0"
            && await settings.GetAsync<bool>(AuthSettings.SkipToSingleProvider, HttpContext.RequestAborted))
        {
            return ChallengeProvider(only.Scheme, returnUrl);
        }

        AllowRegistration = (await RegistrationPolicy.LoadAsync(settings, HttpContext.RequestAborted)).Enabled && ShowsPasswordForm;
        ShowsPasskeys = await Passkeys.EnabledAsync(Methods, settings, HttpContext.RequestAborted);
        Captcha = ShowsPasswordForm ? await captcha.GetChallengeAsync(CaptchaUse.SignIn, HttpContext.RequestAborted) : null;

        // the authorization request carries the client's login_hint (the address entered in setup, for example)
        if (returnUrl is not null && returnUrl.IndexOf('?') is var query and >= 0
            && Microsoft.AspNetCore.WebUtilities.QueryHelpers.ParseQuery(returnUrl[query..]).TryGetValue("login_hint", out var hint) && hint.ToString() is { Length: > 0 and <= 256 } email)
        {
            Input.Email = email;
        }

        return Page();
    }

    /// <summary>A fresh proof-of-work puzzle for a page whose puzzle has expired (auth.js); 404 for another captcha or none.</summary>
    public async Task<IActionResult> OnGetChallengeAsync()
    {
        if ((await captcha.GetChallengeAsync(CaptchaUse.SignIn, HttpContext.RequestAborted))?.ProofOfWork is not { } challenge)
        {
            return NotFound();
        }

        Response.Headers.CacheControl = "no-store";
        return new JsonResult(challenge);
    }

    public async Task<IActionResult> OnPostAsync(string? returnUrl)
    {
        if (!await PrepareAsync())
        {
            return NotFound();
        }

        using var actor = CurrentUserScope.Begin(new ImpersonatedUser(null, null));
        // before the user is looked up: known and unknown addresses get the same answer, and no password is tried without a solved captcha
        if (await AuthCaptcha.CheckAsync(captcha, securityLog, CaptchaUse.SignIn, Captcha, HttpContext, SecurityActions.SignIn, Input.Email, "password") is { } refused)
        {
            ErrorMessage = refused;
            return Page();
        }

        var user = await users.FindByEmailAsync(Input.Email) ?? (AllowUserName ? await users.FindByNameAsync(Input.Email) : null);
        if (user is null || !MaySignIn(user))
        {
            // the right password of an account that waits for activation (or was deactivated) learns why; the check counts towards the lockout
            var inactive = user is { IsActive: false } && Wildcards.Allows(options.Value.Login.AllowedEmails, user.Email)
                           && (await signIn.CheckPasswordSignInAsync(user, Input.Password, lockoutOnFailure: true)).Succeeded;
            await db.SaveChangesAsync();
            await securityLog.WriteAsync(new SecurityLogEntry(SecurityActions.SignIn, user?.Id, user?.TenantId, false,
                user is null ? "UnknownUser" : inactive ? "Inactive" : "NotAllowed", new { login = Input.Email, method = "password" }));
            ErrorMessage = T(inactive ? "This account is not active yet or was deactivated." : "Email or password is not correct.");
            return Page();
        }

        // the cookie signs in only when the password was right
        AuthSessions.CredentialChecked(HttpContext);
        var result = await signIn.PasswordSignInAsync(user, Input.Password, Input.RememberMe, lockoutOnFailure: true);
        return await FinishAsync(user, result, returnUrl, "Email or password is not correct.", "password");
    }

    public async Task<IActionResult> OnPostPasskeyOptionsAsync()
    {
        if (!await PrepareAsync() || !ShowsPasskeys)
        {
            return NotFound();
        }

        using var actor = CurrentUserScope.Begin(new ImpersonatedUser(null, null));
        return Content(await signIn.MakePasskeyRequestOptionsAsync(null), "application/json");
    }

    /// <summary>A passkey is a strong sign-in on its own, so no second step follows; otherwise the same checks as the password.</summary>
    public async Task<IActionResult> OnPostPasskeyAsync(string? credential, string? returnUrl)
    {
        if (!await PrepareAsync() || !ShowsPasskeys)
        {
            return NotFound();
        }

        using var actor = CurrentUserScope.Begin(new ImpersonatedUser(null, null));
        var assertion = string.IsNullOrEmpty(credential) ? null : await AssertAsync(credential);
        if (assertion is not { Succeeded: true, User: { } user, Passkey: { IsUserVerified: true } passkey } || !MaySignIn(user))
        {
            await securityLog.WriteAsync(new SecurityLogEntry(SecurityActions.SignIn, assertion?.User?.Id, assertion?.User?.TenantId, false, "PasskeyNotAccepted",
                new { method = "passkey" }));
            ErrorMessage = T("The passkey was not accepted.");
            return Page();
        }

        var result = !await signIn.CanSignInAsync(user) ? SignInResult.NotAllowed
            : await users.IsLockedOutAsync(user) ? SignInResult.LockedOut
            : !(await users.AddOrUpdatePasskeyAsync(user, passkey)).Succeeded ? SignInResult.Failed
            : await SignInAsync(user);
        return await FinishAsync(user, result, returnUrl, "The passkey was not accepted.", "passkey");
    }

    private async Task<bool> PrepareAsync()
    {
        await ResolveAsync();
        AllowRegistration = (await RegistrationPolicy.LoadAsync(settings, HttpContext.RequestAborted)).Enabled;
        ShowsPasskeys = await Passkeys.EnabledAsync(Methods, settings, HttpContext.RequestAborted);
        Captcha = ShowsPasswordForm ? await captcha.GetChallengeAsync(CaptchaUse.SignIn, HttpContext.RequestAborted) : null;
        return ShowsPasswordForm;
    }

    private async Task ResolveAsync()
    {
        Methods = await methods.ResolveAsync(HttpContext.RequestAborted);
        OfferedProviders = [.. Methods.Schemes.Select(schemes.Find).OfType<External.EffectiveProvider>()];
        if (SignInPreview.ExternalOnly(HttpContext))
        {
            // the admin's preview of a sign-in by providers only: the configured ones, else two samples so the buttons' style shows
            Methods = Methods with { Password = false };
            OfferedProviders = OfferedProviders.Count > 0 ? OfferedProviders : SampleProviders;
        }
    }

    private static readonly IReadOnlyList<External.EffectiveProvider> SampleProviders =
    [
        new("google", new ExternalProviderOptions { Type = ExternalProviderType.Google, DisplayName = "Google" }, Contracts.Identity.SignInProviderSource.Code),
        new("microsoft", new ExternalProviderOptions { Type = ExternalProviderType.Microsoft, DisplayName = "Microsoft" }, Contracts.Identity.SignInProviderSource.Code),
    ];

    private ChallengeResult ChallengeProvider(string scheme, string? returnUrl)
    {
        var callback = Url.Page("./ExternalLogin", "Callback", new { returnUrl });
        var properties = signIn.ConfigureExternalAuthenticationProperties(scheme, callback);
        if (AuthSessions.AsksForFreshSignIn(returnUrl))
        {
            AskForFreshSignIn(properties);
        }

        return new ChallengeResult(scheme, properties);
    }

    private bool MaySignIn(User user) => user.IsActive && Wildcards.Allows(options.Value.Login.AllowedEmails, user.Email);

    private async Task<PasskeyAssertionResult<User>?> AssertAsync(string credential)
    {
        try
        {
            return await signIn.PerformPasskeyAssertionAsync(credential);
        }
        catch (InvalidOperationException)
        {
            // no sign-in underway in this browser, e.g. the options came from another tab that started a newer one
            return null;
        }
    }

    /// <summary>
    /// The client asked for a fresh sign-in: OpenID Connect providers get <c>max_age=0</c>, which every one accepts (Google refuses
    /// <c>prompt=login</c>). Whether the provider honours it does not matter: the callback stamps its own time of the sign-in.
    /// </summary>
    internal static void AskForFreshSignIn(Microsoft.AspNetCore.Authentication.AuthenticationProperties properties) =>
        properties.SetParameter<TimeSpan?>(Microsoft.IdentityModel.Protocols.OpenIdConnect.OpenIdConnectParameterNames.MaxAge, TimeSpan.Zero);

    private async Task<SignInResult> SignInAsync(User user)
    {
        AuthSessions.CredentialChecked(HttpContext);
        await signIn.SignInAsync(user, isPersistent: false);
        return SignInResult.Success;
    }

    private async Task<IActionResult> FinishAsync(User user, SignInResult result, string? returnUrl, string failed, string method)
    {
        await db.SaveChangesAsync();
        // the second step logs the sign-in once it is done
        if (!result.RequiresTwoFactor)
        {
            var refused = result.Succeeded && AuthSessions.Refused(HttpContext);
            await securityLog.WriteAsync(new SecurityLogEntry(SecurityActions.SignIn, user.Id, user.TenantId, result.Succeeded && !refused, refused ? "SessionLimit" : SignInFailure(result), new { method }));
        }

        if (result.RequiresTwoFactor)
        {
            return RedirectToPage("LoginWith2fa", new { ReturnUrl = returnUrl, Input.RememberMe });
        }

        if (result.IsLockedOut)
        {
            ErrorMessage = LockedOutMessage(user);
            return Page();
        }

        if (result.IsNotAllowed)
        {
            ErrorMessage = T("Confirm your email address first; the link is in the mail we sent you.");
            return Page();
        }

        if (!result.Succeeded)
        {
            ErrorMessage = T(failed);
            return Page();
        }

        if (AuthSessions.Refused(HttpContext))
        {
            ErrorMessage = T("You are signed in on too many devices. Sign out on one of them first or ask an administrator to end a session.");
            return Page();
        }

        user.LastLoginAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync();

        return LocalRedirect(Url.IsLocalUrl(returnUrl) ? returnUrl : "/");
    }

    /// <summary>Failed attempts lock for minutes; an administrator's lock lasts days or has no end.</summary>
    internal static string LockedOutMessage(User user) =>
        user.LockoutEnd is { } end && end - DateTimeOffset.UtcNow > TimeSpan.FromDays(1)
            ? T("This account is locked. Please contact an administrator.")
            : T("Too many attempts. Try again later.");

    /// <summary>Why a sign-in failed, for the security log.</summary>
    internal static string? SignInFailure(SignInResult result) =>
        result.Succeeded ? null : result.IsLockedOut ? "LockedOut" : result.IsNotAllowed ? "NotAllowed" : "InvalidCredentials";

    public sealed class LoginInput
    {
        public string Email { get; set; } = string.Empty;

        public string Password { get; set; } = string.Empty;

        public bool RememberMe { get; set; }
    }
}
