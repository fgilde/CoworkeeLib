namespace Coworkee.Contracts.Captcha;

public static class CaptchaSettings
{
    /// <summary>
    /// The provider configuration (its id) on the password sign-in form; empty: none. Global; a tenant's own value wins where the page knows the
    /// tenant, an empty one inherits the global choice.
    /// </summary>
    public const string SignIn = "Captcha.SignIn";

    /// <summary>The provider configuration (its id) on the registration's submit; empty: none. Global and per tenant like <see cref="SignIn"/>.</summary>
    public const string Registration = "Captcha.Registration";

    /// <summary>The provider configuration (its id) anonymous widgets ask for before they send a form; empty: none. Global only.</summary>
    public const string Widgets = "Captcha.Widgets";

    /// <summary>True lets a sign-in, registration or widget form pass while the provider cannot be reached or refuses the configuration; false (default) refuses it.</summary>
    public const string FailOpen = "Captcha.FailOpen";

    /// <summary>The provider configurations, encrypted as a whole; read and written only through the captcha API, which never returns a secret key.</summary>
    public const string Providers = "Captcha.Providers";

    /// <summary>The reCAPTCHA v3 action of the sign-in form.</summary>
    public const string SignInAction = "login";

    /// <summary>The reCAPTCHA v3 action of the registration.</summary>
    public const string RegistrationAction = "register";

    /// <summary>The reCAPTCHA v3 action of the widgets.</summary>
    public const string WidgetAction = "widget";

    /// <summary>The reCAPTCHA v3 action of the admin page's test.</summary>
    public const string TestAction = "test";

    public const double DefaultScoreThreshold = 0.5;

    /// <summary>
    /// The proof of work's highest number when the configuration names none: the browser tries half of it on average, about half a second to a second on
    /// a mid-range phone.
    /// </summary>
    public const int DefaultDifficulty = 200_000;

    public const int MinDifficulty = 1_000;

    public const int MaxDifficulty = 10_000_000;

    /// <summary>How long a proof-of-work puzzle is good, in seconds; the page judges it by its own time since the puzzle arrived, never by its clock.</summary>
    public const int ProofOfWorkLifetime = 600;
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

    /// <summary>
    /// The provider did not answer in time or not as expected, or the chosen configuration cannot be found or read; refused unless
    /// <see cref="CaptchaSettings.FailOpen"/> is on.
    /// </summary>
    public const string Unavailable = "unavailable";

    /// <summary>The provider refused the configuration (wrong secret key or site key); refused unless <see cref="CaptchaSettings.FailOpen"/> is on, logged as error.</summary>
    public const string Misconfigured = "misconfigured";
}
