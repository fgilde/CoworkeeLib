namespace Coworkee.Contracts.Captcha;

public static class CaptchaSettings
{
    /// <summary>The provider configuration (its id) on the password sign-in form; empty: none. Global, an organisation's own value wins where the page knows the organisation.</summary>
    public const string SignIn = "Captcha.SignIn";

    /// <summary>The provider configuration (its id) on the registration's submit; empty: none. Global and per organisation like <see cref="SignIn"/>.</summary>
    public const string Registration = "Captcha.Registration";

    /// <summary>True lets a sign-in or registration pass while the provider cannot be reached; false (default) refuses it.</summary>
    public const string FailOpen = "Captcha.FailOpen";

    /// <summary>The provider configurations, encrypted as a whole; read and written only through the captcha API, which never returns a secret key.</summary>
    public const string Providers = "Captcha.Providers";

    /// <summary>The reCAPTCHA v3 action of the sign-in form.</summary>
    public const string SignInAction = "login";

    /// <summary>The reCAPTCHA v3 action of the registration.</summary>
    public const string RegistrationAction = "register";

    /// <summary>The reCAPTCHA v3 action of the admin page's test.</summary>
    public const string TestAction = "test";

    public const double DefaultScoreThreshold = 0.5;
}

/// <summary>Why a captcha did not pass.</summary>
public static class CaptchaFailures
{
    public const string MissingToken = "missing-token";

    /// <summary>The provider refused the token (unsolved, expired, used twice, forged, other site key).</summary>
    public const string Rejected = "rejected";

    /// <summary>reCAPTCHA v3 scored below the threshold.</summary>
    public const string LowScore = "low-score";

    /// <summary>reCAPTCHA v3 solved for another action.</summary>
    public const string WrongAction = "wrong-action";

    /// <summary>The provider did not answer in time or not as expected; refused unless <see cref="CaptchaSettings.FailOpen"/> is on.</summary>
    public const string Unavailable = "unavailable";
}
