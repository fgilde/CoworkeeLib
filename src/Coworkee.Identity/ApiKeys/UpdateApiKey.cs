using Coworkee.Application.Authorization;
using Coworkee.Application.Messaging;
using Coworkee.Contracts.Identity;
using Coworkee.Core.Results;
using FluentValidation;

namespace Coworkee.Identity.ApiKeys;

/// <summary>Changes the permissions and groups of the user's own active key; the next request with it has them.</summary>
[AiTool(Exclude = true)]
[RequiresPermission(ApiKeyPermissions.Create)]
[NotWhileImpersonating]
public sealed record UpdateApiKey(Guid Id, UpdateApiKeyRequest Key) : ICommand<Result<ApiKeyDto>>;

/// <summary>Deletes a revoked key for good (the user's own, or any with <see cref="ApiKeyPermissions.Manage"/>); the audit trail keeps the deletion.</summary>
[AiTool(Exclude = true)]
[RequiresPermission(ApiKeyPermissions.Create)]
[NotWhileImpersonating]
public sealed record DeleteApiKey(Guid Id) : ICommand<Result>;

internal sealed class UpdateApiKeyValidator : AbstractValidator<UpdateApiKey>
{
    public UpdateApiKeyValidator()
    {
        RuleFor(c => c.Key.Scopes).NotEmpty().Must(s => s.Count <= 500);
        RuleFor(c => c.Key.GroupIds).Must(g => g is not { Count: > ApiKeyLimits.Groups }).WithMessage($"Pick at most {ApiKeyLimits.Groups} groups.");
    }
}
