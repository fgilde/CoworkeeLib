using Coworkee.Contracts.Configuration;
using Coworkee.Settings;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Coworkee.AuthServer.External;

/// <summary>The sign-in methods in force on this auth server: the providers it offers, filtered by the stored selection (<see cref="SignInMethodRules"/>).</summary>
public sealed partial class SignInMethodResolver(
    ExternalSchemes schemes, ISettingProvider settings, ISettingDefinitionManager definitions, IOptions<AuthServerOptions> options, ILogger<SignInMethodResolver> logger)
{
    // the stored selection last warned about: the warning comes once per change, not with every page
    private static string? _warned;

    public async Task<SignInMethodSet> ResolveAsync(CancellationToken cancellationToken)
    {
        var available = (await schemes.GetAsync(cancellationToken)).Select(p => p.Scheme).ToList();
        var methods = await ResolveAsync(available, settings, definitions, options.Value.External, cancellationToken);
        if (methods.PasswordForced && await settings.GetAsync(AuthSettings.SignInMethods, cancellationToken) is { } stored && Interlocked.Exchange(ref _warned, stored) != stored)
        {
            LogPasswordForced(stored);
        }

        return methods;
    }

    internal static async Task<SignInMethodSet> ResolveAsync(
        IReadOnlyList<string> available, ISettingProvider settings, ISettingDefinitionManager definitions, ExternalLoginOptions external, CancellationToken cancellationToken)
    {
        var (stored, legacy) = await StoredAsync(settings, definitions, cancellationToken);
        return SignInMethodRules.Resolve(available, stored, legacy, external.Mode, external.ModeOverride);
    }

    /// <summary>The stored selection and the stored login mode (null when undefined, unset or no mode name), wherever the settings are read.</summary>
    internal static async Task<(string? Stored, LoginMode? Legacy)> StoredAsync(ISettingProvider settings, ISettingDefinitionManager definitions, CancellationToken cancellationToken)
    {
        var stored = definitions.Find(AuthSettings.SignInMethods) is null ? null : await settings.GetAsync(AuthSettings.SignInMethods, cancellationToken);
        var legacy = definitions.Find(AuthSettings.LoginMode) is null ? null : await settings.GetAsync(AuthSettings.LoginMode, cancellationToken);
        return (stored, legacy is not null && Enum.GetNames<LoginMode>().Contains(legacy) ? Enum.Parse<LoginMode>(legacy) : null);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "None of the sign-in methods {Selection} works, so the password stays on.")]
    private partial void LogPasswordForced(string selection);
}
