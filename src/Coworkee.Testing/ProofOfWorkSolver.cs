using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Coworkee.Contracts.Captcha;

namespace Coworkee.Testing;

/// <summary>
/// Solves a proof-of-work captcha (<see cref="CaptchaProviderType.ProofOfWork"/>) the way the browser does, for API tests of forms and anonymous web
/// components that ask for one: the token goes where the browser puts it (the form field <c>pow-captcha-response</c>, the header <c>X-Captcha-Token</c>).
/// </summary>
public static class ProofOfWorkSolver
{
    /// <summary>The token of <paramref name="challenge"/>: the Base64 JSON with the number found; a token is good once.</summary>
    public static string Solve(ProofOfWorkChallenge challenge) => Token(challenge, Find(challenge));

    /// <summary>The token of <paramref name="challenge"/> with any <paramref name="number"/>, solved or not.</summary>
    public static string Token(ProofOfWorkChallenge challenge, long number) => Convert.ToBase64String(JsonSerializer.SerializeToUtf8Bytes(new
    {
        algorithm = challenge.Algorithm,
        challenge = challenge.Challenge,
        number,
        salt = challenge.Salt,
        signature = challenge.Signature,
    }));

    /// <summary>The number whose SHA-256 after the salt is the challenge.</summary>
    /// <exception cref="InvalidOperationException">No number up to the challenge's maximum fits.</exception>
    public static long Find(ProofOfWorkChallenge challenge)
    {
        var wanted = Convert.FromHexString(challenge.Challenge);
        for (long number = 0; number <= challenge.MaxNumber; number++)
        {
            if (SHA256.HashData(Encoding.UTF8.GetBytes(challenge.Salt + number.ToString(CultureInfo.InvariantCulture))).AsSpan().SequenceEqual(wanted))
            {
                return number;
            }
        }

        throw new InvalidOperationException("The challenge has no solution up to its maximum number.");
    }
}
