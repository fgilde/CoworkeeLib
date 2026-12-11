using System.Net.Http.Json;
using System.Text.Json;
using Coworkee.Contracts.Captcha;
using Coworkee.Contracts.Settings;
using Coworkee.Settings;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http;
using Microsoft.Extensions.Logging;

namespace Coworkee.Account.Captcha;

public enum CaptchaUse
{
    SignIn,
    Registration,

    /// <summary>Anonymous widgets on other sites (<see cref="CaptchaSettings.Widgets"/>, global only).</summary>
    Widget,
}

/// <summary>
/// What a page renders: the provider type, its public site key, the reCAPTCHA v3 action, the script and the form field (in <see cref="Info"/>); for the
/// self-hosted <see cref="CaptchaProviderType.ProofOfWork"/> a fresh puzzle instead of key and script.
/// </summary>
public sealed record CaptchaChallenge(CaptchaProviderType Type, string SiteKey, string Action, CaptchaProviderInfo Info, ProofOfWorkChallenge? ProofOfWork = null)
{
    public string ScriptUrl => Info.ScriptFor(SiteKey);
}

/// <summary>
/// <see cref="Failure"/> is one of <see cref="CaptchaFailures"/>; with <see cref="Succeeded"/> it can only be <see cref="CaptchaFailures.Unavailable"/> or
/// <see cref="CaptchaFailures.Misconfigured"/> (passed because <see cref="CaptchaSettings.FailOpen"/> is on). <see cref="Score"/> is what reCAPTCHA v3 answered.
/// </summary>
public sealed record CaptchaResult(bool Succeeded, string? Failure = null, double? Score = null)
{
    public static readonly CaptchaResult NotRequired = new(true);
}

