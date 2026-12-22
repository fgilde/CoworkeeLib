using System.Collections.Immutable;
using System.Security.Claims;
using Coworkee.Account;
using Coworkee.Application.Authorization;
using Coworkee.Contracts.Configuration;
using Coworkee.Contracts.Identity;
using Coworkee.Core.Security;
using Coworkee.Identity;
using Coworkee.Identity.Domain;
using Coworkee.Identity.Users;
using Coworkee.Identity.Users.Fields;
using Coworkee.Infrastructure.Persistence;
using Microsoft.AspNetCore;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using OpenIddict.Abstractions;
using OpenIddict.Server.AspNetCore;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace Coworkee.AuthServer;

internal static class AuthEndpoints
{
    /// <summary>The consent page sends the user back to the authorization with this parameter when the user declined.</summary>
    public const string ConsentDenied = "consent_denied";

    /// <summary>"true" when the user belongs to the system organisation; the client shows the installation-wide pages only then.</summary>
    public const string SystemTenantClaim = "system_tenant";

    /// <summary>Property of an OpenIddict application (<see cref="AuthClientOptions.SystemAdministratorsOnly"/>): only administrators of the system organisation sign in there.</summary>
    internal const string SystemAdministratorsOnlyProperty = "coworkee_system_admins";

    /// <summary>Property of an OpenIddict application (<see cref="AuthClientOptions.Permission"/>): only users with this permission sign in there.</summary>
    internal const string PermissionProperty = "coworkee_permission";

    public static void Map(WebApplication app)
    {
        app.MapGet("/", () => Results.Redirect("/Account/Apps")).ExcludeFromDescription();
        app.MapGet(AuthAssets.BasePath + "/{file}", AuthAssets.Serve).ExcludeFromDescription();
        app.MapGet(AuthAssets.BasePath + "/fonts/{file}", AuthAssets.ServeFont).ExcludeFromDescription();
        app.MapGet(AuthAssets.BasePath + "/fonts/own/{file}", (string file, HttpContext context, SignInOwnFont fonts) => fonts.ServeAsync(file, context)).ExcludeFromDescription();
        app.MapGet("/Account/Language", ChooseLanguageAsync).ExcludeFromDescription();
        app.MapMethods("/connect/authorize", [HttpMethods.Get, HttpMethods.Post], (Delegate)AuthorizeAsync).ExcludeFromDescription();
        app.MapPost("/connect/token", TokenAsync).ExcludeFromDescription();
        app.MapMethods("/connect/endsession", [HttpMethods.Get, HttpMethods.Post], (Delegate)EndSessionAsync).ExcludeFromDescription();
        app.MapMethods("/connect/userinfo", [HttpMethods.Get, HttpMethods.Post], (Delegate)UserInfoAsync).ExcludeFromDescription();
    }

