using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Coworkee.Contracts.Captcha;

namespace Coworkee.Account.Captcha;

/// <summary>
/// The self-hosted captcha (<see cref="CaptchaProviderType.ProofOfWork"/>, the ALTCHA scheme): <see cref="Create"/> picks a secret number up to the
/// difficulty and signs SHA-256(salt + number) with the configuration's generated key; <see cref="Check"/> takes the browser's answer back. Replays are
/// the verifier's (a cache entry per challenge until it expires).
/// </summary>
internal static class ProofOfWork
{
    public const string Algorithm = "SHA-256";

    /// <summary>How long a puzzle is good: a sign-in page fetches a new one when it has run out before the form is sent.</summary>
    public static readonly TimeSpan Expiry = TimeSpan.FromSeconds(CaptchaSettings.ProofOfWorkLifetime);

    /// <summary>A new key to sign with, stored as the configuration's secret key.</summary>
    public static string NewKey() => Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));

    public static ProofOfWorkChallenge Create(string key, int maxNumber, string action, DateTimeOffset now)
    {
        // the closing & ends the action: digits a salt/number re-split moves into the salt form a field without a value instead of another action
        var salt = $"{Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(12))}?expires={(now + Expiry).ToUnixTimeSeconds()}&action={action}&";
        var challenge = Hash(salt, RandomNumberGenerator.GetInt32(maxNumber + 1));
        return new ProofOfWorkChallenge(Algorithm, challenge, maxNumber, salt, Sign(key, challenge));
    }

    /// <summary>The challenge (the replay key) and when it expires, or the failure (<see cref="CaptchaFailures"/>).</summary>
    public static (string? Failure, string Challenge, DateTimeOffset Expires) Check(string key, string token, string action, DateTimeOffset now)
    {
        if (Read(token) is not { } answer || answer.Algorithm != Algorithm || answer.Number < 0
            || !CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(Sign(key, answer.Challenge)), Encoding.ASCII.GetBytes(answer.Signature)))
        {
            return (CaptchaFailures.Rejected, string.Empty, default);
        }

        // the signature covers the challenge and the challenge the salt, so the expiry and the action in the salt are the server's own
        var parameters = answer.Salt.Split('?', 2) is [_, var query]
            ? query.Split('&').Select(p => p.Split('=', 2)).Where(p => p.Length == 2).ToDictionary(p => p[0], p => p[1], StringComparer.Ordinal)
            : [];
        if (!long.TryParse(parameters.GetValueOrDefault("expires"), NumberStyles.None, CultureInfo.InvariantCulture, out var seconds) || seconds > DateTimeOffset.MaxValue.ToUnixTimeSeconds())
        {
            return (CaptchaFailures.Rejected, string.Empty, default);
        }

        var expires = DateTimeOffset.FromUnixTimeSeconds(seconds);
        if (expires <= now || Hash(answer.Salt, answer.Number) != answer.Challenge)
        {
            return (CaptchaFailures.Rejected, string.Empty, default);
        }

        return parameters.GetValueOrDefault("action") == action ? (null, answer.Challenge, expires) : (CaptchaFailures.WrongAction, string.Empty, default);
    }

    private static string Hash(string salt, long number) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(salt + number.ToString(CultureInfo.InvariantCulture))));

    private static string Sign(string key, string challenge) =>
        Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(key), Encoding.UTF8.GetBytes(challenge)));

    private static Answer? Read(string token)
    {
        try
        {
            return JsonSerializer.Deserialize<Answer>(Convert.FromBase64String(token), JsonSerializerOptions.Web) is { Challenge: not null, Salt: not null, Signature: not null } answer
                ? answer
                : null;
        }
        catch (Exception exception) when (exception is FormatException or JsonException)
        {
            return null;
        }
    }

    // the token is the visitor's: any member may be missing (null despite the types), checked in Read
    private sealed record Answer(string Algorithm, string Challenge, long Number, string Salt, string Signature);
}
