namespace Coworkee.Contracts.Identity;

/// <summary>
/// A step-up: an endpoint that needs a sign-in of the last few minutes answers 401 with <see cref="Challenge"/> (RFC 9470). The BFF keeps its
/// session on such an answer; the client sends the browser through <c>/bff/login?prompt=login&amp;max_age=0</c>.
/// </summary>
public static class StepUp
{
    /// <summary>The error of the <c>WWW-Authenticate</c> header (RFC 9470).</summary>
    public const string Error = "insufficient_user_authentication";

    /// <summary>How old the sign-in may be, in seconds.</summary>
    public const int MaxAgeSeconds = 300;

    /// <summary>The <c>WWW-Authenticate</c> header of a step-up answer.</summary>
    public const string Challenge = "Bearer error=\"insufficient_user_authentication\", error_description=\"A sign-in within the last 5 minutes is required.\", max_age=\"300\"";
}
