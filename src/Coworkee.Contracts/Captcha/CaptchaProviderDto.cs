namespace Coworkee.Contracts.Captcha;

/// <summary>
/// A provider configuration as the admin page shows it: the secret key never leaves the server, <see cref="HasSecret"/> tells whether one is stored.
/// <see cref="Difficulty"/> applies to <see cref="CaptchaProviderType.ProofOfWork"/> only (empty: <see cref="CaptchaSettings.DefaultDifficulty"/>).
/// </summary>
public sealed record CaptchaProviderDto(Guid Id, string Name, CaptchaProviderType Type, string SiteKey, bool HasSecret, double? ScoreThreshold, bool Enabled, int? Difficulty = null);

/// <summary>
/// A provider configuration to create or change. <see cref="SecretKey"/> empty keeps the stored key (a new configuration and a changed type need one);
/// <see cref="ScoreThreshold"/> applies to reCAPTCHA v3 only (empty: <see cref="CaptchaSettings.DefaultScoreThreshold"/>). <see cref="CaptchaProviderType.ProofOfWork"/>
/// takes no keys (site key and secret key are ignored; the server generates the key it signs with) and <see cref="Difficulty"/>: the highest number the browser
/// may have to try, from <see cref="CaptchaSettings.MinDifficulty"/> to <see cref="CaptchaSettings.MaxDifficulty"/> (empty: <see cref="CaptchaSettings.DefaultDifficulty"/>).
/// </summary>
public sealed record CaptchaProviderRequest(string Name, CaptchaProviderType Type, string SiteKey, string? SecretKey = null, double? ScoreThreshold = null, bool Enabled = true,
    int? Difficulty = null);

/// <summary>A token solved in the admin page (reCAPTCHA v3 with the action <see cref="CaptchaSettings.TestAction"/>) to verify against a stored configuration.</summary>
public sealed record CaptchaTestRequest(string Token);

/// <summary><see cref="Failure"/> is one of <see cref="CaptchaFailures"/>; <see cref="Score"/> what reCAPTCHA v3 answered.</summary>
public sealed record CaptchaTestResultDto(bool Succeeded, string? Failure, double? Score);
