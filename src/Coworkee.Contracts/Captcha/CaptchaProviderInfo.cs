namespace Coworkee.Contracts.Captcha;

/// <summary>
/// What the browser needs of a provider type: the widget script, the element class it renders into (none for the invisible reCAPTCHA v3), the form field
/// that carries the token and the origins the content security policy has to allow per directive.
/// </summary>
public sealed record CaptchaProviderInfo(
    CaptchaProviderType Type,
    string DisplayName,
    string ScriptUrl,
    string? WidgetClass,
    string ResponseField,
    IReadOnlyList<string> ScriptSources,
    IReadOnlyList<string> FrameSources,
    IReadOnlyList<string> ConnectSources,
    IReadOnlyList<string> StyleSources)
{
    // https://developers.google.com/recaptcha/docs/faq#im-using-content-security-policy-csp-on-my-website.-how-can-i-configure-it-to-work-with-recaptcha
    private static readonly string[] GoogleScripts = ["https://www.google.com/recaptcha/", "https://www.gstatic.com/recaptcha/"];
    private static readonly string[] GoogleFrames = ["https://www.google.com/recaptcha/", "https://recaptcha.google.com/recaptcha/"];

    // the widget script reports to www.google.com/recaptcha/api2/clr by fetch (seen in a real browser; refused, the console fills with CSP errors)
    private static readonly string[] GoogleConnect = ["https://www.google.com/recaptcha/"];

    // https://docs.hcaptcha.com/#content-security-policy-settings
    private static readonly string[] HCaptchaOrigins = ["https://hcaptcha.com", "https://*.hcaptcha.com"];

    public static IReadOnlyList<CaptchaProviderInfo> All { get; } =
    [
        // https://developers.google.com/recaptcha/docs/display
        new(CaptchaProviderType.ReCaptchaV2, "Google reCAPTCHA v2", "https://www.google.com/recaptcha/api.js", "g-recaptcha", "g-recaptcha-response",
            GoogleScripts, GoogleFrames, GoogleConnect, []),

        // https://developers.google.com/recaptcha/docs/v3: api.js?render=<site key>, grecaptcha.execute(siteKey, { action }) gives the token
        new(CaptchaProviderType.ReCaptchaV3, "Google reCAPTCHA v3", "https://www.google.com/recaptcha/api.js", null, "g-recaptcha-response",
            GoogleScripts, GoogleFrames, GoogleConnect, []),

        // https://developers.cloudflare.com/turnstile/get-started/client-side-rendering/
        new(CaptchaProviderType.Turnstile, "Cloudflare Turnstile", "https://challenges.cloudflare.com/turnstile/v0/api.js", "cf-turnstile", "cf-turnstile-response",
            ["https://challenges.cloudflare.com"], ["https://challenges.cloudflare.com"], [], []),

        // https://docs.hcaptcha.com/
        new(CaptchaProviderType.HCaptcha, "hCaptcha", "https://js.hcaptcha.com/1/api.js", "h-captcha", "h-captcha-response",
            HCaptchaOrigins, HCaptchaOrigins, HCaptchaOrigins, HCaptchaOrigins),

        // https://developer.friendlycaptcha.com/docs/v2/getting-started/install (module script; site.compat.min.js for browsers without modules)
        // and https://developer.friendlycaptcha.com/docs/v2/guides/csp (frame-src *.frcapi.com; the widget talks to the same API)
        new(CaptchaProviderType.FriendlyCaptcha, "Friendly Captcha", "https://cdn.jsdelivr.net/npm/@friendlycaptcha/sdk@1.1.5/site.min.js", "frc-captcha",
            "frc-captcha-response", ["https://cdn.jsdelivr.net/npm/@friendlycaptcha/"], ["https://*.frcapi.com"], ["https://*.frcapi.com"], []),

        // self-hosted: the library's own script solves it in a worker, nothing comes from elsewhere
        new(CaptchaProviderType.ProofOfWork, "Proof of work", string.Empty, "pow-captcha", "pow-captcha-response", [], [], [], []),
    ];

    public static CaptchaProviderInfo For(CaptchaProviderType type) => All.Single(i => i.Type == type);

    /// <summary>False for the self-hosted <see cref="CaptchaProviderType.ProofOfWork"/>: no site key and no secret key from a provider's console.</summary>
    public bool NeedsKeys => Type != CaptchaProviderType.ProofOfWork;

    /// <summary>
    /// The script address for a site key: reCAPTCHA v3 names the key in the address, the others read it from the widget element. reCAPTCHA and hCaptcha
    /// take the widget's <paramref name="language"/> as <c>hl</c> here (https://developers.google.com/recaptcha/docs/language,
    /// https://docs.hcaptcha.com/configuration); Turnstile and Friendly Captcha read it from the element (<see cref="LanguageAttribute"/>).
    /// </summary>
    public string ScriptFor(string siteKey, string? language = null)
    {
        if (ScriptUrl.Length == 0)
        {
            return ScriptUrl;
        }

        var parameters = new List<string>();
        if (Type == CaptchaProviderType.ReCaptchaV3)
        {
            parameters.Add($"render={Uri.EscapeDataString(siteKey)}");
        }

        if (language is { Length: > 0 } && LanguageAttribute is null)
        {
            parameters.Add($"hl={Uri.EscapeDataString(language)}");
        }

        return parameters.Count == 0 ? ScriptUrl : $"{ScriptUrl}?{string.Join('&', parameters)}";
    }

    /// <summary>
    /// The widget element's attribute that sets its language: <c>data-language</c> for Turnstile
    /// (https://developers.cloudflare.com/turnstile/get-started/client-side-rendering/widget-configurations/), <c>lang</c> for Friendly Captcha
    /// (https://developer.friendlycaptcha.com/docs/v2/guides/localization); null where the script address carries it.
    /// </summary>
    public string? LanguageAttribute => Type switch
    {
        CaptchaProviderType.Turnstile => "data-language",
        CaptchaProviderType.FriendlyCaptcha => "lang",
        _ => null,
    };
}
