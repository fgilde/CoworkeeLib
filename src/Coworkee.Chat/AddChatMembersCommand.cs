using System.ComponentModel;
using Coworkee.Application.Authorization;
using Coworkee.Application.Messaging;
using Coworkee.Contracts.Chat;
using Coworkee.Core.Results;

namespace Coworkee.Chat;

[RequiresPermission(ChatPermissions.Use)]
[Description("Adds people to a free group chat; only its admins do this.")]
public sealed record AddChatMembersCommand(Guid ConversationId, IReadOnlyList<Guid> UserIds) : ICommand<Result<ChatConversationDto>>;
