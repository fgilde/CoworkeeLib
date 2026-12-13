using AspNet.Security.OAuth.Apple;
using AspNet.Security.OAuth.Discord;
using AspNet.Security.OAuth.GitHub;
using AspNet.Security.OAuth.Spotify;
using Coworkee.AuthServer.External;
using Coworkee.Contracts.Configuration;
using Coworkee.Core.Modularity;
using Microsoft.AspNetCore.Authentication.OAuth;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace Coworkee.Auth.OAuth;

/// <summary>Sign-in with GitHub, Spotify, Discord and Apple; the OpenID Connect providers are built into the auth server.</summary>
[DependsOn(typeof(Coworkee.AuthServer.CoworkeeAuthStoreModule))]
public sealed class CoworkeeAuthOAuthModule : CoworkeeModule
{
    public override void ConfigureServices(ModuleServiceContext context)
    {
        var services = context.Services;
        services.AddExternalSchemeHandler<GitHubAuthenticationHandler, GitHubAuthenticationOptions>(ExternalProviderType.GitHub, OAuthProviders.ConfigureGitHub);
        services.AddExternalSchemeHandler<SpotifyAuthenticationHandler, SpotifyAuthenticationOptions>(ExternalProviderType.Spotify, OAuthProviders.ConfigureSpotify);
        services.AddExternalSchemeHandler<DiscordAuthenticationHandler, DiscordAuthenticationOptions>(ExternalProviderType.Discord, OAuthProviders.ConfigureDiscord);
        services.AddExternalSchemeHandler<AppleAuthenticationHandler, AppleAuthenticationOptions>(ExternalProviderType.Apple, OAuthProviders.ConfigureApple);

        services.AddOAuthPostConfigure<GitHubAuthenticationOptions, GitHubAuthenticationHandler>();
        services.AddOAuthPostConfigure<SpotifyAuthenticationOptions, SpotifyAuthenticationHandler>();
        services.AddOAuthPostConfigure<DiscordAuthenticationOptions, DiscordAuthenticationHandler>();
        services.AddOAuthPostConfigure<AppleAuthenticationOptions, AppleAuthenticationHandler>();
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IPostConfigureOptions<GitHubAuthenticationOptions>, GitHubPostConfigureOptions>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IPostConfigureOptions<AppleAuthenticationOptions>, ApplePostConfigureOptions>());
        services.AddMemoryCache();
        services.TryAddSingleton(TimeProvider.System);
    }
}

internal static class OAuthRegistration
{
    internal static void AddOAuthPostConfigure<TOptions, THandler>(this IServiceCollection services)
        where TOptions : OAuthOptions, new()
        where THandler : OAuthHandler<TOptions> =>
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IPostConfigureOptions<TOptions>, OAuthPostConfigureOptions<TOptions, THandler>>());
}
