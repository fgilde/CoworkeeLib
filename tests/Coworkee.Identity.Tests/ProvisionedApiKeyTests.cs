using System.Net.Http.Json;
using Coworkee.Application.Authorization;
using Coworkee.Application.Setup;
using Coworkee.Contracts.Identity;
using Coworkee.Core.Security;
using Coworkee.Identity.ApiKeys;
using Coworkee.Identity.Domain;
using Coworkee.Identity.Setup;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Coworkee.Identity.Tests;

/// <summary>
/// Coworkee:ApiKeys:Provisioned: keys the app host hands to a tool (n8n). They belong to a service user of the system organisation with exactly the configured
/// permissions, only their hash is stored, the running app renews them (the API key tests of Coworkee.Ai.Tests sign in with stored hashes).
/// </summary>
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

    private static ApiKeyOptions Options(params (string Name, ProvisionedApiKey Key)[] keys)
    {
        var options = new ApiKeyOptions();
        foreach (var (name, key) in keys)
        {
            options.Provisioned[name] = key;
        }

        return options;
    }

    private Task SeedAsync(params (string Name, ProvisionedApiKey Key)[] keys) =>
        SeedRunner.RunOneAsync(app.App.Services, provider => new ProvisionedApiKeysSeed(
            provider.GetRequiredService<Infrastructure.Persistence.CoworkeeDbContext>(), Microsoft.Extensions.Options.Options.Create(Options(keys)),
            provider.GetRequiredService<ITenantDirectory>(), provider.GetRequiredService<IPermissionDefinitionManager>(), TimeProvider.System,
            NullLogger<ProvisionedApiKeysSeed>.Instance), new SeedContext(null, true, false), Ct);

    private static ProvisionedApiKey Key(string secret, string[]? permissions = null, params string[] scopes) =>
        new() { Secret = secret, Permissions = [.. permissions ?? [IdentityPermissions.Users.View]], Scopes = [.. scopes], Description = "n8n of the app host" };

    private Task<List<ApiKey>> KeysAsync() =>
        app.InDbAsync(null, db => db.Set<ApiKey>().IgnoreQueryFilters().AsNoTracking().Where(k => k.Name == "n8n").ToListAsync(Ct));

    private Task<User> ServiceUserAsync() =>
        app.InDbAsync(null, db => db.Set<User>().IgnoreQueryFilters().AsNoTracking().SingleAsync(u => u.TenantId == _setup.TenantId && u.UserName == "n8n@service.invalid", Ct));

    private Task<List<string>> GrantsAsync(Guid user) =>
        app.InDbAsync(null, db => db.Set<PermissionGrant>().IgnoreQueryFilters().Where(g => g.ProviderType == PermissionProviderType.User && g.ProviderKey == user)
            .Select(g => g.Name).ToListAsync(Ct));

    private async Task<Guid> UserAsync(Guid tenant, string userName) => await app.InDbAsync(null, db =>
    {
        var user = new User { TenantId = tenant, UserName = userName, NormalizedUserName = userName.ToUpperInvariant(), Email = $"{userName}@acme.test", NormalizedEmail = $"{userName}@ACME.TEST" };
        db.Add(user);
        return Task.FromResult(user.Id);
    });

    [Fact]
    public async Task The_key_belongs_to_a_service_user_of_the_system_organisation_with_its_permissions_only()
    {
        await SeedAsync(("n8n", Key(Secret)));

        var user = await ServiceUserAsync();
        user.Email.ShouldBe("n8n@service.invalid");
        user.PasswordHash.ShouldBeNull();
        user.IsActive.ShouldBeTrue();
        (await GrantsAsync(user.Id)).ShouldBe([IdentityPermissions.Users.View, ApiKeyPermissions.Create], ignoreOrder: true);
        var key = (await KeysAsync()).ShouldHaveSingleItem();
        (key.UserId, key.TenantId).ShouldBe((user.Id, _setup.TenantId));
        key.UserId.ShouldNotBe(_setup.AdminUserId);
        key.SecretHash.ShouldBe(ApiKeySecret.Hash(Secret));
        key.Prefix.ShouldBe(Secret[..10]);
        key.Description.ShouldBe("n8n of the app host");
        key.ExpiresAt.ShouldBeGreaterThan(DateTimeOffset.UtcNow.AddDays(360));
    }

    [Fact]
    public async Task The_grants_follow_the_configuration_and_unknown_permissions_are_left_out()
    {
        await SeedAsync(("n8n", Key(Secret, [IdentityPermissions.Users.View, "No.Such.Permission"])));
        await SeedAsync(("n8n", Key(Secret, [IdentityPermissions.Groups.View])));

        (await GrantsAsync((await ServiceUserAsync()).Id)).ShouldBe([IdentityPermissions.Groups.View, ApiKeyPermissions.Create], ignoreOrder: true);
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
    public async Task Keys_and_users_of_the_same_name_elsewhere_stay_untouched()
    {
        // a person's own key named n8n, and a user named n8n in another organisation with a key of that name
        var own = new ApiKey { TenantId = _setup.TenantId, UserId = _setup.AdminUserId, Name = "n8n", Prefix = "cwk_mine00", SecretHash = "mine", ExpiresAt = DateTimeOffset.UtcNow.AddDays(10) };
        var otherTenant = await app.InDbAsync(null, db =>
        {
            var tenant = new Tenant { Name = "Globex", Identifier = "globex-" + Guid.NewGuid().ToString("N")[..6] };
            db.Add(tenant);
            return Task.FromResult(tenant.Id);
        });
        var stranger = await UserAsync(otherTenant, "n8n-elsewhere");
        var foreign = new ApiKey { TenantId = otherTenant, UserId = stranger, Name = "n8n", Prefix = "cwk_other0", SecretHash = "other", ExpiresAt = DateTimeOffset.UtcNow.AddDays(10) };
        await app.InDbAsync(null, db => { db.AddRange(own, foreign); return Task.FromResult(0); });

        await SeedAsync(("n8n", Key(Secret)));

        var keys = await KeysAsync();
        keys.Count.ShouldBe(3);
        keys.Single(k => k.Id == own.Id).SecretHash.ShouldBe("mine");
        keys.Single(k => k.Id == foreign.Id).SecretHash.ShouldBe("other");
        keys.Single(k => k.Id != own.Id && k.Id != foreign.Id).UserId.ShouldBe((await ServiceUserAsync()).Id);
        (await GrantsAsync(stranger)).ShouldBeEmpty();
    }

    [Fact]
    public async Task The_service_user_name_taken_in_another_organisation_stops_the_key_not_the_migrations()
    {
        var otherTenant = await app.InDbAsync(null, db =>
        {
            var tenant = new Tenant { Name = "Initech", Identifier = "initech-" + Guid.NewGuid().ToString("N")[..6] };
            db.Add(tenant);
            return Task.FromResult(tenant.Id);
        });
        var impostor = await UserAsync(otherTenant, "n8n@service.invalid");

        await SeedAsync(("n8n", Key(Secret)));

        (await KeysAsync()).ShouldBeEmpty();
        (await GrantsAsync(impostor)).ShouldBeEmpty();
    }

    [Fact]
    public async Task The_running_app_renews_the_key_before_it_expires_without_the_secret()
    {
        await SeedAsync(("n8n", Key(Secret)));
        await app.InDbAsync(null, db => db.Set<ApiKey>().IgnoreQueryFilters().Where(k => k.Name == "n8n")
            .ExecuteUpdateAsync(s => s.SetProperty(k => k.ExpiresAt, DateTimeOffset.UtcNow.AddDays(5)), Ct));
        var renewal = new ProvisionedApiKeyRenewal(app.App.Services, Microsoft.Extensions.Options.Options.Create(Options(("n8n", new ProvisionedApiKey()))),
            TimeProvider.System, NullLogger<ProvisionedApiKeyRenewal>.Instance);

        (await renewal.RenewOnceAsync(Ct)).ShouldBe(1);
        (await KeysAsync()).ShouldHaveSingleItem().ExpiresAt.ShouldBeGreaterThan(DateTimeOffset.UtcNow.AddDays(360));
        // a year ahead: nothing to do
        (await renewal.RenewOnceAsync(Ct)).ShouldBe(0);
    }

    [Fact]
    public async Task The_key_does_what_its_permissions_allow_and_nothing_else()
    {
        // without scopes a key grants nothing, and no key works for a user without ApiKeys.Create: the provisioned key could do nothing (n8n got 403)
        await SeedAsync(("n8n", Key(Secret, [IdentityPermissions.Users.View, IdentityPermissions.Groups.View])));
        var client = app.App.GetTestClient();
        client.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", Secret);

        (await client.GetFromJsonAsync<string[]>("/api/v1/identity/permissions/me", Ct)).ShouldBe([IdentityPermissions.Users.View, IdentityPermissions.Groups.View], ignoreOrder: true);
        (await client.PostAsJsonAsync("/api/v1/identity/api-keys", new CreateApiKeyRequest("more", null, DateTimeOffset.UtcNow.AddDays(1), [IdentityPermissions.Users.View]), Ct))
            .StatusCode.ShouldBe(System.Net.HttpStatusCode.Forbidden);

        await SeedAsync(("n8n", Key(Secret, [IdentityPermissions.Users.View, IdentityPermissions.Groups.View], IdentityPermissions.Groups.View)));
        (await client.GetFromJsonAsync<string[]>("/api/v1/identity/permissions/me", Ct)).ShouldBe([IdentityPermissions.Groups.View]);
    }

    [Fact]
    public async Task Scopes_narrow_the_key()
    {
        await SeedAsync(("n8n", Key(Secret, null, IdentityPermissions.Users.View)));

        (await KeysAsync()).ShouldHaveSingleItem().Scopes.ShouldBe([IdentityPermissions.Users.View]);
    }

    [Theory]
    [InlineData("cwk_short")]
    [InlineData("nokeyprefix-aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa")]
    public async Task Without_a_valid_secret_nothing_is_provisioned(string secret)
    {
        await SeedAsync(("n8n", Key(secret)));

        (await KeysAsync()).ShouldBeEmpty();
    }
}
