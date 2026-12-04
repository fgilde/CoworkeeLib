using Coworkee.Application;
using Coworkee.Application.Authorization;
using Coworkee.Application.Setup;
using Coworkee.Contracts.Identity;
using Coworkee.Core.Security;
using Coworkee.Identity.Domain;
using Coworkee.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Nextended.Core.Attributes;

namespace Coworkee.Identity.ApiKeys;

/// <summary>
/// A key the app host hands to a tool of the system (<c>Coworkee:ApiKeys:Provisioned:{name}</c>, e.g. n8n). It belongs to a service user of the system
/// organisation (<see cref="ServiceUser"/>, created without password, so nobody signs in as it), which holds exactly <see cref="Permissions"/>: the audit
/// shows the tool, and the key can do what it was granted, nothing of an administrator. The migrations keep user, grants and key (only the key's hash is
/// stored); the running app renews its expiry. A changed secret replaces the old key, a key revoked on the admin page stays revoked until the secret changes.
/// </summary>
public sealed class ProvisionedApiKey
{
    /// <summary>The secret, <c>cwk_</c> and at least 32 more characters (a secret parameter of the app host). The migrations need it; the running app does not.</summary>
    public string? Secret { get; set; }

    /// <summary>The user name of the service user in the system organisation; default <c>{name}@service.invalid</c> (user names are unique across organisations,
    /// the reserved top-level domain keeps them apart from people).</summary>
    public string? ServiceUser { get; set; }

    /// <summary>The permissions the service user holds (direct grants, kept in sync: others are removed), besides <c>ApiKeys.Create</c>, without which no key of
    /// a user works.</summary>
    public List<string> Permissions { get; set; } = [];

    /// <summary>Permission names the key is narrowed to besides; empty: <see cref="Permissions"/>.</summary>
    public List<string> Scopes { get; set; } = [];

    public string? Description { get; set; }
}

internal static class ProvisionedApiKeys
{
    /// <summary>The service users' address: the reserved top-level domain .invalid never receives mail.</summary>
    public static string EmailOf(string userName) => userName.Contains('@', StringComparison.Ordinal) ? userName : $"{userName}@service.invalid";

    public static string UserOf(string keyName, ProvisionedApiKey key) => string.IsNullOrWhiteSpace(key.ServiceUser) ? EmailOf(keyName) : key.ServiceUser.Trim();

    public static IQueryable<User> ServiceUser(CoworkeeDbContext db, Guid systemTenant, string userName)
    {
        var normalized = userName.ToUpperInvariant();
        return db.Set<User>().IgnoreQueryFilters().Where(u => u.TenantId == systemTenant && u.NormalizedUserName == normalized);
    }

    /// <summary>Gives the provisioned keys of the system organisation another <see cref="ApiKeyDefaults.MaxLifetimeDays"/> days when they expire within a month.</summary>
    public static async Task<int> RenewAsync(CoworkeeDbContext db, ApiKeyOptions options, Guid systemTenant, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var renewed = 0;
        foreach (var (name, provisioned) in options.Provisioned)
        {
            var userName = UserOf(name, provisioned).ToUpperInvariant();
            var soon = now.AddDays(30);
            var keys = await db.Set<ApiKey>().IgnoreQueryFilters()
                .Where(k => k.TenantId == systemTenant && k.Name == name && k.RevokedAt == null
                            && db.Set<User>().IgnoreQueryFilters().Any(u => u.Id == k.UserId && u.TenantId == systemTenant && u.NormalizedUserName == userName))
                .ToListAsync(cancellationToken);
            // compared in memory: SQLite cannot compare DateTimeOffset
            foreach (var key in keys.Where(k => k.ExpiresAt < soon))
            {
                key.ExpiresAt = now.AddDays(ApiKeyDefaults.MaxLifetimeDays);
                renewed++;
            }
        }

        return renewed;
    }
}

