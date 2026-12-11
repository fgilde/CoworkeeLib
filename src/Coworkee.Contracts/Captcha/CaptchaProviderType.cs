using System.Text.Json.Serialization;

namespace Coworkee.Contracts.Captcha;

[JsonConverter(typeof(JsonStringEnumConverter<CaptchaProviderType>))]
public enum CaptchaProviderType
{
    /// <summary>Google reCAPTCHA v2, the "I'm not a robot" checkbox.</summary>
    ReCaptchaV2,

    /// <summary>Google reCAPTCHA v3: invisible, the provider answers with a score that must reach the configured threshold.</summary>
    ReCaptchaV3,

    /// <summary>Cloudflare Turnstile.</summary>
    Turnstile,

    /// <summary>hCaptcha.</summary>
    HCaptcha,

    /// <summary>Friendly Captcha (v2 API).</summary>
    FriendlyCaptcha,

    /// <summary>
    /// Proof of work, self-hosted: the browser finds the number of a SHA-256 puzzle the server signed (the ALTCHA scheme); no third party, no keys from
    /// outside, nothing loaded from elsewhere. The difficulty is <see cref="CaptchaProviderRequest.Difficulty"/>.
    /// </summary>
    ProofOfWork,
}
