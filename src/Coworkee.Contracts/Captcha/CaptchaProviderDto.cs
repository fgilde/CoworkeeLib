namespace Coworkee.Contracts.Captcha;

/// <summary>A provider configuration as the admin page shows it: the secret key never leaves the server, <see cref="HasSecret"/> tells whether one is stored.</summary>
public sealed record CaptchaProviderDto(Guid Id, string Name, CaptchaProviderType Type, string SiteKey, bool HasSecret, double? ScoreThreshold, bool Enabled);

/// <summary>
/// A provider configuration to create or change. <see cref="SecretKey"/> empty keeps the stored key (a new configuration and a changed type need one);
/// <see cref="ScoreThreshold"/> applies to reCAPTCHA v3 only (empty: <see cref="CaptchaSettings.DefaultScoreThreshold"/>).
/// </summary>
public sealed record CaptchaProviderRequest(string Name, CaptchaProviderType Type, string SiteKey, string? SecretKey = null, double? ScoreThreshold = null, bool Enabled = true);

/// <summary>A token solved in the admin page (reCAPTCHA v3 with the action <see cref="CaptchaSettings.TestAction"/>) to verify against a stored configuration.</summary>
public sealed record CaptchaTestRequest(string Token);

/// <summary><see cref="Failure"/> is one of <see cref="CaptchaFailures"/>; <see cref="Score"/> what reCAPTCHA v3 answered.</summary>
public sealed record CaptchaTestResultDto(bool Succeeded, string? Failure, double? Score);
