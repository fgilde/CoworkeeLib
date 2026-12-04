using System.ComponentModel;
using Coworkee.Application.Authorization;
using Coworkee.Application.Messaging;
using Coworkee.Contracts.Chat;
using Coworkee.Core.Results;

namespace Coworkee.Chat;

[RequiresPermission(ChatPermissions.Use)]
[Description("Opens the chat of one of the signed-in user's groups, created on first use; everyone in the group is in it.")]
public sealed record OpenGroupChatCommand(Guid GroupId) : ICommand<Result<ChatConversationDto>>;