    private static async Task<IResult> AuthorizeAsync(
        HttpContext context, CoworkeeDbContext db, IOptions<AuthServerOptions> options, PasswordPolicy policy, UserFieldCatalog fields, TimeProvider clock)
    {
        var request = context.GetOpenIddictServerRequest() ?? throw new InvalidOperationException("No OpenID Connect request.");
        AuthBrandingProvider.RememberTheme(context, (string?)request.GetParameter(Contracts.Theming.SignInDesign.ThemeParameter));
        var cookie = await context.AuthenticateAsync(IdentityConstants.ApplicationScheme);
        // a client asking for a fresh sign-in (prompt=login, max_age) gets one; the return URL then carries the marker instead, or it would ask forever
        var fresh = request.HasPromptValue(PromptValues.Login) || request.MaxAge is not null;
        if (!cookie.Succeeded || request.HasPromptValue(PromptValues.Login)
            || (request.MaxAge is { } maxAge && (AuthSessions.AuthTimeOf(cookie) is not { } signedIn || clock.GetUtcNow() - signedIn > TimeSpan.FromSeconds(maxAge))))
        {
            return SignInFirst(context, fresh);
        }

        var user = await FindActiveAsync(db, Guid.Parse(cookie.Principal!.FindFirstValue(ClaimTypes.NameIdentifier)!));
        if (user is null)
        {
            return Results.Forbid(Error(Errors.AccessDenied, "The account is not active."), [OpenIddictServerAspNetCoreDefaults.AuthenticationScheme]);
        }

        // signed out everywhere or locked by an administrator after this browser signed in: the sign-in no longer counts
        var stampClaim = context.RequestServices.GetRequiredService<IOptions<IdentityOptions>>().Value.ClaimsIdentity.SecurityStampClaimType;
        var impersonating = AuthImpersonation.IsImpersonating(cookie.Principal);
        if (cookie.Principal.FindFirstValue(stampClaim) != user.SecurityStamp || (user.LockoutEnabled && user.LockoutEnd > clock.GetUtcNow())
            || (impersonating && !await AuthImpersonation.MayContinueAsync(context.RequestServices, cookie.Principal, user, context.RequestAborted)))
        {
            // an impersonation that may not go on ends with its tokens; the impersonator signs in again himself
            if (impersonating)
            {
                await AuthImpersonation.RevokeAsync(context.RequestServices, cookie.Principal, user.Id.ToString(), SessionOf(cookie), context.RequestAborted);
            }

            await context.SignOutAsync(IdentityConstants.ApplicationScheme);
            return SignInFirst(context, fresh);
        }

        // only the user himself chooses his new password
        if (!impersonating && await policy.RequiresChangeAsync(user, context.RequestAborted))
        {
            return Results.Redirect("/Account/ChangePasswordRequired?returnUrl=" + Uri.EscapeDataString(ReturnUrl(context)));
        }

        // a required consent in a version the user has not accepted (only he accepts; refreshes and impersonations go on until his next sign-in)
        if (!impersonating && UserFieldRules.PendingConsents((await fields.GetAsync(context.RequestAborted)).Active, UserFieldValues.Parse(user.Properties)).Count > 0)
        {
            return Results.Redirect("/Account/AcceptConsents?returnUrl=" + Uri.EscapeDataString(ReturnUrl(context)));
        }

        if (impersonating && !await AllowsImpersonationAsync(context, request))
        {
            return Results.Forbid(Error(Errors.AccessDenied, "This application cannot be used while signed in as another user."), [OpenIddictServerAspNetCoreDefaults.AuthenticationScheme]);
        }

        if (!await MaySignInAsync(context, request, user))
        {
            return Results.Forbid(Error(Errors.AccessDenied, "This account may not use this application."), [OpenIddictServerAspNetCoreDefaults.AuthenticationScheme]);
        }

        var (resources, refused) = await McpResourcesAsync(context, request, options.Value, [.. request.GetResources()]);
        if (refused is not null)
        {
            return refused;
        }

        var consent = await ConsentAsync(context, request, user, impersonating);
        if (consent.Result is { } result)
        {
            return result;
        }

        var sid = SessionOf(cookie);
        var principal = await CreatePrincipalAsync(context.RequestServices, user, request.GetScopes(), options.Value, sid, cookie.Principal,
            AuthSessions.AuthTimeOf(cookie)?.ToUnixTimeSeconds().ToString(System.Globalization.CultureInfo.InvariantCulture), resources);
        // a permanent consent is shared by every session of the user; otherwise the tokens hang on an authorization of this session
        principal.SetAuthorizationId(!impersonating && consent.AuthorizationId is { } granted ? granted
            : await AuthSessions.CreateAuthorizationAsync(context.RequestServices, request, principal, sid, clock.GetUtcNow(), impersonating));
        await AuthSessions.TouchAsync(context.RequestServices, sid, request.ClientId, context.RequestAborted);

        return Results.SignIn(principal, null, OpenIddictServerAspNetCoreDefaults.AuthenticationScheme);
    }

    internal static string? SessionOf(AuthenticateResult cookie) =>
        cookie.Properties?.Items.TryGetValue(OwnPassword.SessionItem, out var sid) == true ? sid : null;

    private static async Task<bool> AllowsImpersonationAsync(HttpContext context, OpenIddictRequest request)
    {
        var applications = context.RequestServices.GetRequiredService<IOpenIddictApplicationManager>();
        return await applications.FindByClientIdAsync(request.ClientId!, context.RequestAborted) is { } application
               && (await applications.GetPropertiesAsync(application, context.RequestAborted)).ContainsKey(AuthImpersonation.AllowedProperty);
    }

