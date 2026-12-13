using AspNet.Security.OAuth.Apple;
using AspNet.Security.OAuth.Discord;
using AspNet.Security.OAuth.GitHub;
using AspNet.Security.OAuth.Spotify;
using Coworkee.AuthServer.External;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.OAuth;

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
        SetScopes(o, p);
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
