using Coworkee.Contracts.Captcha;

namespace Coworkee.Contracts.Widgets;

/// <summary>
/// The captcha anonymous widgets show before they send a form: the provider type, its public site key, the reCAPTCHA v3 action and the script;
/// for <see cref="CaptchaProviderType.ProofOfWork"/> the puzzle instead (a fresh one per call, no script).
/// </summary>
public sealed record WidgetCaptchaDto(CaptchaProviderType Type, string SiteKey, string Action, string ScriptUrl, ProofOfWorkChallenge? ProofOfWork = null)
{
    /// <summary>The request header that carries the solved token.</summary>
    public const string Header = "X-Captcha-Token";
}