    private static async Task<bool> MaySignInAsync(HttpContext context, OpenIddictRequest request, User user)
    {
        var applications = context.RequestServices.GetRequiredService<IOpenIddictApplicationManager>();
        if (await applications.FindByClientIdAsync(request.ClientId!, context.RequestAborted) is not { } application)
        {
            return true;
        }

        // a client with both lets in only administrators of the system organisation who also hold the permission
        var properties = await applications.GetPropertiesAsync(application, context.RequestAborted);
        if (properties.ContainsKey(SystemAdministratorsOnlyProperty)
            && !await SystemAdmins.IsSystemAdminAsync(context.RequestServices, user.Id, user.TenantId, context.RequestAborted))
        {
            return false;
        }

        if (properties.TryGetValue(PermissionProperty, out var permission) && permission.GetString() is { Length: > 0 } name)
        {
            // the user's roles in his organisation, as the api reads them; a fresh scope, so nothing of the anonymous request is cached for him
            using var actor = CurrentUserScope.Begin(new ImpersonatedUser(user.Id, user.TenantId));
            await using var scope = context.RequestServices.CreateAsyncScope();
            // read from the database, not from this process's cache: a grant the api took away (another process; without Redis nothing tells this
            // one) counts at this sign-in or refresh already
            await scope.ServiceProvider.GetRequiredService<Coworkee.Identity.Permissions.PermissionCache>().InvalidateUserAsync(user.TenantId, user.Id, context.RequestAborted);
            return await scope.ServiceProvider.GetRequiredService<IPermissionChecker>().IsGrantedAsync(name, context.RequestAborted);
        }

        return true;
    }

    /// <summary>
    /// Clients with explicit consent need the user's permanent authorization for the requested scopes; the consent page records it.
    /// Someone signed in as the user never consents for him: without the user's own grant the answer is <c>consent_required</c>.
    /// </summary>
    private static async Task<(IResult? Result, string? AuthorizationId)> ConsentAsync(HttpContext context, OpenIddictRequest request, User user, bool impersonating)
    {
        var applications = context.RequestServices.GetRequiredService<IOpenIddictApplicationManager>();
        var application = await applications.FindByClientIdAsync(request.ClientId!, context.RequestAborted)
                          ?? throw new InvalidOperationException("The client is not known.");
        if (!await applications.HasConsentTypeAsync(application, ConsentTypes.Explicit, context.RequestAborted))
        {
            return (null, null);
        }

        var authorizations = context.RequestServices.GetRequiredService<IOpenIddictAuthorizationManager>();
        var granted = await authorizations.FindAsync(user.Id.ToString(), await applications.GetIdAsync(application, context.RequestAborted), Statuses.Valid,
            AuthorizationTypes.Permanent, request.GetScopes(), context.RequestAborted).FirstOrDefaultAsync(context.RequestAborted);
        if (granted is not null)
        {
            return (null, await authorizations.GetIdAsync(granted, context.RequestAborted));
        }

        if (impersonating || request.HasPromptValue(PromptValues.None) || request[ConsentDenied] is not null)
        {
            return (Results.Forbid(Error(Errors.ConsentRequired, "The user did not allow the application."), [OpenIddictServerAspNetCoreDefaults.AuthenticationScheme]), null);
        }

        return (Results.Redirect("/Account/Consent?returnUrl=" + Uri.EscapeDataString(ReturnUrl(context))), null);
    }

