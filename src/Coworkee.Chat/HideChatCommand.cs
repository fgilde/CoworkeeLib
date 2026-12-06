using System.ComponentModel;
using Coworkee.Application.Authorization;
using Coworkee.Application.Messaging;
using Coworkee.Contracts.Chat;
using Coworkee.Core.Results;

namespace Coworkee.Chat;

[RequiresPermission(ChatPermissions.Use)]
[Description("Takes a direct chat or the chat of a group off the signed-in user's list and marks it read; a direct chat comes back with the next message, "
             + "the chat of a group when someone mentions him, both when he opens it again. A free group chat is left instead (RemoveChatMember).")]
public sealed record HideChatCommand(Guid ConversationId) : ICommand<Result>;
