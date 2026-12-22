using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Coworkee.AspNetCore.RateLimiting;
using Coworkee.Contracts.Configuration;
using Coworkee.Contracts.Identity;
using Microsoft.AspNetCore;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OpenIddict.Abstractions;
using OpenIddict.Server;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace Coworkee.AuthServer.Clients;

/// <summary>
/// OAuth dynamic client registration (RFC 7591) for MCP clients such as ChatGPT and Claude: on when the app allows it (<see cref="DynamicClientRegistrationOptions"/>)
/// and the administrators leave <see cref="ClientSettings.DynamicRegistration"/> on. Only public clients with PKCE, the authorization code and refresh token grants,
/// the standard and the API scopes, and redirect URIs of the allowlist or a loopback address. A registered client asks the user's consent like any explicit client;
/// it is marked (<see cref="Property"/>), listed and deletable on the Applications page, and removed by the retention when unused (<see cref="DynamicClientRetention"/>).
/// </summary>
internal static class DynamicRegistration
{
    public const string Path = "/connect/register";

    internal const string Property = "coworkee_registration";

    /// <summary>The largest registration request read: a few redirect URIs and a name.</summary>
    public const int MaxBodyBytes = 16 * 1024;

    public const int MaxRedirectUris = 10;

    // RFC 7591 3.2.2
    private const string InvalidRedirectUri = "invalid_redirect_uri";
    private const string InvalidClientMetadata = "invalid_client_metadata";

    public const int MaxNameLength = 100;

    private static readonly string[] StandardScopes = [Scopes.OpenId, Scopes.Profile, Scopes.Email, Scopes.OfflineAccess];

    private static readonly string[] AllowedGrants = [GrantTypes.AuthorizationCode, GrantTypes.RefreshToken];

    public static void Map(WebApplication app) =>
        app.MapPost(Path, RegisterAsync).AllowAnonymous().ExcludeFromDescription()
            .RequireCoworkeeRateLimit(CoworkeeRateLimitOptions.ClientRegistration)
            .WithMetadata(new Microsoft.AspNetCore.Mvc.RequestSizeLimitAttribute(MaxBodyBytes));

    public static async Task<bool> IsOnAsync(IServiceProvider services, CancellationToken cancellationToken) =>
        services.GetRequiredService<IOptions<AuthServerOptions>>().Value.DynamicRegistration.Enabled
        && await services.GetRequiredService<Settings.ISettingProvider>().GetAsync<bool>(ClientSettings.DynamicRegistration, cancellationToken);

    /// <summary>Names the endpoint in both discovery documents while registration is on, and <c>none</c> among the token endpoint's methods: public clients send no secret.</summary>
    public static async ValueTask AdvertiseAsync(OpenIddictServerEvents.HandleConfigurationRequestContext context)
    {
        context.TokenEndpointAuthenticationMethods.Add(ClientAuthenticationMethods.None);
        // next to the token endpoint (/connect/token), so behind the same host and path base
        if (context.TokenEndpoint is not null && context.Transaction.GetHttpRequest()?.HttpContext is { } http && await IsOnAsync(http.RequestServices, http.RequestAborted))
        {
            context.Metadata["registration_endpoint"] = new Uri(context.TokenEndpoint, Path[(Path.LastIndexOf('/') + 1)..]).AbsoluteUri;
        }
    }

    internal static ClientRegistrationDto? Read(ImmutableDictionary<string, JsonElement> properties) =>
        properties.TryGetValue(Property, out var value) ? value.Deserialize<ClientRegistrationDto>(JsonSerializerOptions.Web) : null;

    /// <summary>The same from the stored column (a JSON object of the properties).</summary>
    internal static ClientRegistrationDto? Read(string? properties) =>
        properties is null ? null
            : JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(properties) is { } all && all.TryGetValue(Property, out var value)
                ? value.Deserialize<ClientRegistrationDto>(JsonSerializerOptions.Web) : null;

