using System.Text.Json.Serialization;

namespace Coworkee.Contracts.Captcha;

/// <summary>
/// The puzzle of a <see cref="CaptchaProviderType.ProofOfWork"/> captcha in the ALTCHA scheme (https://altcha.org/docs/v2/server-integration/): find the
/// number from 0 to <see cref="MaxNumber"/> whose SHA-256 of <see cref="Salt"/> followed by the number (decimal) is <see cref="Challenge"/> (hex). The salt
/// carries the expiry and the form's action (<c>…?expires=&lt;unix seconds&gt;&amp;action=login</c>); <see cref="Signature"/> is the server's HMAC-SHA256 of
/// the challenge. The token is the Base64 of the JSON <c>{ algorithm, challenge, number, salt, signature }</c>, good once.
/// </summary>
public sealed record ProofOfWorkChallenge(
    [property: JsonPropertyName("algorithm")] string Algorithm,
    [property: JsonPropertyName("challenge")] string Challenge,
    [property: JsonPropertyName("maxnumber")] long MaxNumber,
    [property: JsonPropertyName("salt")] string Salt,
    [property: JsonPropertyName("signature")] string Signature);