/// <summary>Keeps the service users, grants and keys of <see cref="ApiKeyOptions.Provisioned"/> on every migrations run.</summary>
[RegisterAs(typeof(ISeedContributor))]
internal sealed partial class ProvisionedApiKeysSeed(
    CoworkeeDbContext db, IOptions<ApiKeyOptions> options, ITenantDirectory tenants, IPermissionDefinitionManager definitions, TimeProvider clock,
    ILogger<ProvisionedApiKeysSeed> logger) : ISeedContributor
{
    // after the identity seed (the system organisation exists then)
    public int Order => 100;

    public SeedTarget Target => SeedTarget.Host;

    public async Task SeedAsync(SeedContext context, CancellationToken cancellationToken)
    {
        if (options.Value.Provisioned.Count == 0)
        {
            return;
        }

        if (await tenants.GetSystemTenantIdAsync(cancellationToken) is not { } systemTenant)
        {
            LogNoSystemTenant();
            return;
        }

        var now = clock.GetUtcNow();
        foreach (var (name, provisioned) in options.Value.Provisioned)
        {
            if (provisioned.Secret is not { } secret || !secret.StartsWith(ApiKeyDefaults.Prefix, StringComparison.Ordinal) || secret.Length < ApiKeyDefaults.Prefix.Length + 32
                || secret.Length > 200 || name.Length > 100)
            {
                LogInvalid(name);
                continue;
            }

            var userName = ProvisionedApiKeys.UserOf(name, provisioned);
            var normalized = userName.ToUpperInvariant();
            if (await db.Set<User>().IgnoreQueryFilters().AnyAsync(u => u.NormalizedUserName == normalized && u.TenantId != systemTenant, cancellationToken))
            {
                // user names are unique across organisations: a user of another one with this name is not the service user
                LogTaken(name, userName);
                continue;
            }

            var user = await ServiceUserAsync(systemTenant, userName, cancellationToken);
            // a key works only for a user who may have keys (ApiKeys.Create; keys never create keys) and only within its scopes, none granting nothing
            await GrantAsync(systemTenant, user, [.. provisioned.Permissions, ApiKeyPermissions.Create], cancellationToken);

            // only the service user's own keys: a key a person named the same stays theirs
            var hash = ApiKeySecret.Hash(secret);
            var keys = await db.Set<ApiKey>().IgnoreQueryFilters().Where(k => k.UserId == user.Id && k.TenantId == systemTenant && k.Name == name).ToListAsync(cancellationToken);
            var key = keys.OrderByDescending(k => k.CreatedAt).FirstOrDefault();
            if (key is { RevokedAt: not null } && key.SecretHash == hash)
            {
                // revoked by someone: a new secret brings it back, the same one does not
                continue;
            }

            if (key is null || key.RevokedAt is not null)
            {
                key = new ApiKey { TenantId = systemTenant, UserId = user.Id, Name = name, Prefix = string.Empty, SecretHash = string.Empty, CreatedAt = now };
                db.Add(key);
            }

            key.Description = provisioned.Description ?? key.Description;
            key.Prefix = secret[..(ApiKeyDefaults.Prefix.Length + 6)];
            key.SecretHash = hash;
            key.Scopes = [.. provisioned.Scopes.Count > 0 ? provisioned.Scopes : provisioned.Permissions.Where(definitions.Exists)];
            key.ExpiresAt = now.AddDays(ApiKeyDefaults.MaxLifetimeDays);
        }
    }

    private async Task<User> ServiceUserAsync(Guid systemTenant, string userName, CancellationToken cancellationToken)
    {
        if (await ProvisionedApiKeys.ServiceUser(db, systemTenant, userName).FirstOrDefaultAsync(cancellationToken) is { } existing)
        {
            existing.IsActive = true;
            return existing;
        }

        var email = ProvisionedApiKeys.EmailOf(userName);
        // no password and no external sign-in: the user exists for its keys and the audit
        var user = new User
        {
            TenantId = systemTenant,
            UserName = userName,
            NormalizedUserName = userName.ToUpperInvariant(),
            Email = email,
            NormalizedEmail = email.ToUpperInvariant(),
            EmailConfirmed = true,
            FirstName = userName,
            LastName = "(service)",
        };
        db.Add(user);
        return user;
    }

    private async Task GrantAsync(Guid systemTenant, User user, IReadOnlyList<string> wanted, CancellationToken cancellationToken)
    {
        foreach (var unknown in wanted.Where(p => !definitions.Exists(p)))
        {
            LogUnknownPermission(unknown, user.UserName!);
        }

        var names = wanted.Where(definitions.Exists).ToHashSet(StringComparer.Ordinal);
        var grants = await db.Set<PermissionGrant>().IgnoreQueryFilters()
            .Where(g => g.ProviderType == PermissionProviderType.User && g.ProviderKey == user.Id).ToListAsync(cancellationToken);
        db.RemoveRange(grants.Where(g => !names.Contains(g.Name)));
        foreach (var name in names.Except(grants.Select(g => g.Name)))
        {
            db.Add(new PermissionGrant { TenantId = systemTenant, Name = name, ProviderType = PermissionProviderType.User, ProviderKey = user.Id });
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Provisioned API key {Name} skipped: it needs a secret (cwk_ and at least 32 characters)")]
    private partial void LogInvalid(string name);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Provisioned API key {Name} skipped: the user name {User} belongs to another organisation")]
    private partial void LogTaken(string name, string user);

    [LoggerMessage(Level = LogLevel.Information, Message = "Provisioned API keys skipped: there is no system organisation yet")]
    private partial void LogNoSystemTenant();

    [LoggerMessage(Level = LogLevel.Warning, Message = "Permission {Permission} of the service user {User} is not defined and was not granted")]
    private partial void LogUnknownPermission(string permission, string user);
}

/// <summary>
/// The running app renews the provisioned keys (a deployment runs its migrations only when deployed): twice a day, keys that expire within a month get
/// another year. Needs <c>Coworkee:ApiKeys:Provisioned:{name}:ServiceUser</c> only, not the secret.
/// </summary>
internal sealed partial class ProvisionedApiKeyRenewal(IServiceProvider services, IOptions<ApiKeyOptions> options, TimeProvider clock, ILogger<ProvisionedApiKeyRenewal> logger)
    : BackgroundService
{
    internal static readonly TimeSpan Interval = TimeSpan.FromHours(12);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (options.Value.Provisioned.Count == 0)
        {
            return;
        }

        try
        {
            await Task.Delay(TimeSpan.FromMinutes(1), clock, stoppingToken);
            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    await RenewOnceAsync(stoppingToken);
                }
                catch (Exception exception) when (exception is not OperationCanceledException)
                {
                    LogFailed(exception);
                }

                await Task.Delay(Interval, clock, stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
    }

    internal async Task<int> RenewOnceAsync(CancellationToken cancellationToken)
    {
        using var actor = CurrentUserScope.Begin(new ImpersonatedUser(null, null));
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<CoworkeeDbContext>();
        if (await scope.ServiceProvider.GetRequiredService<ITenantDirectory>().GetSystemTenantIdAsync(cancellationToken) is not { } systemTenant)
        {
            return 0;
        }

        var renewed = await ProvisionedApiKeys.RenewAsync(db, options.Value, systemTenant, clock.GetUtcNow(), cancellationToken);
        if (renewed > 0)
        {
            await db.SaveChangesAsync(cancellationToken);
        }

        return renewed;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Renewing the provisioned API keys failed; the next attempt follows")]
    private partial void LogFailed(Exception exception);
}
