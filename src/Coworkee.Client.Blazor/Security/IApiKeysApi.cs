using Coworkee.Contracts.Identity;

namespace Coworkee.Client.Blazor.Security;

/// <summary>The personal API keys of the signed-in user; administrators list all keys through the ApiKeys OData set.</summary>
public interface IApiKeysApi
{
    Task<IReadOnlyList<ApiKeyDto>> GetMineAsync(CancellationToken cancellationToken = default);

    /// <summary>The permissions the user may give a key of <paramref name="kind"/>: the user's own, through all roles; for a publishable key only those it may carry.</summary>
    Task<IReadOnlyList<PermissionGroupDto>> GetScopesAsync(ApiKeyKind kind = ApiKeyKind.Personal, CancellationToken cancellationToken = default);

    Task<CreatedApiKeyDto> CreateAsync(CreateApiKeyRequest key, CancellationToken cancellationToken = default);

    Task RevokeAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>Changes the permissions and groups of the user's own active key; the next request with it has them.</summary>
    Task<ApiKeyDto> UpdateAsync(Guid id, UpdateApiKeyRequest key, CancellationToken cancellationToken = default);

    /// <summary>Deletes a revoked key for good.</summary>
    Task DeleteAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>What OAuth MCP clients (ChatGPT, Claude) are set up with; null where the API validates no tokens of an auth server.</summary>
    Task<McpOAuthDto?> GetMcpOAuthAsync(CancellationToken cancellationToken = default);
}
