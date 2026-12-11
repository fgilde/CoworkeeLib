using System.Text.Json.Serialization;

namespace Coworkee.Contracts.Identity;

/// <summary>
/// The session's access token from <c>/bff/token</c>, with the seconds it still holds and the user's name; named like the widgets' sign-in message
/// (<c>access_token</c>, <c>expires_in</c>, <c>name</c>), so the page hands it on as it is.
/// </summary>
public sealed record BffTokenDto(
    [property: JsonPropertyName("access_token")] string AccessToken,
    [property: JsonPropertyName("expires_in")] int ExpiresIn,
    [property: JsonPropertyName("name")] string? Name);
