using Coworkee.Application.Setup;
using Coworkee.Contracts.Identity;
using Coworkee.Identity.Domain;
using Coworkee.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Nextended.Core.Attributes;

namespace Coworkee.Identity.ApiKeys;

/// <summary>
/// A key the app host hands to a tool of the system (<c>Coworkee:ApiKeys:Provisioned:{name}</c>, e.g. n8n): the migrations keep a key named
/// <c>{name}</c> of the user with <see cref="UserEmail"/> whose secret is <see cref="Secret"/> (only its hash is stored). It acts as that user, narrowed to
/// <see cref="Scopes"/> when given; every run renews its expiry, a changed secret replaces the old one, a revoked key stays revoked.
/// </summary>
public sealed class ProvisionedApiKey
{
    /// <summary>The secret, <c>cwk_</c> and at least 32 more characters (a secret parameter of the app host).</summary>
    public string? Secret { get; set; }

    /// <summary>The user the key belongs to; without that user (a deployment before its setup) nothing is provisioned.</summary>
    public string? UserEmail { get; set; }

    /// <summary>Permission names the key is narrowed to; empty: the user's permissions.</summary>
    public List<string> Scopes { get; set; } = [];

    public string? Description { get; set; }
}

/// <summary>Keeps the keys of <see cref="ApiKeyOptions.Provisioned"/> on every migrations run.</summary>
[RegisterAs(typeof(ISeedContributor))]
internal sealed partial class ProvisionedApiKeysSeed(CoworkeeDbContext db, IOptions<ApiKeyOptions> options, TimeProvider clock, ILogger<ProvisionedApiKeysSeed> logger) : ISeedContributor
{
    // after the identity seed and the users it adds
    public int Order => 100;

    public SeedTarget Target => SeedTarget.Host;

    public async Task SeedAsync(SeedContext context, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        foreach (var (name, provisioned) in options.Value.Provisioned)
        {
            if (provisioned.Secret is not { } secret || !secret.StartsWith(ApiKeyDefaults.Prefix, StringComparison.Ordinal) || secret.Length < ApiKeyDefaults.Prefix.Length + 32
                || secret.Length > 200 || string.IsNullOrWhiteSpace(provisioned.UserEmail))
            {
                LogInvalid(name);
                continue;
            }

            var email = provisioned.UserEmail.Trim().ToUpperInvariant();
            var user = await db.Set<User>().IgnoreQueryFilters().Where(u => u.NormalizedEmail == email && u.IsActive)
                .Select(u => new { u.Id, u.TenantId }).FirstOrDefaultAsync(cancellationToken);
            if (user is null)
            {
                LogNoUser(name);
                continue;
            }

            var hash = ApiKeySecret.Hash(secret);
            var key = await db.Set<ApiKey>().IgnoreQueryFilters()
                .Where(k => k.UserId == user.Id && k.Name == name).OrderByDescending(k => k.CreatedAt).FirstOrDefaultAsync(cancellationToken);
            if (key is { RevokedAt: not null } && key.SecretHash == hash)
            {
                // revoked by someone: a new secret brings it back, the same one does not
                continue;
            }

            if (key is null || key.RevokedAt is not null)
            {
                key = new ApiKey { TenantId = user.TenantId, UserId = user.Id, Name = name, Prefix = string.Empty, SecretHash = string.Empty, CreatedAt = now };
                db.Add(key);
            }

            key.Description = provisioned.Description ?? key.Description;
            key.Prefix = secret[..(ApiKeyDefaults.Prefix.Length + 6)];
            key.SecretHash = hash;
            key.Scopes = [.. provisioned.Scopes];
            key.ExpiresAt = now.AddDays(ApiKeyDefaults.MaxLifetimeDays);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Provisioned API key {Name} skipped: it needs a secret (cwk_ and at least 32 characters) and a user email")]
    private partial void LogInvalid(string name);

    [LoggerMessage(Level = LogLevel.Information, Message = "Provisioned API key {Name} skipped: its user does not exist (yet)")]
    private partial void LogNoUser(string name);
}
