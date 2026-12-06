using Coworkee.Application.Authorization;
using Coworkee.Application.Messaging;
using Coworkee.Contracts.Ai;
using Coworkee.Core.Results;

namespace Coworkee.Ai.Sessions;

[AiTool(Exclude = true)]
[RequiresPermission(AiPermissions.Chat)]
/// <param name="Id">The id the client chose (a draft shown before its first message creates it); null for a new one.</param>
public sealed record CreateAiSession(string? Title, Guid? Id = null) : ICommand<Result<AiSessionDto>>;
