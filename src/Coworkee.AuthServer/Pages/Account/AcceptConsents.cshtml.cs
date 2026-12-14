using Coworkee.Application.Localization;
using Coworkee.AuthServer.Registration;
using Coworkee.Contracts.Identity;
using Coworkee.Core.Security;
using Coworkee.Identity.Domain;
using Coworkee.Identity.Users.Fields;
using Coworkee.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Coworkee.AuthServer.Pages.Account;

/// <summary>
/// After the sign-in and before the app gets tokens: a required consent the user has not accepted in its current version (a raised version, a new
/// consent). He accepts or signs out; nothing is pending any more and the page sends him on.
/// </summary>
[Authorize(AuthenticationSchemes = "Identity.Application")]
public sealed class AcceptConsentsModel(
    UserManager<User> users, CoworkeeDbContext db, UserFieldCatalog catalog, UserFieldValidation validation, IEnumerable<ITextTranslator> translators) : PageModel
{
    [BindProperty(SupportsGet = true)]
    public string? ReturnUrl { get; set; }

    /// <summary>The keys of the ticked consents.</summary>
    [BindProperty]
    public List<string> Accepted { get; set; } = [];

    public IReadOnlyList<UserFieldDefinition> Pending { get; private set; } = [];

    public IReadOnlyList<string> Errors { get; private set; } = [];

    public string Text(string text) => FieldTexts.Text(translators, text);

    public async Task<IActionResult> OnGetAsync()
    {
        Response.Headers.CacheControl = "no-store";
        using var actor = CurrentUserScope.Begin(new ImpersonatedUser(null, null));
        if (await users.GetUserAsync(User) is not { } user)
        {
            return Challenge();
        }

        Pending = UserFieldRules.PendingConsents((await catalog.GetAsync(HttpContext.RequestAborted)).Active, UserFieldValues.Parse(user.Properties));
        return Pending.Count == 0 ? Continue() : Page();
    }

    public async Task<IActionResult> OnPostAsync()
    {
        Response.Headers.CacheControl = "no-store";
        using var actor = CurrentUserScope.Begin(new ImpersonatedUser(null, null));
        if (await users.GetUserAsync(User) is not { } user)
        {
            return Challenge();
        }

        var fields = (await catalog.GetAsync(HttpContext.RequestAborted)).Active;
        var stored = UserFieldValues.Parse(user.Properties);
        Pending = UserFieldRules.PendingConsents(fields, stored);
        if (Pending.Count == 0)
        {
            return Continue();
        }

        // exactly the pending consents: nothing else is changed from here
        var answers = new System.Text.Json.Nodes.JsonObject();
        foreach (var field in Pending)
        {
            answers[field.Key] = Accepted.Contains(field.Key);
        }

        var problems = UserFieldRules.Check(fields, answers, stored, UserFieldEditor.Self);
        if (problems.Count > 0)
        {
            Errors = [.. problems.Select(p => FieldTexts.Message(translators, fields, p))];
            return Page();
        }

        using (CurrentUserScope.Begin(new ImpersonatedUser(user.Id, user.TenantId)))
        {
            user.Properties = await validation.ApplyAsync(user.Properties, answers, UserFieldEditor.Self, HttpContext.RequestAborted);
            await db.SaveChangesAsync(HttpContext.RequestAborted);
        }

        return Continue();
    }

    // only back into this app: an address from elsewhere sends to the start page
    private LocalRedirectResult Continue() => LocalRedirect(Url.IsLocalUrl(ReturnUrl) ? ReturnUrl : "/");
}
