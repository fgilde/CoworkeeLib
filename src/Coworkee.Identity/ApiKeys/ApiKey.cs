using Coworkee.Contracts.Identity;
using Coworkee.Domain;

namespace Coworkee.Identity.ApiKeys;

/// <summary>
/// A key of a user: personal for scripts and MCP clients, only the SHA-256 hash of its secret stored; or publishable for web components on other sites,
/// whose secret sits in their pages anyway and stays readable for its owner.
/// </summary>
[Realtime(ApiKeyPermissions.Manage)]
public sealed class ApiKey : AuditedAggregateRoot, IMultiTenant, IHasRealtimeTopics
{
    public Guid TenantId { get; set; }

    public Guid UserId { get; set; }

    public required string Name { get; set; }

    public string? Description { get; set; }

    /// <summary>The first characters of the secret, so people can tell their keys apart.</summary>
    public required string Prefix { get; set; }

    public required string SecretHash { get; set; }

    public List<string> Scopes { get; set; } = [];

    public ApiKeyKind Kind { get; set; }

    /// <summary>The secret of a publishable key; null for personal keys.</summary>
    public string? PublishableSecret { get; set; }

    /// <summary>The origins a publishable key works on (<c>https://shop.example.com</c>, normalized).</summary>
    public List<string> Origins { get; set; } = [];

    /// <summary>Canonical <see cref="Contracts.Net.IpRange"/> texts the key works from; empty: any address.</summary>
    public List<string> AllowedIpRanges { get; set; } = [];

    /// <summary>
    /// The groups the key is restricted to, exactly: its requests see the data of these groups only (<see cref="Application.Groups.IGroupScope"/>);
    /// empty: every group its user reaches.
    /// </summary>
    public List<Guid> GroupIds { get; set; } = [];

    public DateTimeOffset ExpiresAt { get; set; }

    public DateTimeOffset? LastUsedAt { get; set; }

    public string? LastUsedIp { get; set; }

    public DateTimeOffset? RevokedAt { get; set; }

    public Guid? RevokedBy { get; set; }

    public IEnumerable<string> RealtimeTopics => [Contracts.Realtime.RealtimeTopics.User(UserId)];

    /// <param name="owner">For the key's owner: with the secret of a publishable key.</param>
    public ApiKeyDto ToDto(bool owner = false) =>
        new(Id, UserId, Name, Description, Prefix, Scopes, CreatedAt, ExpiresAt, LastUsedAt, LastUsedIp, RevokedAt, Kind, Origins, AllowedIpRanges, owner ? PublishableSecret : null, GroupIds);
}
