using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Http;
using Microsoft.IdentityModel.Tokens;

namespace Coworkee.AspNetCore.Authentication;

/// <summary>
/// Access tokens the auth server issued for an MCP server (RFC 8707: their audience is its address, e.g. <c>https://app.example/mcp</c>, never the API's):
/// valid on the MCP route only. Every other route of the API refuses them, so a token that ChatGPT, Claude or another MCP client holds cannot be replayed against the API.
/// </summary>
public static class McpTokens
{
    /// <summary>Takes MCP tokens next to the configured audiences and limits them to <paramref name="mcpPath"/> (<c>Coworkee:Mcp:Path</c>, <c>/mcp</c>).</summary>
    public static void Apply(JwtBearerOptions jwt, string mcpPath = "/mcp")
    {
        var validating = jwt.TokenValidationParameters.AudienceValidator;
        jwt.TokenValidationParameters.AudienceValidator = (audiences, token, parameters) =>
            IsMcpOnly(audiences, parameters) || (validating?.Invoke(audiences, token, parameters) ?? audiences.Any(a => ApiAudiences(parameters).Contains(a)));
        var validated = jwt.Events.OnTokenValidated;
        jwt.Events.OnTokenValidated = async context =>
        {
            await validated(context);
            if (context.Result is null && context.SecurityToken is { } token && IsMcpOnly(Audiences(token), context.Options.TokenValidationParameters)
                && !context.Request.Path.StartsWithSegments(mcpPath, StringComparison.OrdinalIgnoreCase))
            {
                context.Fail("This access token is for the MCP server only.");
            }
        };
    }

    // addresses only, none of them an API audience
    private static bool IsMcpOnly(IEnumerable<string> audiences, TokenValidationParameters parameters)
    {
        var all = audiences.ToList();
        var api = ApiAudiences(parameters);
        return all.Count > 0 && all.All(a => !api.Contains(a) && Uri.TryCreate(a, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp));
    }

    private static HashSet<string> ApiAudiences(TokenValidationParameters parameters) =>
        [.. new[] { parameters.ValidAudience }.Concat(parameters.ValidAudiences ?? []).OfType<string>()];

    private static IEnumerable<string> Audiences(SecurityToken token) => token switch
    {
        Microsoft.IdentityModel.JsonWebTokens.JsonWebToken json => json.Audiences,
        System.IdentityModel.Tokens.Jwt.JwtSecurityToken jwt => jwt.Audiences,
        _ => [],
    };
}
