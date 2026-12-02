using System.Net.Http.Json;
using System.Text.Json;
using Coworkee.Contracts.Captcha;
using Coworkee.Settings;
using Microsoft.Extensions.Logging;

namespace Coworkee.Account.Captcha;

public enum CaptchaUse
{
    SignIn,
    Registration,
}

/// <summary>What a page renders: the provider type, its public site key, the reCAPTCHA v3 action, the script and the form field (in <see cref="Info"/>).</summary>
public sealed record CaptchaChallenge(CaptchaProviderType Type, string SiteKey, string Action, CaptchaProviderInfo Info)
{
    public string ScriptUrl => Info.ScriptFor(SiteKey);
}

/// <summary>
/// <see cref="Failure"/> is one of <see cref="CaptchaFailures"/>; with <see cref="Succeeded"/> it can only be <see cref="CaptchaFailures.Unavailable"/>
/// (passed because <see cref="CaptchaSettings.FailOpen"/> is on). <see cref="Score"/> is what reCAPTCHA v3 answered.
/// </summary>
public sealed record CaptchaResult(bool Succeeded, string? Failure = null, double? Score = null)
{
    public static readonly CaptchaResult NotRequired = new(true);
}

/// <summary>
/// Which captcha a form shows and the server-side check of its token with the provider. The choice follows the settings of the current organisation
/// (none before sign-in, so the global choice); a disabled or deleted configuration shows none. A provider that does not answer within
/// <see cref="Timeout"/> refuses the token unless <see cref="CaptchaSettings.FailOpen"/> is on.
/// </summary>
public sealed class CaptchaVerifier(CaptchaProviders providers, ISettingProvider settings, IHttpClientFactory http, ILogger<CaptchaVerifier> logger)
{
    public const string HttpClientName = "Coworkee.Captcha";

    public const int MaxTokenLength = 10_000;

    public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);

    public async Task<CaptchaChallenge?> GetChallengeAsync(CaptchaUse use, CancellationToken cancellationToken = default) =>
        await FindAsync(use, cancellationToken) is { } provider ? new CaptchaChallenge(provider.Type, provider.SiteKey, Action(use), provider.Info) : null;

    /// <summary>Checks the token of a form; passes at once when the form has no captcha.</summary>
    public async Task<CaptchaResult> VerifyAsync(CaptchaUse use, string? token, string? remoteIp, CancellationToken cancellationToken = default) =>
        await FindAsync(use, cancellationToken) is { } provider ? await VerifyAsync(provider, token, remoteIp, Action(use), cancellationToken) : CaptchaResult.NotRequired;

    public async Task<CaptchaResult> VerifyAsync(CaptchaProviderConfig provider, string? token, string? remoteIp, string action, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(token))
        {
            return new CaptchaResult(false, CaptchaFailures.MissingToken);
        }

        if (token.Length > MaxTokenLength)
        {
            return new CaptchaResult(false, CaptchaFailures.Rejected);
        }

        JsonElement answer;
        try
        {
            using var request = Request(provider, token, remoteIp);
            using var response = await http.CreateClient(HttpClientName).SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                logger.LogWarning("Captcha provider {Provider} ({Type}) answered {Status}", provider.Name, provider.Type, (int)response.StatusCode);
                return await UnavailableAsync(cancellationToken);
            }

            answer = await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken);
            if (answer.ValueKind != JsonValueKind.Object)
            {
                throw new JsonException("The answer is no JSON object.");
            }
        }
        catch (Exception exception) when (exception is HttpRequestException or JsonException or NotSupportedException
                                          || (exception is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            logger.LogWarning(exception, "Captcha provider {Provider} ({Type}) could not be reached", provider.Name, provider.Type);
            return await UnavailableAsync(cancellationToken);
        }

        var score = answer.TryGetProperty("score", out var s) && s.ValueKind == JsonValueKind.Number ? s.GetDouble() : (double?)null;
        if (!answer.TryGetProperty("success", out var success) || success.ValueKind != JsonValueKind.True)
        {
            logger.LogInformation("Captcha provider {Provider} ({Type}) refused a token: {Answer}", provider.Name, provider.Type, Errors(answer));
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

    private async Task<CaptchaProviderConfig?> FindAsync(CaptchaUse use, CancellationToken cancellationToken) =>
        Guid.TryParse(await settings.GetAsync(use == CaptchaUse.SignIn ? CaptchaSettings.SignIn : CaptchaSettings.Registration, cancellationToken), out var id)
        && await providers.FindAsync(id, cancellationToken) is { Enabled: true } provider
            ? provider
            : null;

    private static string Action(CaptchaUse use) => use == CaptchaUse.SignIn ? CaptchaSettings.SignInAction : CaptchaSettings.RegistrationAction;

    private async Task<CaptchaResult> UnavailableAsync(CancellationToken cancellationToken) =>
        new(await settings.GetAsync<bool>(CaptchaSettings.FailOpen, cancellationToken), CaptchaFailures.Unavailable);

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

        return new HttpRequestMessage(HttpMethod.Post, url) { Content = new FormUrlEncodedContent(fields) };
    }

    // the error codes only, never the token
    private static string Errors(JsonElement answer) =>
        answer.TryGetProperty("error-codes", out var codes) ? codes.GetRawText()
        : answer.TryGetProperty("error", out var error) && error.ValueKind == JsonValueKind.Object && error.TryGetProperty("error_code", out var code) ? code.GetRawText()
        : "no error code";
}
