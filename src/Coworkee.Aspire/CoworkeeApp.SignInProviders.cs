using Aspire.Hosting.ApplicationModel;
using Coworkee.Aspire.Settings;
using Coworkee.Contracts.Configuration;

namespace Aspire.Hosting;

public sealed partial class CoworkeeApp
{
    // the auth server alone registers the providers with their secrets; the api gets none of it
    private void AddSignInProviders(IResourceBuilder<ProjectResource> auth)
    {
        foreach (var provider in Options.SignInProviders)
        {
            var scheme = provider.Scheme;
            // running, a provider stays out until all its parameters are set (an unset one would block the start); a deployment takes them as
            // optional parameters, and an empty value leaves the provider incomplete: the auth server does not offer it. Azure Container Apps
            // refuses a secret without a value (ContainerAppSecretInvalid), so there a provider is deployed only with all its values
            var azure = string.Equals(Builder.Configuration[DeployTargetSetting], "azure", StringComparison.OrdinalIgnoreCase);
            if ((!Publishing || azure) && NeededParameters(provider).Any(name => string.IsNullOrEmpty(Builder.Configuration[$"Parameters:{name}"])))
            {
                continue;
            }

            auth.WithSetting(s => s.Coworkee.Auth.External.Providers[scheme].Type, provider.Type.ToString())
                .WithSetting(s => s.Coworkee.Auth.External.Providers[scheme].ClientId, ProviderParameter($"{scheme}-client-id"));
            if (provider.Type == ExternalProviderType.Apple)
            {
                auth.WithSetting(s => s.Coworkee.Auth.External.Providers[scheme].TeamId, ProviderParameter($"{scheme}-team-id"))
                    .WithSetting(s => s.Coworkee.Auth.External.Providers[scheme].KeyId, ProviderParameter($"{scheme}-key-id"))
                    .WithSetting(s => s.Coworkee.Auth.External.Providers[scheme].PrivateKey, ProviderParameter($"{scheme}-private-key", secret: true));
            }
            else
            {
                auth.WithSetting(s => s.Coworkee.Auth.External.Providers[scheme].ClientSecret, ProviderParameter($"{scheme}-client-secret", secret: true));
            }

            if (provider.Type == ExternalProviderType.EntraId)
            {
                if (provider.TenantId is { } tenant)
                {
                    auth.WithSetting(s => s.Coworkee.Auth.External.Providers[scheme].TenantId, tenant);
                }
                else
                {
                    auth.WithSetting(s => s.Coworkee.Auth.External.Providers[scheme].TenantId, ProviderParameter($"{scheme}-tenant-id"));
                }
            }

            if (provider.Type == ExternalProviderType.Auth0)
            {
                if (provider.Domain is { } domain)
                {
                    auth.WithSetting(s => s.Coworkee.Auth.External.Providers[scheme].Domain, domain);
                }
                else
                {
                    auth.WithSetting(s => s.Coworkee.Auth.External.Providers[scheme].Domain, ProviderParameter($"{scheme}-domain"));
                }
            }

            if (provider.DisplayName is { } name)
            {
                auth.WithSetting(s => s.Coworkee.Auth.External.Providers[scheme].DisplayName, name);
            }

            if (provider.ButtonLabel is { } label)
            {
                auth.WithSetting(s => s.Coworkee.Auth.External.Providers[scheme].ButtonLabel, label);
            }

            if (provider.TrustEmail)
            {
                auth.WithSetting(s => s.Coworkee.Auth.External.Providers[scheme].TrustEmail, true);
            }
        }
    }

    private IResourceBuilder<ParameterResource> ProviderParameter(string name, bool secret = false) => DeployParameter(name, secret, optional: true);

    private static IEnumerable<string> NeededParameters(CoworkeeSignInProvider provider)
    {
        var scheme = provider.Scheme;
        yield return $"{scheme}-client-id";
        if (provider.Type == ExternalProviderType.Apple)
        {
            yield return $"{scheme}-team-id";
            yield return $"{scheme}-key-id";
            yield return $"{scheme}-private-key";
        }
        else
        {
            yield return $"{scheme}-client-secret";
        }

        if (provider.Type == ExternalProviderType.EntraId && provider.TenantId is null)
        {
            yield return $"{scheme}-tenant-id";
        }

        if (provider.Type == ExternalProviderType.Auth0 && provider.Domain is null)
        {
            yield return $"{scheme}-domain";
        }
    }
}
