using Coworkee.Contracts.Configuration;
using Microsoft.Extensions.Options;

namespace Coworkee.AuthServer.External;

/// <summary>
/// Stops the auth server at start when a provider of the code or configuration cannot work: an empty scheme, one with a comma or blanks at its ends,
/// "password", two schemes that differ only in case, a type without its handler. Every scheme that worked before keeps starting.
/// </summary>
internal sealed class ExternalProviderValidation(IEnumerable<ExternalSchemeHandler> handlers) : IValidateOptions<AuthServerOptions>
{
    private readonly HashSet<ExternalProviderType> _types = [.. handlers.Select(h => h.Type)];

    public ValidateOptionsResult Validate(string? name, AuthServerOptions options)
    {
        var failures = new List<string>();
        var enabled = options.External.Providers.Where(p => p.Value.Enabled).ToList();
        foreach (var (scheme, provider) in enabled)
        {
            if (scheme.Equals(SignInMethodKeys.Password, StringComparison.OrdinalIgnoreCase) || !SignInMethodKeys.IsValid(scheme))
            {
                failures.Add($"Sign-in provider '{scheme}' needs another scheme: not empty, without commas or blanks at its ends, and not '{SignInMethodKeys.Password}'.");
            }

            if (!_types.Contains(provider.Type))
            {
                failures.Add($"Sign-in provider '{scheme}' is of type {provider.Type}, which needs the package Coworkee.Auth.OAuth: reference it and depend on CoworkeeAuthOAuthModule.");
            }
        }

        failures.AddRange(enabled.GroupBy(p => p.Key, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1)
            .Select(g => $"Sign-in providers {string.Join(", ", g.Select(p => $"'{p.Key}'"))} have the same scheme apart from the case: rename all but one."));

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }
}