    private static async Task<IResult> TokenAsync(HttpContext context, CoworkeeDbContext db, IOptions<AuthServerOptions> options)
    {
        var request = context.GetOpenIddictServerRequest() ?? throw new InvalidOperationException("No OpenID Connect request.");
        if (request.IsClientCredentialsGrantType())
        {
            return Results.SignIn(await Clients.ServiceClient.CreatePrincipalAsync(context, request, options.Value), null, OpenIddictServerAspNetCoreDefaults.AuthenticationScheme);
        }

        if (!request.IsAuthorizationCodeGrantType() && !request.IsRefreshTokenGrantType())
        {
            return Results.Forbid(Error(Errors.UnsupportedGrantType, "The grant type is not supported."), [OpenIddictServerAspNetCoreDefaults.AuthenticationScheme]);
        }

        var result = await context.AuthenticateAsync(OpenIddictServerAspNetCoreDefaults.AuthenticationScheme);
        var user = Guid.TryParse(result.Principal?.GetClaim(Claims.Subject), out var userId) ? await FindActiveAsync(db, userId) : null;

        // a new security stamp (signed out everywhere, locked, new password) ends the refresh tokens issued before
        var stamp = result.Principal?.GetClaim(SessionStamp.ClaimType);
        var sid = result.Principal?.GetClaim(SessionStamp.SessionClaimType);
        if (user is null || (stamp is not null && !SessionStamp.IsCurrent(new UserStamp(user.SecurityStamp, user.KeptSession), stamp, sid))
            || await AuthSessions.IsEndedAsync(db, sid, context.RequestAborted))
        {
            return Results.Forbid(Error(Errors.InvalidGrant, "The account is no longer allowed to sign in."), [OpenIddictServerAspNetCoreDefaults.AuthenticationScheme]);
        }

        // tools for administrators of the system organisation or for a permission (their sign-in proxies refresh every few minutes): someone who lost the role or permission loses the tool
        if (request.IsRefreshTokenGrantType() && !await MaySignInAsync(context, request, user))
        {
            return Results.Forbid(Error(Errors.InvalidGrant, "The account is no longer allowed to use this application."), [OpenIddictServerAspNetCoreDefaults.AuthenticationScheme]);
        }

        if (AuthImpersonation.IsImpersonating(result.Principal)
            && (!await AllowsImpersonationAsync(context, request) || !await AuthImpersonation.MayContinueAsync(context.RequestServices, result.Principal!, user, context.RequestAborted)))
        {
            await AuthImpersonation.RevokeAsync(context.RequestServices, result.Principal!, user.Id.ToString(), sid, context.RequestAborted);
            return Results.Forbid(Error(Errors.InvalidGrant, "The account is no longer allowed to sign in."), [OpenIddictServerAspNetCoreDefaults.AuthenticationScheme]);
        }

        // the MCP server a code or refresh token was issued for stays its only audience; one no longer configured ends it
        // the MCP servers of the code or refresh token: what its scopes do not explain (an API scope's resource may be an address too)
        var ofScopes = (await ResourcesAsync(context.RequestServices, result.Principal!.GetScopes(), options.Value)).ToHashSet(StringComparer.Ordinal);
        var (resources, refused) = await McpResourcesAsync(context, request, options.Value, [.. result.Principal!.GetResources().Where(r => !ofScopes.Contains(r))]);
        if (refused is not null)
        {
            return refused;
        }

        await AuthSessions.TouchAsync(context.RequestServices, sid, null, context.RequestAborted);
        var principal = await CreatePrincipalAsync(context.RequestServices, user, result.Principal!.GetScopes(), options.Value, sid, result.Principal!,
            result.Principal!.GetClaim(Claims.AuthenticationTime), resources);
        if (result.Principal!.GetAuthorizationId() is { } authorizationId)
        {
            principal.SetAuthorizationId(authorizationId);
        }

        return Results.SignIn(principal, null, OpenIddictServerAspNetCoreDefaults.AuthenticationScheme);
    }

    // tools that read the user from here instead of the ID token (Grafana, Open WebUI); the access token carries the same claims, roles always as a list
    private static async Task<IResult> UserInfoAsync(HttpContext context)
    {
        var principal = (await context.AuthenticateAsync(OpenIddictServerAspNetCoreDefaults.AuthenticationScheme)).Principal;
        if (principal is null)
        {
            return Results.Challenge(authenticationSchemes: [OpenIddictServerAspNetCoreDefaults.AuthenticationScheme]);
        }

        return Results.Ok(new Dictionary<string, object?>
        {
            [Claims.Subject] = principal.GetClaim(Claims.Subject),
            [Claims.Email] = principal.GetClaim(Claims.Email),
            [Claims.Name] = principal.GetClaim(Claims.Name),
            [Claims.Role] = principal.GetClaims(Claims.Role),
            ["tenant"] = principal.GetClaim("tenant"),
        });
    }

