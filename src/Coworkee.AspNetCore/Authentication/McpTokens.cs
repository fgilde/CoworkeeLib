using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Http;
using Microsoft.IdentityModel.Tokens;

namespace Coworkee.AspNetCore.Authentication;

/// <summary>
/// Access tokens the auth server issued for an MCP server (RFC 8707: their audience is its address, e.g. <c>https://app.example/mcp</c>, never the API's):
/// valid on the MCP route only. Every other route of the API refuses them, so a token that ChatGPT, Claude or another MCP client holds cannot be replayed against the API.
/// Only this server's own addresses count (<c>Coworkee:Mcp:Resource</c> and the web hosts that forward to it, <c>Coworkee:Mcp:Audiences</c>; the Aspire app
/// host sets both): an MCP token of another app of the same auth server is refused, and without them no MCP token is taken at all.
/// </summary>
public static class McpTokens
{
    /// <summary>The addresses of <c>Coworkee:Mcp:Resource</c> and <c>Coworkee:Mcp:Audiences</c>.</summary>
    public static IReadOnlyList<string> Resources(Microsoft.Extensions.Configuration.IConfiguration configuration) =>
        [.. new[] { configuration["Coworkee:Mcp:Resource"] }.Concat(configuration.GetSection("Coworkee:Mcp:Audiences").GetChildren().Select(c => c.Value))
            .OfType<string>().Where(r => r.Length > 0).Distinct(StringComparer.Ordinal)];

    /// <summary>
    /// Takes tokens for the MCP server at <paramref name="resources"/> next to the configured audiences and limits them to <paramref name="mcpPath"/>
    /// (<c>Coworkee:Mcp:Path</c>, <c>/mcp</c>).
    /// </summary>
    public static void Apply(JwtBearerOptions jwt, IReadOnlyCollection<string> resources, string mcpPath = "/mcp")
    {
        var ours = resources.ToHashSet(StringComparer.Ordinal);
        var validating = jwt.TokenValidationParameters.AudienceValidator;
        jwt.TokenValidationParameters.AudienceValidator = (audiences, token, parameters) =>
            IsMcpOnly(audiences, parameters, ours) || (validating?.Invoke(audiences, token, parameters) ?? audiences.Any(a => ApiAudiences(parameters).Contains(a)));
        var validated = jwt.Events.OnTokenValidated;
        jwt.Events.OnTokenValidated = async context =>
        {
            await validated(context);
            if (context.Result is null && context.SecurityToken is { } token && IsMcpOnly(Audiences(token), context.Options.TokenValidationParameters, ours)
                && !context.Request.Path.StartsWithSegments(mcpPath, StringComparison.OrdinalIgnoreCase))
            {
                context.Fail("This access token is for the MCP server only.");
            }
        };
    }

    // one of this server's MCP addresses (more when the client asked for several), no API audience
    private static bool IsMcpOnly(IEnumerable<string> audiences, TokenValidationParameters parameters, HashSet<string> ours)
    {
        var all = audiences.ToList();
        var api = ApiAudiences(parameters);
        return all.Any(ours.Contains) && !all.Any(api.Contains);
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
