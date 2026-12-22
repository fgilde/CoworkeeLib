namespace Coworkee.Contracts.Identity;

/// <param name="Origins">The sites a publishable key works on (<c>https://shop.example.com</c>), at least one; personal keys take none.</param>
/// <param name="AllowedIpRanges">Addresses or ranges the key works from; empty or null: any.</param>
/// <param name="GroupIds">Groups the key is restricted to, among those the user reaches; empty or null: every group of the user.</param>
public sealed record CreateApiKeyRequest(
    string Name, string? Description, DateTimeOffset ExpiresAt, IReadOnlyList<string> Scopes, ApiKeyKind Kind = ApiKeyKind.Personal,
    IReadOnlyList<string>? Origins = null, IReadOnlyList<string>? AllowedIpRanges = null, IReadOnlyList<Guid>? GroupIds = null);

/// <summary>What changes on an existing key, at once for the next request: its permissions (at most the user's own) and the groups it is restricted to.</summary>
public sealed record UpdateApiKeyRequest(IReadOnlyList<string> Scopes, IReadOnlyList<Guid>? GroupIds = null);
