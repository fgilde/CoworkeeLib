using System.Globalization;
using System.Text.Json;
using Coworkee.Account.Captcha;
using Coworkee.Application.Auditing;
using Coworkee.Application.Localization;
using Coworkee.Application.Registration;
using Coworkee.AuthServer.External;
using Coworkee.AuthServer.Registration;
using Coworkee.Contracts.Auditing;
using Coworkee.Contracts.Configuration;
using Coworkee.Contracts.Identity;
using Coworkee.Core.Security;
using Coworkee.Identity.Domain;
using Coworkee.Identity.Users.Fields;
using Coworkee.Infrastructure.Persistence;
using Coworkee.Settings;
using FluentValidation;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Options;
using static Coworkee.AuthServer.AuthTexts;

namespace Coworkee.AuthServer.Pages.Account;

public sealed class RegisterModel(
    AccountRegistration registration, UserManager<User> users, SignInManager<User> signIn, ExternalSignIn external, CoworkeeDbContext db, ISettingProvider settings, SignInMethodResolver methods,
    ITenantDirectory tenants, IOptionsMonitor<RegistrationOptions> options, IDataProtectionProvider protection,
    IEnumerable<IRegistrationDocumentStore> stores, Storage.IVirusScanner virusScanner, CaptchaVerifier captcha, ISecurityLog securityLog,
    UserFieldCatalog fieldCatalog, UserFieldValidation fieldValidation, IEnumerable<ITextTranslator> translators) : PageModel
{
    private readonly ITimeLimitedDataProtector _protector = protection.CreateProtector("Coworkee.Registration").ToTimeLimitedDataProtector();
    private Guid _tenantId;

    [BindProperty]
    public RegistrationInput Input { get; set; } = new();

    [BindProperty]
    public string Step { get; set; } = RegistrationSteps.Account;

    [BindProperty]
    public string? State { get; set; }

    public RegistrationOptions Options { get; } = options.CurrentValue;

    /// <summary>The user fields the registration asks for.</summary>
    public RegistrationFields Fields { get; private set; } = new([], NameEntry.Separate);

    public IReadOnlyList<string> Steps { get; private set; } = [];

    public IReadOnlyList<Role> Roles { get; private set; } = [];

    public User? Registered { get; private set; }

    /// <summary>The captcha of the last step, null without one and for external sign-ups (the provider signed the visitor in).</summary>
    public CaptchaChallenge? Captcha { get; private set; }

    public List<string> Errors { get; } = [];

    public string ProtectedState => _protector.Protect(JsonSerializer.Serialize(Input), TimeSpan.FromHours(2));

    public async Task<IActionResult> OnGetAsync()
    {
        if (!await LoadAsync())
        {
            return NotFound();
        }

        Step = Steps[0];
        return Page();
    }

    /// <summary>A fresh proof-of-work puzzle for the last step when its puzzle has expired (auth.js); 404 for another captcha or none.</summary>
    public async Task<IActionResult> OnGetChallengeAsync()
    {
        if (!await LoadAsync() || Captcha?.ProofOfWork is not { } challenge)
        {
            return NotFound();
        }

        Response.Headers.CacheControl = "no-store";
        return new JsonResult(challenge);
    }

    /// <summary>The completion step of an external sign-up: takes the login over from the external cookie into the state.</summary>
    public async Task<IActionResult> OnGetExternalAsync(string? returnUrl)
    {
        var login = await signIn.GetExternalLoginInfoAsync();
        await HttpContext.SignOutAsync(IdentityConstants.ExternalScheme);
        if (login is null)
        {
            return RedirectToPage("Login", new { returnUrl });
        }

        // a provider switched off since the flow started: nothing is looked up, linked or created
        if (!await LoadAsync(login.LoginProvider))
        {
            return NotFound();
        }

        if ((await external.FindOrCreateAsync(login, HttpContext.RequestAborted)).Error?.Code != ExternalSignIn.CompletionRequired)
        {
            return RedirectToPage("Login", new { returnUrl });
        }

        Input = external.Prefill(login, returnUrl);
        Step = Steps[0];
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(string? nav)
    {
        var data = Restore() ?? new RegistrationInput();
        if (!await LoadAsync(data.External?.Provider))
        {
            return NotFound();
        }

        var index = Math.Max(0, Steps.ToList().IndexOf(Step));
        data.Apply(Steps[index], Input, Fields);
        (Input, Step) = (data, Steps[index]);
        ModelState.Clear();
        if (nav == "back")
        {
            Step = Steps[Math.Max(0, index - 1)];
            return Page();
        }

        // the last step's captcha first: nothing is checked, scanned or created for a form without a solved one
        if (index == Steps.Count - 1 && Input.External is null)
        {
            using var system = CurrentUserScope.Begin(new ImpersonatedUser(null, _tenantId));
            if (await AuthCaptcha.CheckAsync(captcha, securityLog, CaptchaUse.Registration, Captcha, HttpContext, SecurityActions.Registration, Input.Email, "registration") is { } refused)
            {
                Errors.Add(refused);
                return Page();
            }
        }

        if (await ValidateAsync(index == Steps.Count - 1 ? Steps : [Step]) is { } failed)
        {
            Step = failed;
            return Page();
        }

        if (index < Steps.Count - 1)
        {
            Step = Steps[index + 1];
            return Page();
        }

        return await RegisterAsync();
    }

    /// <summary>The asked fields of <paramref name="step"/>.</summary>
    public IReadOnlyList<UserFieldDefinition> FieldsOn(string step) => Fields.On(step, Input.External is not null);

    /// <summary>A text of the page or of the app (field labels, choices) in the request language.</summary>
    public string Text(string text) => AuthTexts.Find(text, CultureInfo.CurrentUICulture) ?? translators.Translate(text, CultureInfo.CurrentUICulture);

    /// <summary>A field's value for people, as the summary shows it.</summary>
    public string Display(UserFieldDefinition field, System.Text.Json.Nodes.JsonNode? value) => UserFieldValues.Display(field, value, CultureInfo.CurrentCulture, Text);

    /// <summary>A problem of the field rules in the request language, with the field's translated label.</summary>
    public string Message(UserFieldProblem problem)
    {
        var field = Fields.Fields.FirstOrDefault(f => f.Key == problem.Key);
        object[] arguments = [.. problem.Arguments];
        if (field is not null && arguments.Length > 0)
        {
            arguments[0] = UserFieldValues.PlainLabel(Text(field.Label));
        }

        return string.Format(CultureInfo.CurrentCulture, Text(problem.Message), arguments);
    }

    /// <summary>Loads the registration; false when it is closed or the way in is no sign-in method: the password, or the <paramref name="provider"/> of an external sign-up.</summary>
    private async Task<bool> LoadAsync(string? provider = null)
    {
        var external = provider is not null;
        var policy = await RegistrationPolicy.LoadAsync(settings, HttpContext.RequestAborted);
        var offered = await methods.ResolveAsync(HttpContext.RequestAborted);
        if (!policy.Enabled || (external ? !offered.Offers(provider!) : !offered.Password)
            || await tenants.GetSystemTenantIdAsync(HttpContext.RequestAborted) is not { } tenantId)
        {
            return false;
        }

        _tenantId = tenantId;
        Roles = await registration.SelectableRolesAsync(tenantId, HttpContext.RequestAborted);
        Fields = await RegistrationFields.LoadAsync(fieldCatalog, Options, HttpContext.RequestAborted);
        Steps = RegistrationSteps.For(Fields, Options, Roles.Count > 0, external);
        if (!external)
        {
            // the registration belongs to the system tenant: its own choice wins over the global one
            using var system = CurrentUserScope.Begin(new ImpersonatedUser(null, tenantId));
            Captcha = await captcha.GetChallengeAsync(CaptchaUse.Registration, HttpContext.RequestAborted);
        }

        return true;
    }

    private RegistrationInput? Restore()
    {
        try
        {
            return State is null ? null : JsonSerializer.Deserialize<RegistrationInput>(_protector.Unprotect(State));
        }
        catch (System.Security.Cryptography.CryptographicException)
        {
            return null;
        }
    }

    /// <summary>The first of <paramref name="steps"/> with errors, or null.</summary>
    private async Task<string?> ValidateAsync(IEnumerable<string> steps)
    {
        var validator = new RegistrationValidator(Options, [.. Roles.Select(r => r.Id)]);
        foreach (var step in steps)
        {
            var result = await validator.ValidateAsync(Input, o => o.IncludeRuleSets(step), HttpContext.RequestAborted);
            Errors.AddRange(result.Errors.Select(e => e.ErrorMessage));
            if (step == RegistrationSteps.Account && result.IsValid)
            {
                foreach (var check in users.PasswordValidators)
                {
                    Errors.AddRange((await check.ValidateAsync(users, new User(), Input.Password)).Errors.Select(e => e.Description));
                }
            }

            if (step is RegistrationSteps.Account or RegistrationSteps.Profile)
            {
                Errors.AddRange(Fields.Check(Input, step, Input.External is not null).Select(Message));
            }

            if (step == RegistrationSteps.Documents)
            {
                Errors.AddRange(RegistrationDocuments.Validate(Options.Documents, Request.Form.Files));
                if (Errors.Count == 0)
                {
                    Errors.AddRange(await RegistrationDocuments.ScanAsync(virusScanner, Options.Documents, Request.Form.Files, HttpContext.RequestAborted));
                }
            }

            if (Errors.Count > 0)
            {
                return step;
            }
        }

        return null;
    }

    private async Task<IActionResult> RegisterAsync()
    {
        var cancellationToken = HttpContext.RequestAborted;
        var login = Input.External;
        var user = new User
        {
            TenantId = _tenantId, UserName = Input.Email, Email = Input.Email, FirstName = Input.FirstName, LastName = Input.LastName, PhoneNumber = Input.PhoneNumber,
            Street = Input.Street, ZipCode = Input.ZipCode, City = Input.City, Country = Input.Country,
            EmailConfirmed = login is not null, // the provider verified the address
            Properties = await fieldValidation.ApplyAsync(null, Fields.Values(Input), UserFieldEditor.Registration, cancellationToken),
        };
        using var actor = CurrentUserScope.Begin(new ImpersonatedUser(user.Id, _tenantId));
        var created = await registration.CreateAsync(user, login is null ? Input.Password : null, await RegistrationPolicy.LoadAsync(settings, cancellationToken));
        if (created.Succeeded && login is not null)
        {
            created = await users.AddLoginAsync(user, new UserLoginInfo(login.Provider, login.Key, login.DisplayName));
        }

        if (!created.Succeeded)
        {
            Errors.AddRange(created.Errors.Select(e => e.Code is "DuplicateEmail" or "DuplicateUserName"
                ? T("This address cannot be used. If it is yours, try signing in or resetting the password.")
                : e.Description));
            return Page();
        }

        db.Set<IdentityUserRole<Guid>>().AddRange(Input.RoleIds.Select(id => new IdentityUserRole<Guid> { UserId = user.Id, RoleId = id }));
        if (Step == RegistrationSteps.Documents)
        {
            await RegistrationDocuments.SaveAsync(stores.Last(), user, Options.Documents, Request.Form.Files, cancellationToken);
        }

        await registration.AnnounceAsync(user, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        if (login is not null && user.IsActive)
        {
            AuthSessions.CredentialChecked(HttpContext);
            await signIn.SignInAsync(user, isPersistent: false, login.Provider);
            user.LastLoginAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync(cancellationToken);
            return LocalRedirect(Url.IsLocalUrl(Input.ReturnUrl) ? Input.ReturnUrl : "/");
        }

        Registered = user;
        return Page();
    }
}

/// <summary>What <c>_UserFields</c> renders: <paramref name="Fields"/> of the page, the first with autofocus when <paramref name="Autofocus"/>.</summary>
public sealed record UserFieldsView(RegisterModel Page, IReadOnlyList<UserFieldDefinition> Fields, bool Autofocus);