    /// <summary>
    /// Self-registered clients are named <c>dcr_</c> and a version 7 GUID of their registration: the prefix is the cheap count of
    /// <see cref="DynamicClientRegistrationOptions.MaxClients"/>, and the ids sort by age, so the database compares ages without reading the properties.
    /// </summary>
    internal const string ClientIdPrefix = "dcr_";

    internal static string NewClientId(DateTimeOffset at) => ClientIdPrefix + Guid.CreateVersion7(at).ToString("N");

    /// <summary>The ids of the clients registered before <paramref name="at"/> sort below this one (the 48 bits of milliseconds that start a version 7 GUID).</summary>
    internal static string IdAt(DateTimeOffset at) => NewClientId(at)[..(ClientIdPrefix.Length + 12)];

    // what an administrator changed is his (UpdateClient sets Adopted): the properties as the store writes them, compact JSON
    private const string AdoptedMarker = "\"adopted\":true";

    /// <summary>The self-registered clients no administrator adopted.</summary>
    internal static IQueryable<OpenIddict.EntityFrameworkCore.Models.OpenIddictEntityFrameworkCoreApplication<Guid>> NotAdopted(Infrastructure.Persistence.CoworkeeDbContext db) =>
        db.Set<OpenIddict.EntityFrameworkCore.Models.OpenIddictEntityFrameworkCoreApplication<Guid>>()
            .Where(a => a.ClientId!.StartsWith(ClientIdPrefix) && (a.Properties == null || !a.Properties.Contains(AdoptedMarker)));

    /// <summary>Deletes through the manager, which takes authorizations and tokens along and tells the Applications page.</summary>
    internal static async Task<int> DeleteAsync(IOpenIddictApplicationManager applications, IEnumerable<Guid> ids, CancellationToken cancellationToken)
    {
        var deleted = 0;
        foreach (var id in ids)
        {
            if (await applications.FindByIdAsync(id.ToString(), cancellationToken) is { } application)
            {
                await applications.DeleteAsync(application, cancellationToken);
                deleted++;
            }
        }

        return deleted;
    }

