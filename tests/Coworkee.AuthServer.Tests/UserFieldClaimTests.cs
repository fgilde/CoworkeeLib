using System.IdentityModel.Tokens.Jwt;
using System.Text.Json;
using Coworkee.Contracts.Identity;
using Coworkee.Identity.Domain;
using Coworkee.Identity.Users;
using Coworkee.Identity.Users.Fields;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Coworkee.AuthServer.Tests;

public sealed class UserFieldClaimTests(AuthApp app) : IAsyncLifetime
{
    private SetupResultDto _setup = null!;

    private UserFieldOptions Code => app.App.Services.GetRequiredService<IOptionsMonitor<UserFieldOptions>>().CurrentValue;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => _setup = await app.SetupAsync();

    public ValueTask DisposeAsync()
    {
        Code.Fields.Clear();
        Code.BuiltIns.Clear();
        return ValueTask.CompletedTask;
    }

    [Fact]
    public async Task Fields_with_a_claim_reach_both_tokens()
    {
        new UserFieldsBuilder(Code).Text("company", "Company").Claim("company").Consent("terms", "I agree to the terms.").Claim("terms")
            .Number("seats", "Seats").Claim("seats").Text("empty", "Empty").Claim("nothing").BuiltIn(BuiltInUserFields.PhoneNumber).Claim("phone_number");
        var bob = (await OidcFlow.SendAsync(app, _setup.AdminUserId, _setup.TenantId, new CreateUser(new CreateUserRequest("bob@acme.test", "Passw0rd!x", null, null)))).Value.Id;
        await app.InDbAsync(db => db.Set<User>().Where(u => u.Id == bob).ExecuteUpdateAsync(u => u
            .SetProperty(x => x.PhoneNumber, "+49 1")
            .SetProperty(x => x.Properties, """{"company":"Acme","seats":12.5,"empty":"","terms":{"accepted":true,"at":"2026-01-01T00:00:00Z","version":1}}"""), Ct));

        var tokens = await new OidcFlow(app).SignInAsync("bob@acme.test", "Passw0rd!x");

        foreach (var token in new[] { "access_token", "id_token" })
        {
            var claims = Jwt(tokens, token);
            (claims["company"], claims["terms"], claims["seats"], claims["phone_number"]).ShouldBe(("Acme", "true", "12.5", "+49 1"));
            claims.ShouldNotContainKey("nothing");
        }
    }

    private static Dictionary<string, string> Jwt(JsonElement tokens, string name) =>
        new JwtSecurityTokenHandler().ReadJwtToken(tokens.GetProperty(name).GetString()).Claims.GroupBy(c => c.Type).ToDictionary(g => g.Key, g => g.First().Value);
}
