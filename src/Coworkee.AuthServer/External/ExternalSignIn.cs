using System.Security.Claims;
using Coworkee.AuthServer.Registration;
using Coworkee.Contracts.Configuration;
using Coworkee.Core.Results;
using Coworkee.Core.Security;
using Coworkee.Identity.Domain;
using Coworkee.Identity.Users.Fields;
using Coworkee.Infrastructure.Persistence;
using Coworkee.Settings;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using static Coworkee.AuthServer.AuthTexts;

namespace Coworkee.AuthServer.External;

/// <summary>
/// Finds the user of an external sign-in: by the linked login, else by a verified email (linking the login), else a new user when
/// registration allows the address. A new user who lacks what the registration asks for gets <see cref="CompletionRequired"/> and
/// is created by the completion step (the register page with <see cref="Prefill"/>).
/// </summary>
public sealed class ExternalSignIn(
    UserManager<User> users, CoworkeeDbContext db, ITenantDirectory tenants, ISettingProvider settings, AccountRegistration registration,
    ExternalSchemes schemes, IOptions<AuthServerOptions> options, IOptionsMonitor<RegistrationOptions> registrationOptions, UserFieldCatalog fields)
{
    public const string CompletionRequired = "external.completion_required";

    public async Task<Result<User>> FindOrCreateAsync(ExternalLoginInfo login, CancellationToken cancellationToken)
    {
        using var anyTenant = CurrentUserScope.Begin(new ImpersonatedUser(null, null));
        if (await users.FindByLoginAsync(login.LoginProvider, login.ProviderKey) is { } linked)
        {
            return Allowed(linked);
        }

        // the provider's type and trust come from the schemes in force
        await schemes.GetAsync(cancellationToken);
        // linking by address trusts the provider only when it vouches for the address or is configured as trusted
        if (Email(login) is not { Length: > 0 } email || !Verified(login))
        {
            return Error.Forbidden("external.email_unverified", T("The sign-in provider sent no verified email address."));
        }

        if (!Wildcards.Allows(options.Value.Login.AllowedEmails, email))
        {
            return Error.Forbidden("external.email_not_allowed", T("This email address may not sign in."));
        }

        var user = await users.FindByEmailAsync(email);
        if (user is { EmailConfirmed: false })
        {
            // someone may have registered the address without owning it; the owner confirms it before the accounts are joined
            return Error.Forbidden("external.local_unconfirmed", T("Confirm the email address of your account first, then sign in here again."));
        }

        if (user is null)
        {
            var created = await CreateAsync(login, email, cancellationToken);
            if (!created.IsSuccess)
            {
                return created;
            }

            user = created.Value;
        }

        if (await users.AddLoginAsync(user, new UserLoginInfo(login.LoginProvider, login.ProviderKey, login.ProviderDisplayName)) is { Succeeded: false } added)
        {
            return Error.Validation("Login", string.Join(" ", added.Errors.Select(e => e.Description)));
        }

        await db.SaveChangesAsync(cancellationToken);
        return Allowed(user);
    }

    /// <summary>What the provider tells about a new user, for the completion step.</summary>
    public RegistrationInput Prefill(ExternalLoginInfo login, string? returnUrl) => new()
    {
        Email = Email(login)!,
        FirstName = login.Principal.FindFirstValue(ClaimTypes.GivenName),
        LastName = login.Principal.FindFirstValue(ClaimTypes.Surname),
        External = new ExternalAccount(login.LoginProvider, login.ProviderKey, login.ProviderDisplayName),
        ReturnUrl = returnUrl,
    };

    // a provider not in force (unknown, switched off) vouches for nothing: no address, nothing verified
    private string? Email(ExternalLoginInfo login) =>
        schemes.Find(login.LoginProvider) is { } provider ? ExternalProviderPresets.Email(provider.Options.Type, login.Principal) : null;

    private bool Verified(ExternalLoginInfo login) =>
        schemes.Find(login.LoginProvider) is { } provider && (ExternalProviderPresets.EmailVerified(provider.Options.Type, login.Principal) || provider.Options.TrustEmail);

    private async Task<Result<User>> CreateAsync(ExternalLoginInfo login, string email, CancellationToken cancellationToken)
    {
        var policy = await RegistrationPolicy.LoadAsync(settings, cancellationToken);
        if (!options.Value.External.AutoProvision || !policy.Enabled || !Wildcards.Allows(registrationOptions.CurrentValue.AllowedEmails, email)
            || await tenants.GetSystemTenantIdAsync(cancellationToken) is not { } tenantId)
        {
            return Error.Forbidden("external.unknown_user", T("There is no account for {0}.", email));
        }

        var user = new User
        {
            TenantId = tenantId,
            UserName = email,
            Email = email,
            EmailConfirmed = true,
            FirstName = login.Principal.FindFirstValue(ClaimTypes.GivenName),
            LastName = login.Principal.FindFirstValue(ClaimTypes.Surname),
        };
        var registrationFields = await RegistrationFields.LoadAsync(fields, registrationOptions.CurrentValue, cancellationToken);
        if (AccountRegistration.NeedsCompletion(registrationOptions.CurrentValue, registrationFields, (await registration.SelectableRolesAsync(tenantId, cancellationToken)).Count > 0,
            Prefill(login, null)))
        {
            return Error.Forbidden(CompletionRequired, T("Complete your account first."));
        }

        using var actor = CurrentUserScope.Begin(new ImpersonatedUser(user.Id, tenantId));
        if (await registration.CreateAsync(user, null, policy) is { Succeeded: false } created)
        {
            return Error.Validation("User", string.Join(" ", created.Errors.Select(e => e.Description)));
        }

        await registration.AnnounceAsync(user, cancellationToken);
        return user;
    }

    private static Result<User> Allowed(User user) =>
        user.IsActive ? user : Error.Forbidden("external.inactive", T("This account is not active yet or was deactivated."));
}