    private static async Task<IResult> RegisterAsync(HttpContext context, IOpenIddictApplicationManager applications, IOptions<AuthServerOptions> options, TimeProvider clock)
    {
        var cancellationToken = context.RequestAborted;
        if (!await IsOnAsync(context.RequestServices, cancellationToken))
        {
            return Results.NotFound();
        }

        RegistrationRequest? request;
        try
        {
            request = context.Request.HasJsonContentType() ? await context.Request.ReadFromJsonAsync<RegistrationRequest>(cancellationToken) : null;
        }
        catch (JsonException)
        {
            request = null;
        }

        if (request is null)
        {
            return Refuse(InvalidClientMetadata, "Send the client metadata as a JSON object.");
        }

        if (request.RedirectUris is not { Length: > 0 and <= MaxRedirectUris } redirects)
        {
            return Refuse(InvalidRedirectUri, $"Name between 1 and {MaxRedirectUris} redirect URIs.");
        }

        var registration = options.Value.DynamicRegistration;
        if (redirects.FirstOrDefault(r => !IsAllowed(r, registration)) is { } refused)
        {
            return Refuse(InvalidRedirectUri, $"The redirect URI '{Clip(refused)}' is not allowed here.");
        }

        if (request.TokenEndpointAuthMethod is { } method && method != ClientAuthenticationMethods.None)
        {
            return Refuse(InvalidClientMetadata, "Only public clients register here: token_endpoint_auth_method must be none.");
        }

        if (request.GrantTypes?.FirstOrDefault(g => !AllowedGrants.Contains(g)) is { } grant)
        {
            return Refuse(InvalidClientMetadata, $"The grant type '{Clip(grant)}' is not allowed; only authorization_code and refresh_token.");
        }

        if (request.ResponseTypes?.FirstOrDefault(r => r != ResponseTypes.Code) is { } responseType)
        {
            return Refuse(InvalidClientMetadata, $"The response type '{Clip(responseType)}' is not allowed; only code.");
        }

        string[] allowedScopes = [.. StandardScopes, .. AuthClientSeeder.McpScopes(options.Value.McpClient, options.Value)];
        var scopes = request.Scope is { Length: > 0 } scope ? scope.Split(' ', StringSplitOptions.RemoveEmptyEntries).Distinct(StringComparer.Ordinal).ToArray() : allowedScopes;
        if (scopes.FirstOrDefault(s => !allowedScopes.Contains(s)) is { } unknown)
        {
            return Refuse(InvalidClientMetadata, $"The scope '{Clip(unknown)}' is not allowed here.");
        }

        var now = clock.GetUtcNow();
        var db = context.RequestServices.GetRequiredService<Infrastructure.Persistence.CoworkeeDbContext>();
        var neverUsed = NotAdopted(db).Where(a => !a.Authorizations.Any() && !a.Tokens.Any()).OrderBy(a => a.ClientId);
        // connections nobody finished go after a day (a few per registration, the rest with the next ones)
        var stale = IdAt(now - registration.UnusedFor);
        await DeleteAsync(applications, await neverUsed.Where(a => string.Compare(a.ClientId, stale) < 0).Select(a => a.Id).Take(20).ToListAsync(cancellationToken),
            cancellationToken);

        // ponytail: count then create, not atomic; parallel registrations at the limit may pass it by a few
        if (await db.Set<OpenIddict.EntityFrameworkCore.Models.OpenIddictEntityFrameworkCoreApplication<Guid>>()
                .CountAsync(a => a.ClientId!.StartsWith(ClientIdPrefix), cancellationToken) >= registration.MaxClients)
        {
            // the oldest one nobody used makes room; 503 only while every one is in use
            if (await DeleteAsync(applications, await neverUsed.Select(a => a.Id).Take(1).ToListAsync(cancellationToken), cancellationToken) == 0)
            {
                return Results.Json(new RegistrationError("temporarily_unavailable", "This server holds as many self-registered applications as it allows; try again later."),
                    statusCode: StatusCodes.Status503ServiceUnavailable);
            }
        }

        var descriptor = new OpenIddictApplicationDescriptor
        {
            ClientId = NewClientId(now),
            DisplayName = Name(request.ClientName),
            ClientType = ClientTypes.Public,
            // anyone may register: the user confirms the client by name and address before it acts as him
            ConsentType = ConsentTypes.Explicit,
            Permissions =
            {
                Permissions.Endpoints.Authorization,
                Permissions.Endpoints.Token,
                Permissions.GrantTypes.AuthorizationCode,
                Permissions.GrantTypes.RefreshToken,
                Permissions.ResponseTypes.Code,
            },
            Requirements = { Requirements.Features.ProofKeyForCodeExchange },
        };
        foreach (var name in scopes.Where(s => s is not Scopes.OpenId and not Scopes.OfflineAccess))
        {
            descriptor.Permissions.Add(Permissions.Prefixes.Scope + name);
        }

        foreach (var uri in redirects)
        {
            descriptor.RedirectUris.Add(new Uri(uri));
        }

        var origin = string.Join(", ", descriptor.RedirectUris.Select(u => u.Authority).Distinct(StringComparer.OrdinalIgnoreCase));
        descriptor.Properties[Property] = JsonSerializer.SerializeToElement(new ClientRegistrationDto(now, origin), JsonSerializerOptions.Web);
        await applications.CreateAsync(descriptor, cancellationToken);
        return Results.Json(new RegistrationResponse(
            descriptor.ClientId, now.ToUnixTimeSeconds(), descriptor.DisplayName!, redirects, AllowedGrants, [ResponseTypes.Code], ClientAuthenticationMethods.None,
            string.Join(' ', scopes)), statusCode: StatusCodes.Status201Created);
    }

