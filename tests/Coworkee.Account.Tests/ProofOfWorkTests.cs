using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Coworkee.Account.Captcha;
using Coworkee.Contracts.Captcha;
using Coworkee.Testing;

namespace Coworkee.Account.Tests;

/// <summary>The self-hosted captcha's puzzle on its own: what the server issues and what it takes back (signature, expiry, action, solution).</summary>
public sealed class ProofOfWorkTests
{
    private const string Key = "the-generated-key";
    private static readonly DateTimeOffset Now = new(2026, 12, 11, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public void A_challenge_is_an_ALTCHA_puzzle_with_expiry_and_action_signed_with_the_key()
    {
        var challenge = ProofOfWork.Create(Key, 5_000, CaptchaSettings.SignInAction, Now);

        challenge.Algorithm.ShouldBe("SHA-256");
        challenge.MaxNumber.ShouldBe(5_000);
        challenge.Salt.ShouldEndWith($"?expires={(Now + ProofOfWork.Expiry).ToUnixTimeSeconds()}&action=login");
        challenge.Challenge.ShouldMatch("^[0-9a-f]{64}$");
        challenge.Signature.ShouldBe(Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(Key), Encoding.UTF8.GetBytes(challenge.Challenge))));
        ProofOfWorkSolver.Find(challenge).ShouldBeInRange(0, 5_000);
        // a fresh salt and number each time
        ProofOfWork.Create(Key, 5_000, CaptchaSettings.SignInAction, Now).Salt.ShouldNotBe(challenge.Salt);
    }

    [Fact]
    public void A_solved_challenge_passes_with_its_challenge_and_expiry()
    {
        var challenge = ProofOfWork.Create(Key, 2_000, CaptchaSettings.WidgetAction, Now);

        var (failure, replayKey, expires) = ProofOfWork.Check(Key, ProofOfWorkSolver.Solve(challenge), CaptchaSettings.WidgetAction, Now.AddMinutes(9));

        failure.ShouldBeNull();
        replayKey.ShouldBe(challenge.Challenge);
        expires.ShouldBe(DateTimeOffset.FromUnixTimeSeconds((Now + ProofOfWork.Expiry).ToUnixTimeSeconds()));
    }

    [Fact]
    public void An_expired_challenge_is_rejected()
    {
        var challenge = ProofOfWork.Create(Key, 2_000, CaptchaSettings.SignInAction, Now);
        var token = ProofOfWorkSolver.Solve(challenge);

        ProofOfWork.Check(Key, token, CaptchaSettings.SignInAction, Now + ProofOfWork.Expiry).Failure.ShouldBe(CaptchaFailures.Rejected);
        ProofOfWork.Check(Key, token, CaptchaSettings.SignInAction, Now + ProofOfWork.Expiry - TimeSpan.FromSeconds(1)).Failure.ShouldBeNull();
    }

    [Fact]
    public void A_challenge_of_another_form_is_the_wrong_action()
    {
        var challenge = ProofOfWork.Create(Key, 2_000, CaptchaSettings.TestAction, Now);

        ProofOfWork.Check(Key, ProofOfWorkSolver.Solve(challenge), CaptchaSettings.SignInAction, Now).Failure.ShouldBe(CaptchaFailures.WrongAction);
    }

    public static TheoryData<string> Tamperings => ["number", "salt", "challenge", "signature", "key", "algorithm", "negative"];

    [Theory]
    [MemberData(nameof(Tamperings))]
    public void A_tampered_token_is_rejected(string tampering)
    {
        var challenge = ProofOfWork.Create(Key, 2_000, CaptchaSettings.SignInAction, Now);
        var number = ProofOfWorkSolver.Find(challenge);
        var key = Key;
        switch (tampering)
        {
            case "number":
                number++;
                break;
            case "salt":
                // a later expiry: the hash no longer fits the signed challenge
                challenge = challenge with { Salt = challenge.Salt.Replace("expires=", "expires=9", StringComparison.Ordinal) };
                break;
            case "challenge":
                // an own puzzle with a matching hash, signed with nothing the server knows
                challenge = challenge with { Challenge = Hash(challenge.Salt, 1), Signature = challenge.Signature };
                number = 1;
                break;
            case "signature":
                challenge = challenge with { Signature = new string('0', 64) };
                break;
            case "key":
                key = "another-configuration's-key";
                break;
            case "algorithm":
                challenge = challenge with { Algorithm = "SHA-1" };
                break;
            case "negative":
                number = -1;
                break;
        }

        ProofOfWork.Check(key, ProofOfWorkSolver.Token(challenge, number), CaptchaSettings.SignInAction, Now).Failure.ShouldBe(CaptchaFailures.Rejected);
    }

    [Theory]
    [InlineData("not base64 at all")]
    [InlineData("bnVsbA==")] // null
    [InlineData("WzEsMl0=")] // [1,2]
    [InlineData("eyJudW1iZXIiOjF9")] // {"number":1}
    [InlineData("eyJudW1iZXIiOiJhIn0=")] // {"number":"a"}
    public void Garbage_is_rejected(string token) =>
        ProofOfWork.Check(Key, token, CaptchaSettings.SignInAction, Now).Failure.ShouldBe(CaptchaFailures.Rejected);

    private static string Hash(string salt, long number) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(salt + number.ToString(CultureInfo.InvariantCulture))));
}
