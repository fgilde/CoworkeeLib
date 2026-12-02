namespace Coworkee.Contracts.Auditing;

/// <summary>Reasons of failed security log entries that other parts of the app look for.</summary>
public static class SecurityReasons
{
    /// <summary>A sign-in or registration refused because its captcha did not pass (details: the failure, never the token).</summary>
    public const string CaptchaFailed = "CaptchaFailed";
}
