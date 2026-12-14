using Coworkee.Contracts.Configuration;
using Microsoft.Extensions.Options;

namespace Coworkee.AuthServer.External;

/// <summary>Stops the auth server at start when a provider of the code or configuration cannot work: a scheme that is no sign-in method key, a type without its handler.</summary>
internal sealed class ExternalProviderValidation(IEnumerable<ExternalSchemeHandler> handlers) : IValidateOptions<AuthServerOptions>
{
    private readonly HashSet<ExternalProviderType> _types = [.. handlers.Select(h => h.Type)];

    public ValidateOptionsResult Validate(string? name, AuthServerOptions options)
    {
        var failures = new List<string>();
        foreach (var (scheme, provider) in options.External.Providers.Where(p => p.Value.Enabled))
        {
            if (scheme.Equals(SignInMethodKeys.Password, StringComparison.OrdinalIgnoreCase) || !SignInMethodKeys.IsValid(scheme))
            {
                failures.Add($"Sign-in provider '{scheme}' needs another scheme: starting with a letter, 2 to 50 letters, digits, dots, underscores and hyphens, and not '{SignInMethodKeys.Password}'.");
            }

            if (!_types.Contains(provider.Type))
            {
                failures.Add($"Sign-in provider '{scheme}' is of type {provider.Type}, which needs the package Coworkee.Auth.OAuth: reference it and depend on CoworkeeAuthOAuthModule.");
            }
        }

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }
}
