using System.Collections.Concurrent;
using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.AspNetCore.DataProtection.KeyManagement.Internal;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Coworkee.Settings;

/// <param name="services">Where the key ring of this process and the key storage are read from when a secret cannot be decrypted, to name the cause.</param>
public sealed class SettingProtector(IDataProtectionProvider provider, ILogger<SettingProtector> logger, IServiceProvider? services = null)
{
    // the magic header of a Data Protection payload, followed by the id of its key
    // (https://learn.microsoft.com/aspnet/core/security/data-protection/implementation/authenticated-encryption-details)
    private static readonly byte[] MagicHeader = [0x09, 0xF0, 0xC9, 0xF0];

    // how long the verdict on a key id is kept: every read of an undecryptable secret would otherwise read the key storage again
    private static readonly TimeSpan VerdictLifetime = TimeSpan.FromMinutes(1);

    private readonly IDataProtector _protector = provider.CreateProtector("Coworkee.Settings");
    private readonly ConcurrentDictionary<Guid, (KeyState State, long Until)> _verdicts = new();

    public string Protect(string value) => _protector.Protect(value);

    // a secret stored under another key ring reads as unset instead of failing every read of the settings
    public string? Unprotect(string? value)
    {
        if (value is null)
        {
            return null;
        }

        try
        {
            return _protector.Unprotect(value);
        }
        catch (CryptographicException exception)
        {
            switch (Key(value))
            {
                case KeyState.Stored:
                    logger.LogError(exception, "A stored secret setting was encrypted with a key this process does not know yet: the key ring is out of sync (another "
                        + "service created the key after this one loaded its keys; restart this service). The secret reads as unset meanwhile");
                    break;
                case KeyState.Unknown:
                    logger.LogError(exception, "A stored secret setting was encrypted with a key the key storage does not have: the services do not share the key "
                        + "storage (table cw.DataProtectionKeys, application name Coworkee), or the key was deleted. The secret reads as unset until it is saved again");
                    break;
                default:
                    logger.LogWarning(exception, "A stored secret setting cannot be decrypted with the current key ring; it reads as unset until it is saved again");
                    break;
            }

            return null;
        }
    }

    // the key the payload names, looked up in this process's key ring and in the storage; a key the ring knows means the payload itself is damaged.
    // The verdict is kept per key id for a short time, and a lookup that fails gives the generic warning instead of failing the read.
    private KeyState Key(string value)
    {
        if (KeyId(value) is not { } id || services is null)
        {
            return KeyState.Damaged;
        }

        var now = Environment.TickCount64;
        if (_verdicts.TryGetValue(id, out var cached) && cached.Until > now)
        {
            return cached.State;
        }

        KeyState state;
        try
        {
            state = Lookup(services, id);
        }
        catch (Exception exception)
        {
            logger.LogDebug(exception, "The key of an undecryptable secret setting could not be looked up");
            state = KeyState.Damaged;
        }

        _verdicts[id] = (state, now + (long)VerdictLifetime.TotalMilliseconds);
        return state;
    }

    private static KeyState Lookup(IServiceProvider services, Guid id)
    {
        if (services.GetService<IKeyRingProvider>() is not { } ring || ring.GetCurrentKeyRing().GetAuthenticatedEncryptorByKeyId(id, out _) is not null)
        {
            return KeyState.Damaged;
        }

        return services.GetService<IKeyManager>()?.GetAllKeys().Any(k => k.KeyId == id) == true ? KeyState.Stored : KeyState.Unknown;
    }

    private static Guid? KeyId(string value)
    {
        try
        {
            var payload = WebEncoders.Base64UrlDecode(value);
            return payload.Length >= 20 && payload.AsSpan(0, 4).SequenceEqual(MagicHeader) ? new Guid(payload.AsSpan(4, 16)) : null;
        }
        catch (FormatException)
        {
            return null;
        }
    }

    private enum KeyState
    {
        Damaged,
        Stored,
        Unknown,
    }
}
