using Coworkee.AuthServer.External;
using Coworkee.Contracts.Configuration;
using Coworkee.Settings;

namespace Coworkee.AuthServer;

/// <summary>Passkeys belong to the own sign-in: off by the setting or when the password is no sign-in method (the providers bring their own).</summary>
internal static class Passkeys
{
    public const string Section = $"{AuthServerOptions.Section}:Passkeys";

    public const int MaxPerUser = 20;

    public static async Task<bool> EnabledAsync(SignInMethodSet methods, ISettingProvider settings, CancellationToken cancellationToken) =>
        methods.Password && await settings.GetAsync<bool>(AuthSettings.PasskeysEnabled, cancellationToken);

    public static async Task<bool> EnabledAsync(SignInMethodResolver methods, ISettingProvider settings, CancellationToken cancellationToken) =>
        await EnabledAsync(await methods.ResolveAsync(cancellationToken), settings, cancellationToken);
}
