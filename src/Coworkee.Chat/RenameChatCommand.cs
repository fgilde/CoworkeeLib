using System.ComponentModel;
using Coworkee.Application.Authorization;
using Coworkee.Application.Messaging;
using Coworkee.Contracts.Chat;
using Coworkee.Core.Results;

namespace Coworkee.Chat;

[RequiresPermission(ChatPermissions.Use)]
[Description("Renames a free group chat; only its admins do this.")]
public sealed record RenameChatCommand(Guid ConversationId, string Name) : ICommand<Result<ChatConversationDto>>;
