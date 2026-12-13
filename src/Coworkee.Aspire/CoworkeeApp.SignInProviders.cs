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
            // running, a provider without its client id stays out; a deployment asks for it and an empty value leaves the provider incomplete
            if (!Publishing && string.IsNullOrEmpty(Builder.Configuration[$"Parameters:{scheme}-client-id"]))
            {
                continue;
            }

            auth.WithSetting(s => s.Coworkee.Auth.External.Providers[scheme].Type, provider.Type.ToString())
                .WithSetting(s => s.Coworkee.Auth.External.Providers[scheme].ClientId, DeployParameter($"{scheme}-client-id"));
            if (provider.Type == ExternalProviderType.Apple)
            {
                auth.WithSetting(s => s.Coworkee.Auth.External.Providers[scheme].TeamId, DeployParameter($"{scheme}-team-id"))
                    .WithSetting(s => s.Coworkee.Auth.External.Providers[scheme].KeyId, DeployParameter($"{scheme}-key-id"))
                    .WithSetting(s => s.Coworkee.Auth.External.Providers[scheme].PrivateKey, DeployParameter($"{scheme}-private-key", secret: true));
            }
            else
            {
                auth.WithSetting(s => s.Coworkee.Auth.External.Providers[scheme].ClientSecret, DeployParameter($"{scheme}-client-secret", secret: true));
            }

            if (provider.Type == ExternalProviderType.EntraId)
            {
                if (provider.TenantId is { } tenant)
                {
                    auth.WithSetting(s => s.Coworkee.Auth.External.Providers[scheme].TenantId, tenant);
                }
                else
                {
                    auth.WithSetting(s => s.Coworkee.Auth.External.Providers[scheme].TenantId, DeployParameter($"{scheme}-tenant-id"));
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
                    auth.WithSetting(s => s.Coworkee.Auth.External.Providers[scheme].Domain, DeployParameter($"{scheme}-domain"));
                }
            }

            if (provider.DisplayName is { } name)
            {
                auth.WithSetting(s => s.Coworkee.Auth.External.Providers[scheme].DisplayName, name);
            }

            if (provider.TrustEmail)
            {
                auth.WithSetting(s => s.Coworkee.Auth.External.Providers[scheme].TrustEmail, true);
            }
        }
    }
}
