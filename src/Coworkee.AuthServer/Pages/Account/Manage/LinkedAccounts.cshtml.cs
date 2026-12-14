using Coworkee.Application.Auditing;
using Coworkee.AuthServer.External;
using Coworkee.Contracts.Auditing;
using Coworkee.Contracts.Configuration;
using Coworkee.Core.Security;
using Coworkee.Identity.Domain;
using Coworkee.Infrastructure.Persistence;
using Coworkee.Settings;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using static Coworkee.AuthServer.AuthTexts;

namespace Coworkee.AuthServer.Pages.Account.Manage;

/// <summary>One account of a sign-in provider: <paramref name="Type"/> is null for a provider that is not offered any more.</summary>
public sealed record LinkedAccount(string Provider, string Key, string Name, ExternalProviderType? Type, bool Offered);

[Authorize(AuthenticationSchemes = "Identity.Application")]
public sealed class LinkedAccountsModel(
    UserManager<User> users, SignInManager<User> signIn, CoworkeeDbContext db, ISettingProvider settings,
    SignInMethodResolver methods, ExternalSchemes schemes, ISecurityLog securityLog) : PageModel
{
    public IReadOnlyList<LinkedAccount> Items { get; private set; } = [];

    /// <summary>The offered providers the user has no account of yet.</summary>
    public IReadOnlyList<(string Scheme, string Name, ExternalProviderType Type)> Available { get; private set; } = [];

    public string? Notice { get; private set; }

    public string? ErrorMessage { get; private set; }

    public static string IconPath(ExternalProviderType? type) => type is { } known ? ExternalProviderBrands.For(known).IconPath : ExternalProviderBrands.GenericIconPath;

    /// <summary>The user keeps a way in after the unlink: the password, another account of an offered provider or a passkey.</summary>
    internal static bool CanRemove(bool password, int otherOfferedLogins, bool passkey) => password || otherOfferedLogins > 0 || passkey;

    public Task<IActionResult> OnGetAsync() => RunAsync(user => ShowAsync(user));

    public Task<IActionResult> OnPostLinkAsync(string? provider) => RunAsync(async user =>
    {
        if (provider is null || !(await methods.ResolveAsync(HttpContext.RequestAborted)).Offers(provider) || schemes.Find(provider) is not { } found)
        {
            return NotFound();
        }

        // the registered scheme, in its case: the authentication schemes are case sensitive
        var callback = Url.Page("LinkedAccounts", "LinkCallback", new { provider = found.Scheme });
        return new ChallengeResult(found.Scheme, signIn.ConfigureExternalAuthenticationProperties(found.Scheme, callback, user.Id.ToString()));
    });

    public Task<IActionResult> OnGetLinkCallbackAsync(string? provider, string? remoteError) => RunAsync(async user =>
    {
        var login = remoteError is null ? await signIn.GetExternalLoginInfoAsync(user.Id.ToString()) : null;
        await HttpContext.SignOutAsync(IdentityConstants.ExternalScheme);
        if (login is null || !string.Equals(login.LoginProvider, provider, StringComparison.OrdinalIgnoreCase)
            || !(await methods.ResolveAsync(HttpContext.RequestAborted)).Offers(login.LoginProvider))
        {
            return await ShowAsync(user, error: T("The sign-in provider did not confirm the sign-in."));
        }

        var result = await users.AddLoginAsync(user, login);
        if (!result.Succeeded)
        {
            var taken = result.Errors.Any(e => e.Code == nameof(IdentityErrorDescriber.LoginAlreadyAssociated));
            if (taken && (await users.FindByLoginAsync(login.LoginProvider, login.ProviderKey))?.Id == user.Id)
            {
                return await ShowAsync(user, T("You have linked this account already."));
            }

            return await ShowAsync(user, error: taken ? T("This account is already linked to another user.") : T("The account could not be linked."));
        }

        return await SaveAsync(user, T("The account was linked."), SecurityActions.ExternalLoginLinked, login.LoginProvider);
    });

    /// <summary>
    /// The unlink rule runs here, on the stored accounts. Every login change renews the user's concurrency stamp in the same save,
    /// so of two requests that counted at once only the first one saves.
    /// </summary>
    public Task<IActionResult> OnPostRemoveAsync(string? provider, string? key) => RunAsync(async user =>
    {
        var all = await users.GetLoginsAsync(user);
        if (all.FirstOrDefault(l => string.Equals(l.LoginProvider, provider, StringComparison.OrdinalIgnoreCase) && l.ProviderKey == key) is not { } login)
        {
            return NotFound();
        }

        var offered = await methods.ResolveAsync(HttpContext.RequestAborted);
        var password = offered.Password && await users.HasPasswordAsync(user);
        var others = all.Count(l => l != login && offered.Offers(l.LoginProvider));
        var passkey = await Passkeys.EnabledAsync(offered, settings, HttpContext.RequestAborted) && (await users.GetPasskeysAsync(user)).Count > 0;
        if (!CanRemove(password, others, passkey))
        {
            return await ShowAsync(user, error: T("This is your only way to sign in. Set a password or link another account first."));
        }

        var result = await users.RemoveLoginAsync(user, login.LoginProvider, login.ProviderKey);
        if (!result.Succeeded)
        {
            return await ShowAsync(user, error: T("The account could not be removed."));
        }

        await signIn.RefreshSignInAsync(user);
        return await SaveAsync(user, T("The account was removed."), SecurityActions.ExternalLoginRemoved, login.LoginProvider);
    });

    private async Task<IActionResult> RunAsync(Func<User, Task<IActionResult>> action)
    {
        using var actor = CurrentUserScope.Begin(new ImpersonatedUser(null, null));
        return await users.GetUserAsync(User) is { } user ? await action(user) : Challenge();
    }

    private async Task<IActionResult> SaveAsync(User user, string done, string action, string provider)
    {
        try
        {
            // the store leaves saving to the unit of work
            await db.SaveChangesAsync(HttpContext.RequestAborted);
        }
        catch (DbUpdateConcurrencyException)
        {
            // another request changed the accounts (or the user) since this one counted them
            db.ChangeTracker.Clear();
            return await ShowAsync((await users.GetUserAsync(User))!, error: T("The accounts changed in the meantime. Please try again."));
        }

        await securityLog.WriteAsync(new SecurityLogEntry(action, user.Id, user.TenantId, Details: new { method = provider }), HttpContext.RequestAborted);
        return await ShowAsync(user, done);
    }

    private async Task<IActionResult> ShowAsync(User user, string? notice = null, string? error = null)
    {
        Notice = notice;
        ErrorMessage = error;
        var offered = await methods.ResolveAsync(HttpContext.RequestAborted);
        var logins = await users.GetLoginsAsync(user);
        Items =
        [
            .. logins.Select(l => schemes.Find(l.LoginProvider) is { } found && offered.Offers(l.LoginProvider)
                ? new LinkedAccount(l.LoginProvider, l.ProviderKey, found.Options.DisplayName ?? l.LoginProvider, found.Options.Type, true)
                : new LinkedAccount(l.LoginProvider, l.ProviderKey, l.ProviderDisplayName ?? l.LoginProvider, null, false)),
        ];
        Available =
        [
            .. offered.Schemes.Where(s => !logins.Any(l => string.Equals(l.LoginProvider, s, StringComparison.OrdinalIgnoreCase)))
                .Select(schemes.Find).OfType<EffectiveProvider>().Select(p => (p.Scheme, p.Options.DisplayName ?? p.Scheme, p.Options.Type)),
        ];
        return Page();
    }
}
