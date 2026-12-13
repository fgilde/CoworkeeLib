using AspNet.Security.OAuth.Apple;
using AspNet.Security.OAuth.Discord;
using AspNet.Security.OAuth.GitHub;
using AspNet.Security.OAuth.Spotify;
using Coworkee.AuthServer.External;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.OAuth;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;

namespace Coworkee.Auth.OAuth;

/// <summary>Sets up the options of the handlers from a stored sign-in provider.</summary>
internal static class OAuthProviders
{
    internal static void ConfigureGitHub(GitHubAuthenticationOptions o, EffectiveProvider p) => Configure(o, p);

    internal static void ConfigureSpotify(SpotifyAuthenticationOptions o, EffectiveProvider p) => Configure(o, p);

    internal static void ConfigureDiscord(DiscordAuthenticationOptions o, EffectiveProvider p)
    {
        Configure(o, p);
        o.ClaimActions.MapJsonKey("email_verified", "verified");
    }

    internal static void ConfigureApple(AppleAuthenticationOptions o, EffectiveProvider p)
    {
        var options = p.Options;
        ExternalProviderPresets.ConfigureRemote(o, p.Scheme);
        o.ClientId = options.ClientId!;
        o.TeamId = options.TeamId!;
        o.KeyId = options.KeyId!;
        o.GenerateClientSecret = true;
        var pem = options.PrivateKey!;
        o.PrivateKey = (_, _) => Task.FromResult(pem.AsMemory());
        o.ClientSecretGenerator = IsolatedGenerator();
        SetScopes(o, p);
    }

    // The package caches client secrets by team, client and key id in the app's memory cache, for months: a key replaced under the same ids would keep
    // signing with the old one. Each configuration of a provider gets a cache of its own, so an edit signs anew.
    // ponytail: the cache is never disposed; options are rebuilt only when an admin edits the provider.
    private static AppleClientSecretGenerator IsolatedGenerator()
    {
        var scratch = new AppleAuthenticationOptions();
        new ApplePostConfigureOptions(new MemoryCache(new MemoryCacheOptions()), TimeProvider.System, NullLoggerFactory.Instance).PostConfigure(null, scratch);
        return scratch.ClientSecretGenerator;
    }

    private static void Configure(OAuthOptions o, EffectiveProvider p)
    {
        ExternalProviderPresets.ConfigureRemote(o, p.Scheme);
        o.ClientId = p.Options.ClientId!;
        o.ClientSecret = p.Options.ClientSecret!;
        o.SaveTokens = false;
        SetScopes(o, p);
    }

    private static void SetScopes(OAuthOptions o, EffectiveProvider p)
    {
        o.Scope.Clear();
        foreach (var scope in ExternalProviderPresets.Scopes(p.Options))
        {
            o.Scope.Add(scope);
        }
    }
}
