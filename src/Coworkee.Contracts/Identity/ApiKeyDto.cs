namespace Coworkee.Contracts.Identity;

/// <param name="PublishableKey">The secret of a publishable key, for its owner only (it sits in web pages anyway); null for personal keys.</param>
/// <param name="AllowedIpRanges">The addresses the key works from (<c>203.0.113.0/24</c>); empty: any.</param>
/// <param name="GroupIds">The groups the key is restricted to, exactly (the group scope of its requests); empty or null: every group its user reaches.</param>
public sealed record ApiKeyDto(
    Guid Id, Guid UserId, string Name, string? Description, string Prefix, IReadOnlyList<string> Scopes,
    DateTimeOffset CreatedAt, DateTimeOffset ExpiresAt, DateTimeOffset? LastUsedAt, string? LastUsedIp, DateTimeOffset? RevokedAt,
    ApiKeyKind Kind = ApiKeyKind.Personal, IReadOnlyList<string>? Origins = null, IReadOnlyList<string>? AllowedIpRanges = null, string? PublishableKey = null,
    IReadOnlyList<Guid>? GroupIds = null);