    private static async Task<IResult> EndSessionAsync(HttpContext context)
    {
        var cookie = await context.AuthenticateAsync(IdentityConstants.ApplicationScheme);
        if (AuthImpersonation.IsImpersonating(cookie.Principal))
        {
            await AuthImpersonation.RevokeAsync(context.RequestServices, cookie.Principal!, cookie.Principal!.FindFirstValue(ClaimTypes.NameIdentifier)!, SessionOf(cookie), context.RequestAborted);
        }

        await AuthSessions.EndAsync(context.RequestServices, SessionOf(cookie), context.RequestAborted);
        await context.SignOutAsync(IdentityConstants.ApplicationScheme);
        await LogSignOutAsync(context, cookie);
        return Results.SignOut(new AuthenticationProperties { RedirectUri = "/" }, [OpenIddictServerAspNetCoreDefaults.AuthenticationScheme]);
    }

    /// <summary>A sign-out of a browser that was signed in; the user and who was signed in as him come from its cookie.</summary>
    internal static Task LogSignOutAsync(HttpContext context, AuthenticateResult cookie) =>
        cookie.Principal is { } principal && Guid.TryParse(principal.FindFirstValue(ClaimTypes.NameIdentifier), out var user)
            ? context.RequestServices.GetRequiredService<Application.Auditing.ISecurityLog>().WriteAsync(new Application.Auditing.SecurityLogEntry(
                Contracts.Auditing.SecurityActions.SignOut, user, ImpersonatorId: Guid.TryParse(principal.FindFirstValue(ImpersonationClaims.Impersonator), out var impersonator) ? impersonator : null))
            : Task.CompletedTask;

    private static IResult SignInFirst(HttpContext context, bool fresh) =>
        Results.Challenge(new AuthenticationProperties { RedirectUri = ReturnUrl(context, fresh) }, [IdentityConstants.ApplicationScheme]);

    /// <summary>
    /// The authorization request to come back to; for a fresh sign-in without <c>prompt</c> and <c>max_age</c> (the sign-in just happened)
    /// but with <see cref="AuthSessions.FreshSignInMarker"/>, which tells the sign-in page to ask an external provider for a fresh sign-in too.
    /// </summary>
    private static string ReturnUrl(HttpContext context, bool fresh = false)
    {
        var parameters = (context.Request.HasFormContentType ? context.Request.Form.ToList() : context.Request.Query.ToList())
            .Where(p => p.Key != ConsentDenied && !(fresh && p.Key is Parameters.Prompt or Parameters.MaxAge or AuthSessions.FreshSignInMarker));
        if (fresh)
        {
            parameters = parameters.Append(new(AuthSessions.FreshSignInMarker, "1"));
        }

        return context.Request.PathBase + context.Request.Path + QueryString.Create(parameters);
    }

    private static async Task<User?> FindActiveAsync(CoworkeeDbContext db, Guid userId)
    {
        using var actor = CurrentUserScope.Begin(new ImpersonatedUser(null, null));
        return await db.Set<User>().AsNoTracking().SingleOrDefaultAsync(u => u.Id == userId && u.IsActive);
    }

