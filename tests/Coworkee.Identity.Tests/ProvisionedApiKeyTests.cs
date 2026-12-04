using Coworkee.Application.Setup;
using Coworkee.Contracts.Identity;
using Coworkee.Identity.ApiKeys;
using Coworkee.Identity.Setup;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Coworkee.Identity.Tests;

/// <summary>Coworkee:ApiKeys:Provisioned: keys the app host hands to a tool (n8n), kept by the migrations for a user, only their hash stored (the API key tests of Coworkee.Ai.Tests sign in with stored hashes).</summary>
public sealed class ProvisionedApiKeyTests(IdentityApp app) : IAsyncLifetime
{
    private static readonly string Secret = ApiKeyDefaults.Prefix + new string('a', 40);

    private SetupResultDto _setup = null!;

    public async ValueTask InitializeAsync()
    {
        await app.ResetAllAsync();
        _setup = await app.SetupAsync();
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private Task SeedAsync(params (string Name, ProvisionedApiKey Key)[] keys)
    {
        var options = new ApiKeyOptions();
        foreach (var (name, key) in keys)
        {
            options.Provisioned[name] = key;
        }

        return SeedRunner.RunOneAsync(app.App.Services, provider => new ProvisionedApiKeysSeed(
            provider.GetRequiredService<Coworkee.Infrastructure.Persistence.CoworkeeDbContext>(), Options.Create(options), TimeProvider.System,
            NullLogger<ProvisionedApiKeysSeed>.Instance), new SeedContext(null, true, false), Ct);
    }

    private static ProvisionedApiKey Key(string secret, string email = "admin@acme.test", params string[] scopes) =>
        new() { Secret = secret, UserEmail = email, Scopes = [.. scopes], Description = "n8n of the app host" };

    private Task<List<ApiKey>> KeysAsync() =>
        app.InDbAsync(null, db => db.Set<ApiKey>().IgnoreQueryFilters().AsNoTracking().Where(k => k.Name == "n8n").ToListAsync(Ct));

    [Fact]
    public async Task The_key_signs_in_as_its_user_and_only_its_hash_is_stored()
    {
        await SeedAsync(("n8n", Key(Secret)));

        var key = (await KeysAsync()).ShouldHaveSingleItem();
        key.UserId.ShouldBe(_setup.AdminUserId);
        key.TenantId.ShouldBe(_setup.TenantId);
        key.SecretHash.ShouldBe(ApiKeySecret.Hash(Secret));
        key.Prefix.ShouldBe(Secret[..10]);
        key.Description.ShouldBe("n8n of the app host");
        key.ExpiresAt.ShouldBeGreaterThan(DateTimeOffset.UtcNow.AddDays(360));
    }

    [Fact]
    public async Task Every_run_keeps_one_key_and_a_new_secret_replaces_the_old_one()
    {
        await SeedAsync(("n8n", Key(Secret)));
        await SeedAsync(("n8n", Key(Secret)));
        (await KeysAsync()).ShouldHaveSingleItem();

        var rotated = ApiKeyDefaults.Prefix + new string('b', 40);
        await SeedAsync(("n8n", Key(rotated)));

        (await KeysAsync()).ShouldHaveSingleItem().SecretHash.ShouldBe(ApiKeySecret.Hash(rotated));
    }

    [Fact]
    public async Task A_revoked_key_stays_revoked_until_its_secret_changes()
    {
        await SeedAsync(("n8n", Key(Secret)));
        await app.InDbAsync(null, db => db.Set<ApiKey>().IgnoreQueryFilters().Where(k => k.Name == "n8n")
            .ExecuteUpdateAsync(s => s.SetProperty(k => k.RevokedAt, DateTimeOffset.UtcNow), Ct));

        await SeedAsync(("n8n", Key(Secret)));
        (await KeysAsync()).ShouldHaveSingleItem().RevokedAt.ShouldNotBeNull();

        var fresh = ApiKeyDefaults.Prefix + new string('c', 40);
        await SeedAsync(("n8n", Key(fresh)));
        (await KeysAsync()).Single(k => k.RevokedAt is null).SecretHash.ShouldBe(ApiKeySecret.Hash(fresh));
    }

    [Fact]
    public async Task Scopes_narrow_the_key()
    {
        await SeedAsync(("n8n", Key(Secret, scopes: IdentityPermissions.Users.View)));

        (await KeysAsync()).ShouldHaveSingleItem().Scopes.ShouldBe([IdentityPermissions.Users.View]);
    }

    [Theory]
    [InlineData("cwk_short", "admin@acme.test")]
    [InlineData("nokeyprefix-aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa", "admin@acme.test")]
    [InlineData("cwk_aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa", "nobody@acme.test")]
    [InlineData("cwk_aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa", "")]
    public async Task Without_a_valid_secret_or_an_existing_user_nothing_is_provisioned(string secret, string email)
    {
        await SeedAsync(("n8n", Key(secret, email)));

        (await KeysAsync()).ShouldBeEmpty();
    }
}
