using Coworkee.Application.Authorization;
using Coworkee.Application.Messaging;
using Coworkee.Contracts.Identity;
using Coworkee.Core.Results;

namespace Coworkee.Identity.ApiKeys;

/// <summary>Revokes a key: the user's own, or any of the organisation with <see cref="ApiKeyPermissions.Manage"/> (which implies <see cref="ApiKeyPermissions.Create"/>).</summary>
[AiTool(Exclude = true)]
[RequiresPermission(ApiKeyPermissions.Create)]
[NotWhileImpersonating]
public sealed record RevokeApiKey(Guid Id) : ICommand<Result>;