    /// <summary>
    /// The MCP servers (RFC 8707 resources) a token is for: those requested (OpenIddict took only <see cref="AuthServerOptions.McpResources"/>), for an MCP client
    /// (<see cref="Clients.McpClients"/>: the seeded one and every self-registered one) without one every configured MCP server; null for any other client
    /// that names none, whose audiences come from its scopes (a client made by hand that omits <c>resource</c> gets an API token). An MCP client never gets
    /// the API's audience: without a configured MCP server it gets nothing, and a self-registered one nothing while registration is off.
    /// </summary>
    private static async Task<(IReadOnlyList<string>? Resources, IResult? Refused)> McpResourcesAsync(
        HttpContext context, OpenIddictRequest request, AuthServerOptions options, IReadOnlyList<string> requested)
    {
        var applications = context.RequestServices.GetRequiredService<IOpenIddictApplicationManager>();
        var application = await applications.FindByClientIdAsync(request.ClientId!, context.RequestAborted);
        var mcp = application is not null && await Clients.McpClients.IsMcpAsync(applications, application, options, context.RequestAborted);
        if (application is not null && Clients.McpClients.IsSelfRegistered(await applications.GetPropertiesAsync(application, context.RequestAborted))
            && !await Clients.DynamicRegistration.IsOnAsync(context.RequestServices, context.RequestAborted))
        {
            return (null, Results.Forbid(Error(request.GrantType is not null ? Errors.InvalidGrant : Errors.AccessDenied, "Self-registered applications are switched off."),
                [OpenIddictServerAspNetCoreDefaults.AuthenticationScheme]));
        }

        var resources = requested.Where(options.McpResources.Contains).Distinct(StringComparer.Ordinal).ToList();
        // an MCP client asking without a resource gets every MCP server of the app (at the authorization; a code or refresh token of it always has one)
        if (resources.Count == 0 && requested.Count == 0 && mcp && request.GrantType is null)
        {
            resources = [.. options.McpResources];
        }

        if (resources.Count == 0 && (mcp || requested.Count > 0))
        {
            return (null, Results.Forbid(Error(request.GrantType is not null ? Errors.InvalidGrant : Errors.InvalidTarget, "No MCP server of this app is configured for the token."),
                [OpenIddictServerAspNetCoreDefaults.AuthenticationScheme]));
        }

        return (resources.Count > 0 ? resources : null, null);
    }

    /// <summary>The token principal of <paramref name="user"/>; an impersonation of the sign-in or the refreshed token (<paramref name="source"/>) carries over.</summary>
    private static async Task<ClaimsPrincipal> CreatePrincipalAsync(
        IServiceProvider services, User user, ImmutableArray<string> scopes, AuthServerOptions options, string? sid, ClaimsPrincipal source, string? authTime,
        IReadOnlyList<string>? resources = null)
    {
        var db = services.GetRequiredService<CoworkeeDbContext>();
        List<string> roles;
        using (CurrentUserScope.Begin(new ImpersonatedUser(null, null)))
        {
            roles = await (from userRole in db.Set<IdentityUserRole<Guid>>()
                           join role in db.Set<Role>() on userRole.RoleId equals role.Id
                           where userRole.UserId == user.Id
                           select role.Name!).ToListAsync();
        }

        var identity = new ClaimsIdentity(TokenValidationParameters.DefaultAuthenticationType, Claims.Name, Claims.Role);
        identity.SetClaim(Claims.Subject, user.Id.ToString())
            .SetClaim(Claims.Email, user.Email)
            .SetClaim(Claims.Name, DisplayName(user))
            .SetClaim("tenant", user.TenantId.ToString())
            .SetClaim(SessionStamp.ClaimType, SessionStamp.Hash(user.SecurityStamp))
            .SetClaim(SessionStamp.SessionClaimType, sid)
            .SetClaim(SystemTenantClaim, await services.GetRequiredService<ITenantDirectory>().IsSystemTenantAsync(user.TenantId, CancellationToken.None) ? "true" : "false")
            .SetClaims(Claims.Role, [.. roles])
            .SetClaim(ImpersonationClaims.Impersonator, source.GetClaim(ImpersonationClaims.Impersonator))
            .SetClaim(ImpersonationClaims.ImpersonatorName, source.GetClaim(ImpersonationClaims.ImpersonatorName))
            .SetClaim(ImpersonationClaims.ImpersonatorStamp, source.GetClaim(ImpersonationClaims.ImpersonatorStamp))
            .SetClaim(ImpersonationClaims.Started, source.GetClaim(ImpersonationClaims.Started));
        // when the user signed in interactively: a refresh or a new authorization of the same sign-in keeps it (step-up checks read it)
        if (authTime is not null)
        {
            identity.AddClaim(new Claim(Claims.AuthenticationTime, authTime, ClaimValueTypes.Integer64));
        }

        foreach (var (claim, value) in await FieldClaimsAsync(services, user))
        {
            identity.SetClaim(claim, value);
        }

        identity.SetScopes(scopes);
        // a token for an MCP server is for it alone: the API takes such a token on the MCP route only
        identity.SetResources(resources ?? await ResourcesAsync(services, scopes, options));
        // the session id goes into the ID token as well: clients follow their own session's realtime topic with it
        identity.SetDestinations(claim => claim.Type is SessionStamp.ClaimType or ImpersonationClaims.ImpersonatorStamp or ImpersonationClaims.Started
            ? [Destinations.AccessToken]
            : [Destinations.AccessToken, Destinations.IdentityToken]);
        return new ClaimsPrincipal(identity);
    }

