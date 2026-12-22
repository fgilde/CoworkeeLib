using Coworkee.Application.Authorization;
using Coworkee.Application.Groups;
using Coworkee.Application.Messaging;
using Coworkee.Contracts.Identity;
using Coworkee.Contracts.Net;
using Coworkee.Contracts.Widgets;
using Coworkee.Core.Results;
using Coworkee.Core.Security;
using Coworkee.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Coworkee.Identity.ApiKeys;

internal sealed class ApiKeyHandlers(
    CoworkeeDbContext db, ICurrentUser currentUser, IPermissionChecker permissions, IPermissionDefinitionManager definitions, TimeProvider clock,
    IOptions<ApiKeyOptions> options, Users.AccountGuard guard, IGroupScope groups)
    : IHandler<GetMyApiKeys, Result<IReadOnlyList<ApiKeyDto>>>, IHandler<GetApiKeyScopes, Result<IReadOnlyList<PermissionGroupDto>>>,
      IHandler<CreateApiKey, Result<CreatedApiKeyDto>>, IHandler<RevokeApiKey, Result>, IHandler<UpdateApiKey, Result<ApiKeyDto>>, IHandler<DeleteApiKey, Result>
{
    private static readonly Error Inactive = Error.Conflict("api_keys.inactive", "The key is revoked or expired; create a new one.");

    private static readonly Error ActiveKey = Error.Conflict("api_keys.active", "Revoke the key before deleting it.");

    private static readonly Error FromKey = Error.Forbidden("api_keys.from_key", "API keys cannot manage API keys; sign in to the app.");

    private static readonly Error NotFound = Error.NotFound("api_keys.not_found", "The API key does not exist.");

    private Guid Me => currentUser.UserId ?? throw new InvalidOperationException("No signed-in user.");

    public async Task<Result<IReadOnlyList<ApiKeyDto>>> HandleAsync(GetMyApiKeys query, CancellationToken cancellationToken)
    {
        var keys = await db.Set<ApiKey>().AsNoTracking().Where(k => k.UserId == Me).OrderByDescending(k => k.CreatedAt).ToListAsync(cancellationToken);
        return keys.Select(k => k.ToDto(owner: true)).ToList();
    }

    /// <summary>
    /// The permissions the user may give a key: what the session has right now, within the chosen active role. Grouped like the
    /// definitions; the others stay unknown to the user. A publishable key takes only what <see cref="PublishableKeyRules"/> allows.
    /// </summary>
    public async Task<Result<IReadOnlyList<PermissionGroupDto>>> HandleAsync(GetApiKeyScopes query, CancellationToken cancellationToken)
    {
        var delegable = await permissions.GetGrantedAsync(cancellationToken);
        return definitions.Groups
            .Select(g => new PermissionGroupDto(g.Name, g.DisplayName, [.. definitions.All
                .Where(d => d.Group == g.Name && delegable.Contains(d.Name))
                .Where(d => query.Kind != ApiKeyKind.Publishable || PublishableKeyRules.Refused([d.Name], definitions, options.Value).Count == 0)
                .Select(d => new PermissionDto(d.Name, d.DisplayName, d.Implies))]))
            .Where(g => g.Permissions.Count > 0)
            .ToList();
    }

    public async Task<Result<CreatedApiKeyDto>> HandleAsync(CreateApiKey command, CancellationToken cancellationToken)
    {
        if (currentUser.ApiKeyId is not null)
        {
            return FromKey;
        }

        var request = command.Key;
        var publishable = request.Kind == ApiKeyKind.Publishable;
        if (publishable && !await permissions.IsGrantedAsync(ApiKeyPermissions.CreatePublishable, cancellationToken))
        {
            return Error.Forbidden("api_keys.publishable", "You may not create publishable keys.");
        }

        var now = clock.GetUtcNow();
        if (request.ExpiresAt <= now || request.ExpiresAt > now.AddDays(ApiKeyDefaults.MaxLifetimeDays))
        {
            return Error.Validation(nameof(request.ExpiresAt), $"Pick an expiry within the next {ApiKeyDefaults.MaxLifetimeDays} days.");
        }

        if (await db.Set<ApiKey>().CountAsync(k => k.UserId == Me && k.RevokedAt == null && k.ExpiresAt > now, cancellationToken) >= options.Value.MaxActivePerUser)
        {
            return Error.Conflict("api_keys.limit", $"You have {options.Value.MaxActivePerUser} active keys; revoke one first.");
        }

        var scopes = request.Scopes.Distinct(StringComparer.Ordinal).ToList();
        if (await CheckScopesAsync(scopes, request.Kind, cancellationToken) is { } refusedScopes)
        {
            return refusedScopes;
        }

        var groupIds = request.GroupIds?.Distinct().ToList() ?? [];
        if (await CheckGroupsAsync(groupIds, cancellationToken) is { } refusedGroups)
        {
            return refusedGroups;
        }

        var (secret, prefix, hash) = ApiKeySecret.Create(request.Kind);
        var key = new ApiKey
        {
            TenantId = currentUser.TenantId ?? Guid.Empty,
            UserId = Me,
            Name = request.Name.Trim(),
            Description = string.IsNullOrWhiteSpace(request.Description) ? null : request.Description.Trim(),
            Prefix = prefix,
            SecretHash = hash,
            Scopes = scopes,
            Kind = request.Kind,
            PublishableSecret = publishable ? secret : null,
            // the validator checked them
            Origins = [.. (request.Origins ?? []).Select(o => WidgetOrigin.Normalize(o)!).Distinct(StringComparer.Ordinal)],
            AllowedIpRanges = [.. (request.AllowedIpRanges ?? []).Select(r => IpRange.Parse(r).ToString()).Distinct(StringComparer.Ordinal)],
            GroupIds = groupIds,
            ExpiresAt = request.ExpiresAt,
            CreatedAt = now,
            CreatedBy = Me,
        };
        db.Add(key);
        return new CreatedApiKeyDto(key.ToDto(owner: true), secret);
    }

    public async Task<Result> HandleAsync(RevokeApiKey command, CancellationToken cancellationToken)
    {
        if (currentUser.ApiKeyId is not null)
        {
            return FromKey;
        }

        var key = await db.Set<ApiKey>().SingleOrDefaultAsync(k => k.Id == command.Id, cancellationToken);
        if (key is null || (key.UserId != Me && !await permissions.IsGrantedAsync(ApiKeyPermissions.Manage, cancellationToken)))
        {
            return NotFound;
        }

        // someone else's key: his account
        if (await guard.CheckUserAsync(key.UserId, cancellationToken) is { } refused)
        {
            return refused;
        }

        if (key.RevokedAt is null)
        {
            key.RevokedAt = clock.GetUtcNow();
            key.RevokedBy = Me;
        }

        return Result.Success();
    }

    // the owner's own active key only: what a key may do is the owner's choice, within the owner's permissions
    public async Task<Result<ApiKeyDto>> HandleAsync(UpdateApiKey command, CancellationToken cancellationToken)
    {
        if (currentUser.ApiKeyId is not null)
        {
            return FromKey;
        }

        var key = await db.Set<ApiKey>().SingleOrDefaultAsync(k => k.Id == command.Id && k.UserId == Me, cancellationToken);
        if (key is null)
        {
            return NotFound;
        }

        if (key.RevokedAt is not null || key.ExpiresAt <= clock.GetUtcNow())
        {
            return Inactive;
        }

        var scopes = command.Key.Scopes.Distinct(StringComparer.Ordinal).ToList();
        if (await CheckScopesAsync(scopes, key.Kind, cancellationToken) is { } refusedScopes)
        {
            return refusedScopes;
        }

        var groupIds = command.Key.GroupIds?.Distinct().ToList() ?? [];
        if (await CheckGroupsAsync(groupIds, cancellationToken) is { } refusedGroups)
        {
            return refusedGroups;
        }

        key.Scopes = scopes;
        key.GroupIds = groupIds;
        return key.ToDto(owner: true);
    }

    public async Task<Result> HandleAsync(DeleteApiKey command, CancellationToken cancellationToken)
    {
        if (currentUser.ApiKeyId is not null)
        {
            return FromKey;
        }

        var key = await db.Set<ApiKey>().SingleOrDefaultAsync(k => k.Id == command.Id, cancellationToken);
        if (key is null || (key.UserId != Me && !await permissions.IsGrantedAsync(ApiKeyPermissions.Manage, cancellationToken)))
        {
            return NotFound;
        }

        if (await guard.CheckUserAsync(key.UserId, cancellationToken) is { } refused)
        {
            return refused;
        }

        // an active key is revoked first, so nobody deletes a key a client still uses by accident
        if (key.RevokedAt is null)
        {
            return ActiveKey;
        }

        db.Remove(key);
        return Result.Success();
    }

    // the same rule for a new key and a changed one: at most what the session has now, a publishable key only view permissions
    private async Task<Error?> CheckScopesAsync(IReadOnlyList<string> scopes, ApiKeyKind kind, CancellationToken cancellationToken)
    {
        var delegable = await permissions.GetGrantedAsync(cancellationToken);
        if (scopes.Where(s => !delegable.Contains(s)).ToList() is { Count: > 0 } missing)
        {
            return Error.Forbidden("api_keys.scopes", $"You cannot grant permissions you do not have: {string.Join(", ", missing)}.");
        }

        return kind == ApiKeyKind.Publishable && PublishableKeyRules.Refused(scopes, definitions, options.Value) is { Count: > 0 } admin
            ? Error.Validation(nameof(CreateApiKeyRequest.Scopes), $"Publishable keys may only carry view permissions outside the administration: {string.Join(", ", admin)}.")
            : null;
    }

    // groups the user reaches (with Identity.Groups.ScopeAll every group of the organisation); others, also of other organisations, are refused
    private async Task<Error?> CheckGroupsAsync(IReadOnlyList<Guid> groupIds, CancellationToken cancellationToken) =>
        groupIds.Count > 0 && groupIds.Except(await groups.AccessibleAsync(cancellationToken)).Any()
            ? Error.Forbidden("api_keys.groups", "You can restrict a key only to groups you reach.")
            : null;
}
