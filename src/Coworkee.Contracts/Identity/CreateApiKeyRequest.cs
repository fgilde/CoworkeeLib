namespace Coworkee.Contracts.Identity;

/// <param name="Origins">The sites a publishable key works on (<c>https://shop.example.com</c>), at least one; personal keys take none.</param>
/// <param name="AllowedIpRanges">Addresses or ranges the key works from; empty or null: any.</param>
public sealed record CreateApiKeyRequest(
    string Name, string? Description, DateTimeOffset ExpiresAt, IReadOnlyList<string> Scopes, ApiKeyKind Kind = ApiKeyKind.Personal,
    IReadOnlyList<string>? Origins = null, IReadOnlyList<string>? AllowedIpRanges = null);
