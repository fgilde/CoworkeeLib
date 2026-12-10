using System.Net;
using System.Security.Claims;
using System.Text;
using Coworkee.AspNetCore.Authentication;
using Coworkee.Contracts.Realtime;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;

namespace Coworkee.AspNetCore.Tests;

public sealed class HubTokenTests
{
    private const string Issuer = "https://auth.test/";
    private const string Audience = "api";
    private static readonly SymmetricSecurityKey Key = new(Encoding.UTF8.GetBytes(new string('k', 64)));

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_hub_reads_the_access_token_from_the_query_only_on_its_path()
    {
        await using var app = await StartAsync();
        var client = app.GetTestClient();
        var token = Token();

        (await client.GetAsync($"{RealtimeHubMethods.Path}/negotiate?access_token={token}", Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await client.GetAsync($"/api/v1/test?access_token={token}", Ct)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await client.GetAsync($"{RealtimeHubMethods.Path}/negotiate", Ct)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        // the token itself is good: in the header it opens the normal route
        (await client.SendAsync(WithHeader("/api/v1/test", token), Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task An_existing_message_handler_still_runs()
    {
        await using var app = await StartAsync(services => services.Configure<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme, jwt =>
            jwt.Events.OnMessageReceived = context =>
            {
                context.Token = context.Request.Headers["X-Test-Token"].ToString() is { Length: > 0 } token ? token : null;
                return Task.CompletedTask;
            }));
        var client = app.GetTestClient();
        var request = new HttpRequestMessage(HttpMethod.Get, "/api/v1/test");
        request.Headers.Add("X-Test-Token", Token());

        (await client.SendAsync(request, Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await client.GetAsync($"{RealtimeHubMethods.Path}/negotiate?access_token={Token()}", Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    private static HttpRequestMessage WithHeader(string path, string token)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Authorization = new("Bearer", token);
        return request;
    }

    private static string Token() => new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
    {
        Issuer = Issuer,
        Audience = Audience,
        Subject = new ClaimsIdentity([new Claim("sub", "user-1")]),
        Expires = DateTime.UtcNow.AddMinutes(5),
        SigningCredentials = new SigningCredentials(Key, SecurityAlgorithms.HmacSha256),
    });

    private static async Task<WebApplication> StartAsync(Action<IServiceCollection>? configure = null)
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Logging.ClearProviders();
        builder.Services.AddCoworkeeApiAuthentication(builder.Configuration, Audience);
        // a local signing key instead of the auth server's metadata
        builder.Services.Configure<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme, jwt =>
        {
            jwt.Authority = null;
            jwt.Configuration = new OpenIdConnectConfiguration { Issuer = Issuer };
            jwt.Configuration.SigningKeys.Add(Key);
            jwt.TokenValidationParameters = new TokenValidationParameters { ValidIssuer = Issuer, ValidAudience = Audience, IssuerSigningKey = Key };
        });
        configure?.Invoke(builder.Services);
        builder.Services.AddAuthorization();
        var app = builder.Build();
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapGet(RealtimeHubMethods.Path + "/negotiate", () => Results.Ok()).RequireAuthorization();
        app.MapGet("/api/v1/test", () => Results.Ok()).RequireAuthorization();
        await app.StartAsync(Ct);
        return app;
    }
}