/// <summary>
/// Which captcha a form shows and the server-side check of its token with the provider. The choice is the tenant's own where the page knows the
/// tenant and it chose one (empty inherits), else the global one; empty or a disabled configuration shows none. A chosen configuration that cannot be
/// found or read, a provider that does not answer within <see cref="Timeout"/> and a provider that refuses the configuration (wrong secret or site key)
/// refuse the token unless <see cref="CaptchaSettings.FailOpen"/> is on. The configuration value <see cref="DisabledKey"/> turns captchas off
/// regardless of the settings: the way back in when no administrator can sign in. The self-hosted <see cref="CaptchaProviderType.ProofOfWork"/> asks no
/// provider: the server checks its own signature, the expiry, the action and the solution, and takes each puzzle once (<see cref="HybridCache"/> as a
/// <see cref="Realtime.CoworkeeRedis.Shared"/> entry: with Redis across instances, without Redis once per instance).
/// </summary>
public sealed class CaptchaVerifier(
    CaptchaProviders providers, ISettingProvider settings, IHttpClientFactory http, IConfiguration configuration, HybridCache cache, TimeProvider clock, ILogger<CaptchaVerifier> logger)
{
    public const string HttpClientName = "Coworkee.Captcha";

    /// <summary>Configuration switch (e.g. environment variable <c>Coworkee__Captcha__Disabled=true</c>) that turns every captcha off.</summary>
    public const string DisabledKey = "Coworkee:Captcha:Disabled";

    public const int MaxTokenLength = 10_000;

    public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);

    // a wrong secret or site key: the admin's mistake, not the visitor's. reCAPTCHA, Turnstile and hCaptcha codes, then Friendly Captcha's
    // (https://developer.friendlycaptcha.com/docs/v2/api/siteverify: missing or wrong API key, wrong site key; bad_request and response_* are the request's)
    private static readonly HashSet<string> ConfigurationErrors =
    [
        "missing-input-secret", "invalid-input-secret", "sitekey-secret-mismatch", "invalid-parsed-secret", "invalid-widget-id",
        "auth_required", "auth_invalid", "sitekey_invalid",
    ];

    /// <summary>The verify client: 5 s, no retries and no circuit breaker of an app's default handlers (a token is single use; a retry is refused as a duplicate).</summary>
    internal static void AddHttpClient(IServiceCollection services)
    {
        services.AddHttpClient(HttpClientName, client => client.Timeout = Timeout);
        services.PostConfigure<HttpClientFactoryOptions>(HttpClientName, options => options.HttpMessageHandlerBuilderActions.Add(builder => builder.AdditionalHandlers.Clear()));
    }

    public async Task<CaptchaChallenge?> GetChallengeAsync(CaptchaUse use, CancellationToken cancellationToken = default) =>
        !Disabled && await FindAsync(use, cancellationToken) is { Provider: { } provider } ? Challenge(provider, Action(use)) : null;

    /// <summary>
    /// The admin page's test of a stored <see cref="CaptchaProviderType.ProofOfWork"/> configuration: a puzzle with the action
    /// <see cref="CaptchaSettings.TestAction"/>, which no form accepts; null for another type or an unknown id.
    /// </summary>
    public async Task<CaptchaChallenge?> GetTestChallengeAsync(Guid providerId, CancellationToken cancellationToken = default) =>
        await providers.FindAsync(providerId, cancellationToken) is { Type: CaptchaProviderType.ProofOfWork } provider ? Challenge(provider, CaptchaSettings.TestAction) : null;

    private CaptchaChallenge Challenge(CaptchaProviderConfig provider, string action) => new(provider.Type, provider.SiteKey, action, provider.Info,
        provider.Type == CaptchaProviderType.ProofOfWork ? ProofOfWork.Create(provider.SecretKey ?? string.Empty, provider.EffectiveDifficulty, action, clock.GetUtcNow()) : null);

    /// <summary>Checks the token of a form; passes at once when the form has no captcha.</summary>
    public async Task<CaptchaResult> VerifyAsync(CaptchaUse use, string? token, string? remoteIp, CancellationToken cancellationToken = default)
    {
        if (Disabled)
        {
            logger.LogWarning("Captchas are turned off by the configuration value {Key}", DisabledKey);
            return CaptchaResult.NotRequired;
        }

        return await FindAsync(use, cancellationToken) switch
        {
            { Provider: { } provider } => await VerifyAsync(provider, token, remoteIp, Action(use), cancellationToken),
            { Unreadable: true } => await ProviderFailureAsync(CaptchaFailures.Unavailable, cancellationToken),
            _ => CaptchaResult.NotRequired,
        };
    }

    internal async Task<CaptchaResult> VerifyAsync(CaptchaProviderConfig provider, string? token, string? remoteIp, string action, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(token))
        {
            return new CaptchaResult(false, CaptchaFailures.MissingToken);
        }

        if (token.Length > MaxTokenLength)
        {
            return new CaptchaResult(false, CaptchaFailures.Rejected);
        }

        if (provider.Type == CaptchaProviderType.ProofOfWork)
        {
            return await VerifyProofOfWorkAsync(provider, token, action, cancellationToken);
        }

        JsonElement answer;
        int status;
        try
        {
            using var request = Request(provider, token, remoteIp);
            using var response = await http.CreateClient(HttpClientName).SendAsync(request, cancellationToken);
            status = (int)response.StatusCode;
            // rate limiting (429) and server errors are outages. Other client errors are about the request, which carries the visitor's token: refused,
            // unless their codes blame the keys (Turnstile answers a wrong secret with 400 and its codes, Friendly Captcha a wrong API or site key with
            // 400/401). Never an outage: FailOpen would then let a bot through with any token the provider answers with 400
            var clientError = status is >= 400 and < 500 and not 429;
            if (!response.IsSuccessStatusCode && !clientError)
            {
                logger.LogWarning("Captcha provider {Provider} ({Type}) answered {Status}", provider.Name, provider.Type, status);
                return await ProviderFailureAsync(CaptchaFailures.Unavailable, cancellationToken);
            }

            answer = clientError ? await ReadOrNothingAsync(response.Content, cancellationToken) : await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken);
            if (!clientError && answer.ValueKind != JsonValueKind.Object)
            {
                throw new JsonException($"The answer ({status}) is no verify answer.");
            }
        }
        // anything but the caller's own cancellation is the provider's (or the pipeline's) failure: timeouts, network, circuit breakers, odd answers, a bad stored key
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning(exception, "Captcha provider {Provider} ({Type}) could not be reached", provider.Name, provider.Type);
            return await ProviderFailureAsync(CaptchaFailures.Unavailable, cancellationToken);
        }

        var readable = answer.ValueKind == JsonValueKind.Object;
        var score = readable && answer.TryGetProperty("score", out var s) && s.ValueKind == JsonValueKind.Number ? s.GetDouble() : (double?)null;
        if (status >= 400 || !readable || !answer.TryGetProperty("success", out var success) || success.ValueKind != JsonValueKind.True)
        {
            var codes = readable ? ErrorCodes(answer) : [];
            if (codes.Any(ConfigurationErrors.Contains))
            {
                logger.LogError("Captcha provider {Provider} ({Type}) refused the configuration: {Codes}", provider.Name, provider.Type, string.Join(", ", codes));
                return await ProviderFailureAsync(CaptchaFailures.Misconfigured, cancellationToken);
            }

            logger.LogInformation("Captcha provider {Provider} ({Type}) refused a token ({Status}): {Codes}", provider.Name, provider.Type, status, string.Join(", ", codes));
            return new CaptchaResult(false, CaptchaFailures.Rejected, score);
        }

        if (provider.Type == CaptchaProviderType.ReCaptchaV3)
        {
            // https://developers.google.com/recaptcha/docs/v3#site_verify_response: check the action and act on the score
            if (!answer.TryGetProperty("action", out var solved) || solved.ValueKind != JsonValueKind.String || solved.GetString() != action)
            {
                return new CaptchaResult(false, CaptchaFailures.WrongAction, score);
            }

            if (score is not { } value || value < provider.EffectiveThreshold)
            {
                return new CaptchaResult(false, CaptchaFailures.LowScore, score);
            }
        }

        return new CaptchaResult(true, null, score);
    }

    private async Task<CaptchaResult> VerifyProofOfWorkAsync(CaptchaProviderConfig provider, string token, string action, CancellationToken cancellationToken)
    {
        // the configuration's generated key; without one anybody could sign a puzzle (a damaged configuration): fail closed like a refused configuration
        if (string.IsNullOrEmpty(provider.SecretKey))
        {
            logger.LogError("Captcha provider {Provider} ({Type}) has no key to sign with; save it again", provider.Name, provider.Type);
            return await ProviderFailureAsync(CaptchaFailures.Misconfigured, cancellationToken);
        }

        var now = clock.GetUtcNow();
        var (failure, challenge, expires) = ProofOfWork.Check(provider.SecretKey, token, action, now);
        if (failure is not null)
        {
            return new CaptchaResult(false, failure);
        }

        // each puzzle once: the first caller creates the entry (HybridCache runs one factory per key at a time in an instance), every later one finds
        // it. Shared: the entry goes to Redis too (AddCoworkeeRedis keeps entries local unless they ask), so other instances find it; without Redis
        // each instance has its own memory and a solution passes once per instance.
        // ponytail: HybridCache writes Redis in the background, so two instances checking the same token within that moment may both pass; a SET NX if that matters
        var first = false;
        var ttl = expires - now;
        await cache.GetOrCreateAsync($"coworkee:captcha:pow:{challenge}", _ =>
        {
            first = true;
            return ValueTask.FromResult(true);
        }, new HybridCacheEntryOptions { Expiration = ttl, LocalCacheExpiration = ttl, Flags = Realtime.CoworkeeRedis.Shared }, cancellationToken: cancellationToken);
        return first ? new CaptchaResult(true) : new CaptchaResult(false, CaptchaFailures.Rejected);
    }

    private bool Disabled => configuration.GetValue<bool>(DisabledKey);

    // empty: no captcha. Anything else names a configuration; one that cannot be found or read (deleted, lost key ring, damaged JSON) fails closed
    private async Task<(CaptchaProviderConfig? Provider, bool Unreadable)> FindAsync(CaptchaUse use, CancellationToken cancellationToken)
    {
        var name = use switch
        {
            CaptchaUse.SignIn => CaptchaSettings.SignIn,
            CaptchaUse.Registration => CaptchaSettings.Registration,
            CaptchaUse.Widget => CaptchaSettings.Widgets,
            _ => throw new ArgumentOutOfRangeException(nameof(use), use, null),
        };
        // a tenant's empty value inherits the global choice, it never opts out of it; the widgets' choice is global only
        var chosen = use != CaptchaUse.Widget
                     && await settings.GetForScopeAsync(name, SettingScope.Tenant, storedOnly: true, cancellationToken) is { } own && !string.IsNullOrWhiteSpace(own)
            ? own
            : await settings.GetForScopeAsync(name, SettingScope.Global, cancellationToken: cancellationToken);
        if (string.IsNullOrWhiteSpace(chosen))
        {
            return (null, false);
        }

        if (!Guid.TryParse(chosen, out var id) || await providers.FindAsync(id, cancellationToken) is not { } provider)
        {
            logger.LogError("{Setting} names the captcha provider {Id}, which cannot be found or read; its form (sign-in, registration or anonymous web component) refuses every submission unless {FailOpen} is on",
                name, chosen, CaptchaSettings.FailOpen);
            return (null, true);
        }

        return provider.Enabled ? (provider, false) : (null, false);
    }

    private static string Action(CaptchaUse use) => use switch
    {
        CaptchaUse.SignIn => CaptchaSettings.SignInAction,
        CaptchaUse.Registration => CaptchaSettings.RegistrationAction,
        CaptchaUse.Widget => CaptchaSettings.WidgetAction,
        _ => throw new ArgumentOutOfRangeException(nameof(use), use, null),
    };

    // availability over locking everyone out: FailOpen decides for outages and for configurations the provider refuses
    private async Task<CaptchaResult> ProviderFailureAsync(string failure, CancellationToken cancellationToken) =>
        new(await settings.GetAsync<bool>(CaptchaSettings.FailOpen, cancellationToken), failure);

    private static HttpRequestMessage Request(CaptchaProviderConfig provider, string token, string? remoteIp)
    {
        var secret = provider.SecretKey ?? string.Empty;
        if (provider.Type == CaptchaProviderType.FriendlyCaptcha)
        {
            // https://developer.friendlycaptcha.com/docs/v2/getting-started/verify: the API key as header, response and site key as JSON
            var friendly = new HttpRequestMessage(HttpMethod.Post, "https://global.frcapi.com/api/v2/captcha/siteverify")
            {
                Content = JsonContent.Create(new { response = token, sitekey = provider.SiteKey }),
            };
            friendly.Headers.Add("X-API-Key", secret);
            return friendly;
        }

        // reCAPTCHA v2/v3 https://developers.google.com/recaptcha/docs/verify, Turnstile https://developers.cloudflare.com/turnstile/get-started/server-side-validation/,
        // hCaptcha https://docs.hcaptcha.com/#verify-the-user-response-server-side: a form with secret, response and the visitor's address
        var url = provider.Type switch
        {
            CaptchaProviderType.Turnstile => "https://challenges.cloudflare.com/turnstile/v0/siteverify",
            CaptchaProviderType.HCaptcha => "https://api.hcaptcha.com/siteverify",
            _ => "https://www.google.com/recaptcha/api/siteverify",
        };
        var fields = new Dictionary<string, string> { ["secret"] = secret, ["response"] = token };
        if (!string.IsNullOrWhiteSpace(remoteIp))
        {
            fields["remoteip"] = remoteIp;
        }

        if (provider.Type == CaptchaProviderType.HCaptcha)
        {
            // hCaptcha refuses tokens solved for another site key of the account
            fields["sitekey"] = provider.SiteKey;
        }

        return new HttpRequestMessage(HttpMethod.Post, url) { Content = new FormUrlEncodedContent(fields) };
    }

    // a client error's body, if it is JSON at all
    private static async Task<JsonElement> ReadOrNothingAsync(HttpContent content, CancellationToken cancellationToken)
    {
        try
        {
            return await content.ReadFromJsonAsync<JsonElement>(cancellationToken);
        }
        catch (Exception exception) when (exception is JsonException or NotSupportedException)
        {
            return default;
        }
    }

    // the error codes only, never the token
    private static IReadOnlyList<string> ErrorCodes(JsonElement answer) =>
        answer.TryGetProperty("error-codes", out var codes) && codes.ValueKind == JsonValueKind.Array
            ? [.. codes.EnumerateArray().Where(c => c.ValueKind == JsonValueKind.String).Select(c => c.GetString()!)]
            : answer.TryGetProperty("error", out var error) && error.ValueKind == JsonValueKind.Object && error.TryGetProperty("error_code", out var code)
              && code.ValueKind == JsonValueKind.String
                ? [code.GetString()!]
                : [];
}