    /// <summary>
    /// The claims of the user fields that name one: text as it is, numbers invariant, yes/no as true/false, a consent true when accepted in its current
    /// version; built-ins read their column. Empty values add no claim.
    /// </summary>
    private static async Task<List<(string Claim, string Value)>> FieldClaimsAsync(IServiceProvider services, User user)
    {
        var values = UserFieldValidation.WithBuiltIns(UserFieldValidation.BuiltIns(user), UserFieldValues.Parse(user.Properties));
        var claims = new List<(string, string)>();
        foreach (var field in (await services.GetRequiredService<UserFieldCatalog>().GetAsync(CancellationToken.None)).Active.Where(f => f.Claim is { Length: > 0 }))
        {
            var value = values[field.Key];
            var text = value is null ? null
                : field.Type == UserFieldType.Consent ? UserFieldValues.Consent(value) is { Accepted: true } consent && consent.Version >= field.Version ? "true" : "false"
                : UserFieldValues.ToText(field, value);
            if (!string.IsNullOrWhiteSpace(text))
            {
                claims.Add((field.Claim!, text));
            }
        }

        return claims;
    }

    internal static string DisplayName(User user) =>
        string.Join(' ', new[] { user.FirstName, user.LastName }.Where(n => !string.IsNullOrWhiteSpace(n))) is { Length: > 0 } name ? name : user.Email!;

    /// <summary>The audiences of the access token: the resources of the API scopes from the configuration and of the stored scopes.</summary>
    internal static async Task<IEnumerable<string>> ResourcesAsync(IServiceProvider services, ImmutableArray<string> scopes, AuthServerOptions options)
    {
        var stored = await services.GetRequiredService<IOpenIddictScopeManager>()
            .ListResourcesAsync([.. scopes.Where(s => !options.ApiScopes.ContainsKey(s))]).ToListAsync();
        return scopes.Where(options.ApiScopes.ContainsKey).Select(s => options.ApiScopes[s]).Concat(stored).Distinct(StringComparer.Ordinal);
    }

    private static AuthenticationProperties Error(string error, string description) => new(new Dictionary<string, string?>
    {
        [OpenIddictServerAspNetCoreConstants.Properties.Error] = error,
        [OpenIddictServerAspNetCoreConstants.Properties.ErrorDescription] = description,
    });

    /// <summary>
    /// The language switch of the account pages: keeps an offered <paramref name="culture"/> for a year in the culture cookie (formats stay English, as
    /// for every request) and goes back to the local <paramref name="returnUrl"/>, else to the sign-in; an unknown culture changes nothing.
    /// </summary>
    private static async Task<IResult> ChooseLanguageAsync(HttpContext context, SignInLanguages languages, string? culture, string? returnUrl)
    {
        if (culture is not null && (await languages.GetAsync(context.RequestAborted)).FirstOrDefault(l => string.Equals(l.Culture, culture, StringComparison.OrdinalIgnoreCase)) is { } chosen)
        {
            context.Response.Cookies.Append(Microsoft.AspNetCore.Localization.CookieRequestCultureProvider.DefaultCookieName,
                Microsoft.AspNetCore.Localization.CookieRequestCultureProvider.MakeCookieValue(new Microsoft.AspNetCore.Localization.RequestCulture("en", chosen.Culture)),
                new CookieOptions { MaxAge = TimeSpan.FromDays(365), SameSite = SameSiteMode.Lax, Secure = context.Request.IsHttps, IsEssential = true, Path = "/" });
        }

        return Results.Redirect(IsLocalPath(returnUrl) ? returnUrl! : "/Account/Login");
    }

    // a path of this site: not //host or /\host, which browsers read as another host, and nothing that breaks the header
    private static bool IsLocalPath(string? url) =>
        url is ['/', ..] && (url.Length == 1 || url[1] is not ('/' or '\\')) && !url.Any(char.IsControl);
}
