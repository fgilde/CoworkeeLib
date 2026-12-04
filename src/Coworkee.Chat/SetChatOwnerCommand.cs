using System.ComponentModel;
using Coworkee.Application.Authorization;
using Coworkee.Application.Messaging;
using Coworkee.Contracts.Chat;
using Coworkee.Core.Results;

namespace Coworkee.Chat;

[RequiresPermission(ChatPermissions.Use)]
[Description("Makes a person of a free group chat an admin of it or takes that back; only admins do this, and one admin always stays.")]
public sealed record SetChatOwnerCommand(Guid ConversationId, Guid UserId, bool IsOwner) : ICommand<Result<ChatConversationDto>>;
