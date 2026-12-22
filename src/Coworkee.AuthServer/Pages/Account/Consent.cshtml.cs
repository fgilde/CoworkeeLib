using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.WebUtilities;
using OpenIddict.Abstractions;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace Coworkee.AuthServer.Pages.Account;

/// <summary>Asks the user before a client with explicit consent gets tokens; allowing records a permanent authorization.</summary>
[Authorize(AuthenticationSchemes = "Identity.Application")]
public sealed class ConsentModel(
    IOpenIddictApplicationManager applications, IOpenIddictAuthorizationManager authorizations, IOpenIddictScopeManager scopes,
    Microsoft.Extensions.Options.IOptions<Contracts.Configuration.AuthServerOptions> options) : PageModel
{
    [BindProperty(SupportsGet = true)]
    public string? ReturnUrl { get; set; }

    public string ApplicationName { get; private set; } = string.Empty;

    public IReadOnlyList<string> Scopes { get; private set; } = [];

    /// <summary>The API scopes among <see cref="Scopes"/>: the whole API as the user, worded so on the page rather than by their technical name.</summary>
    public IReadOnlySet<string> ApiScopes { get; private set; } = new HashSet<string>();

    /// <summary>A self-registered client that returns to this computer (a loopback redirect URI): any local program may have registered it.</summary>
    public bool Local { get; private set; }

    /// <summary>
    /// The hosts the answers return to, for a client that registered itself (RFC 7591), from its stored redirect URIs: its name is its own claim, the addresses are not.
    /// </summary>
    public string? RegisteredItself { get; private set; }

    /// <summary>The app's name when the client gets tokens for the MCP server (the seeded MCP client, a self-registered one, or one naming the MCP server).</summary>
    public string? McpOf { get; private set; }

    public string AppName { get; private set; } = string.Empty;

    public async Task<IActionResult> OnGetAsync()
    {
        if (await RequestAsync() is not { } request)
        {
            return BadRequest();
        }

        ApplicationName = await applications.GetLocalizedDisplayNameAsync(request.Application) ?? request.ClientId;
        if (Clients.McpClients.IsSelfRegistered(await applications.GetPropertiesAsync(request.Application)))
        {
            var redirects = await applications.GetRedirectUrisAsync(request.Application);
            RegisteredItself = string.Join(", ", redirects
                .Select(u => Uri.TryCreate(u, UriKind.Absolute, out var uri) ? uri.Authority : u).Distinct(StringComparer.OrdinalIgnoreCase));
            Local = redirects.Any(u => Uri.TryCreate(u, UriKind.Absolute, out var uri) && uri.IsLoopback);
        }

        if (request.Resource || await Clients.McpClients.IsMcpAsync(applications, request.Application, options.Value, HttpContext.RequestAborted))
        {
            McpOf = options.Value.DisplayName;
        }

        var names = new List<string>();
        var api = new HashSet<string>(StringComparer.Ordinal);
        foreach (var name in request.Scopes)
        {
            var display = await scopes.FindByNameAsync(name) is { } scope ? await scopes.GetLocalizedDisplayNameAsync(scope) ?? name : name;
            names.Add(display);
            if (options.Value.ApiScopes.ContainsKey(name))
            {
                api.Add(display);
            }
        }

        (Scopes, ApiScopes) = (names, api);
        AppName = options.Value.DisplayName;
        return Page();
    }

    public async Task<IActionResult> OnPostAllowAsync()
    {
        if (await RequestAsync() is not { } request)
        {
            return BadRequest();
        }

        var subject = User.FindFirstValue(ClaimTypes.NameIdentifier)!;
        var identity = new ClaimsIdentity("Consent");
        identity.SetClaim(Claims.Subject, subject);
        await authorizations.CreateAsync(new ClaimsPrincipal(identity), subject, (await applications.GetIdAsync(request.Application))!,
            AuthorizationTypes.Permanent, [.. request.Scopes]);
        return LocalRedirect(ReturnUrl!);
    }

    public async Task<IActionResult> OnPostDenyAsync() =>
        await RequestAsync() is null ? BadRequest() : LocalRedirect(QueryHelpers.AddQueryString(ReturnUrl!, AuthEndpoints.ConsentDenied, "1"));

    private async Task<(object Application, string ClientId, string[] Scopes, bool Resource)?> RequestAsync()
    {
        if (ReturnUrl is null || !Url.IsLocalUrl(ReturnUrl) || !ReturnUrl.StartsWith("/connect/authorize?", StringComparison.Ordinal))
        {
            return null;
        }

        var query = QueryHelpers.ParseQuery(ReturnUrl[ReturnUrl.IndexOf('?', StringComparison.Ordinal)..]);
        var clientId = query[Parameters.ClientId].ToString();
        return clientId.Length > 0 && await applications.FindByClientIdAsync(clientId) is { } application
            ? (application, clientId, query[Parameters.Scope].ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries), query.ContainsKey(Parameters.Resource))
            : null;
    }

}
