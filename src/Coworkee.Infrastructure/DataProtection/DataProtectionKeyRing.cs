using Coworkee.Application;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Coworkee.Infrastructure.DataProtection;

/// <summary>
/// The shared key ring (table <c>cw.DataProtectionKeys</c>, application name <c>Coworkee</c>) gets its first key from the migrations host, before the
/// services start. Otherwise the API and the auth server each create one at their first use of an empty ring and know only their own until the
/// ring is reloaded (24 hours): a secret setting saved by one cannot be read by the other. Later keys are made ahead of their activation, so every
/// process loads them in time.
/// </summary>
public static class DataProtectionKeyRing
{
    private const string LockName = "coworkee:data-protection:current-key";

    private static readonly TimeSpan LockTimeout = TimeSpan.FromMinutes(1);

    /// <summary>
    /// Creates a key unless one that is active now and not revoked exists (also after the app was down past the last key's expiry). Under a lock
    /// across processes (<see cref="IDistributedLock"/>), so two migration runs at once (two replicas of a deployment) make one key, not one each.
    /// </summary>
    /// <returns>Whether a key was created.</returns>
    public static async Task<bool> EnsureCurrentKeyAsync(IServiceProvider services, CancellationToken cancellationToken = default)
    {
        if (services.GetService<IKeyManager>() is not { } keys)
        {
            return false;
        }

        // ponytail: a lock that stays taken past the timeout (a stuck run) lets this run go on unlocked; a second key is harmless to services that
        // start after the migrations, which load the whole ring
        await using var held = services.GetService<IDistributedLock>() is { } locks ? await locks.AcquireAsync(LockName, LockTimeout, cancellationToken) : null;
        var now = DateTimeOffset.UtcNow;
        if (keys.GetAllKeys().Any(k => !k.IsRevoked && k.ActivationDate <= now && k.ExpirationDate > now))
        {
            return false;
        }

        keys.CreateNewKey(now, now + services.GetRequiredService<IOptions<KeyManagementOptions>>().Value.NewKeyLifetime);
        return true;
    }
}
