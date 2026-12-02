using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Logging;

namespace Coworkee.Settings;

public sealed class SettingProtector(IDataProtectionProvider provider, ILogger<SettingProtector> logger)
{
    private readonly IDataProtector _protector = provider.CreateProtector("Coworkee.Settings");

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
        // ponytail: DataProtection has no exception type for a missing key, only this (unlocalized) message
        catch (CryptographicException exception) when (exception.Message.Contains("not found in the key ring", StringComparison.Ordinal))
        {
            logger.LogError(exception, "A stored secret setting was encrypted with a key this process does not know: the key ring is out of sync (another service "
                + "created the key after this one loaded its keys; restart this service) or the services do not share the key storage (table cw.DataProtectionKeys, "
                + "application name Coworkee). The secret reads as unset meanwhile");
            return null;
        }
        catch (CryptographicException exception)
        {
            logger.LogWarning(exception, "A stored secret setting cannot be decrypted with the current key ring; it reads as unset until it is saved again");
            return null;
        }
    }
}