    /// <summary>
    /// An entry of the allowlist, the same string exactly (no normalization: case, default ports and escapes count), or a loopback address over http on
    /// any port (RFC 8252 7.3); never a fragment, user info, or a path with dot segments, backslashes or escapes.
    /// </summary>
    internal static bool IsAllowed(string? redirectUri, DynamicClientRegistrationOptions options)
    {
        if (!Uri.TryCreate(redirectUri, UriKind.Absolute, out var uri) || uri.Fragment.Length > 0 || uri.UserInfo.Length > 0 || !IsPlainPath(redirectUri))
        {
            return false;
        }

        var allowed = options.RedirectUris is { Count: > 0 } configured ? configured : [.. McpClientOptions.DefaultRedirectUris];
        return allowed.Contains(redirectUri, StringComparer.Ordinal)
            || (options.AllowLoopback && uri.Scheme == Uri.UriSchemeHttp && redirectUri.StartsWith("http://", StringComparison.Ordinal)
                && uri.IsLoopback && uri.Host is "localhost" or "127.0.0.1" or "[::1]");
    }

    // the path as sent, before the Uri class resolves it: no "." or ".." segment, backslash or percent escape
    private static bool IsPlainPath(string uri)
    {
        var start = uri.IndexOf('/', uri.IndexOf("://", StringComparison.Ordinal) + 3);
        var path = start < 0 ? string.Empty : uri[start..].Split('?', '#')[0];
        return !path.Contains('\\') && !path.Contains('%') && !path.Split('/').Any(segment => segment is "." or "..");
    }

    /// <summary>The client's name as the consent page and the Applications page show it: printable characters, one space between words, at most <see cref="MaxNameLength"/>.</summary>
    internal static string Name(string? requested)
    {
        var text = new StringBuilder();
        foreach (var c in (requested ?? string.Empty).Normalize(NormalizationForm.FormC))
        {
            if (char.IsWhiteSpace(c))
            {
                if (text.Length > 0 && text[^1] != ' ')
                {
                    text.Append(' ');
                }
            }
            else if (!char.IsControl(c) && char.GetUnicodeCategory(c) is not System.Globalization.UnicodeCategory.Format and not System.Globalization.UnicodeCategory.Surrogate
                     and not System.Globalization.UnicodeCategory.PrivateUse and not System.Globalization.UnicodeCategory.OtherNotAssigned)
            {
                text.Append(c);
            }
        }

        var name = text.ToString().Trim();
        return name.Length == 0 ? "MCP client" : name.Length > MaxNameLength ? name[..MaxNameLength].TrimEnd() : name;
    }

    private static string Clip(string value) => value.Length > 100 ? value[..100] + "…" : value;

    private static IResult Refuse(string error, string description) =>
        Results.Json(new RegistrationError(error, description), statusCode: StatusCodes.Status400BadRequest);

    private sealed record RegistrationRequest(
        [property: JsonPropertyName("redirect_uris")] string[]? RedirectUris,
        [property: JsonPropertyName("token_endpoint_auth_method")] string? TokenEndpointAuthMethod,
        [property: JsonPropertyName("grant_types")] string[]? GrantTypes,
        [property: JsonPropertyName("response_types")] string[]? ResponseTypes,
        [property: JsonPropertyName("client_name")] string? ClientName,
        [property: JsonPropertyName("scope")] string? Scope);

    private sealed record RegistrationResponse(
        [property: JsonPropertyName("client_id")] string ClientId,
        [property: JsonPropertyName("client_id_issued_at")] long IssuedAt,
        [property: JsonPropertyName("client_name")] string ClientName,
        [property: JsonPropertyName("redirect_uris")] IReadOnlyList<string> RedirectUris,
        [property: JsonPropertyName("grant_types")] IReadOnlyList<string> GrantTypes,
        [property: JsonPropertyName("response_types")] IReadOnlyList<string> ResponseTypes,
        [property: JsonPropertyName("token_endpoint_auth_method")] string TokenEndpointAuthMethod,
        [property: JsonPropertyName("scope")] string Scope);

    private sealed record RegistrationError(
        [property: JsonPropertyName("error")] string Error,
        [property: JsonPropertyName("error_description")] string ErrorDescription);
}
