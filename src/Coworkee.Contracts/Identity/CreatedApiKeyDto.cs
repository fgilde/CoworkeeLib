namespace Coworkee.Contracts.Identity;

/// <summary>The only time the secret of a personal key leaves the server: it is stored as a hash. Publishable keys show theirs to their owner again.</summary>
public sealed record CreatedApiKeyDto(ApiKeyDto Key, string Secret);
