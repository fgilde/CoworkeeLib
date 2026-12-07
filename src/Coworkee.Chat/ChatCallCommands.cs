using System.ComponentModel;
using Coworkee.Application.Authorization;
using Coworkee.Application.Messaging;
using Coworkee.Contracts.Chat;
using Coworkee.Core.Results;
using FluentValidation;

namespace Coworkee.Chat;

/// <summary>Starts a call in a chat of the current user, or joins the one running there; answers with the LiveKit access token of his browser.</summary>
[RequiresPermission(ChatPermissions.Calls)]
[AiTool(Exclude = true)]
[Description("Starts or joins the call of a chat and returns the access token for the browser.")]
public sealed record JoinChatCallCommand(Guid ConversationId, bool Video = false) : ICommand<Result<ChatCallTokenDto>>;

/// <summary>The current user left the call of the chat (also without <see cref="ChatPermissions.Calls"/>, taken away meanwhile).</summary>
[RequiresPermission(ChatPermissions.Use)]
[AiTool(Exclude = true)]
public sealed record LeaveChatCallCommand(Guid ConversationId) : ICommand<Result>;

/// <summary>The current user declines the ring of the call of the chat.</summary>
[RequiresPermission(ChatPermissions.Use)]
[AiTool(Exclude = true)]
public sealed record DeclineChatCallCommand(Guid ConversationId) : ICommand<Result>;

/// <summary>Whether the current user can start calls: LiveKit configured, the setting on and <see cref="ChatPermissions.Calls"/> granted.</summary>
[AiTool(Exclude = true)]
public sealed record GetChatCallStatusQuery : IQuery<Result<ChatCallStatusDto>>;

internal sealed class JoinChatCallValidator : AbstractValidator<JoinChatCallCommand>
{
    public JoinChatCallValidator() => RuleFor(c => c.ConversationId).NotEmpty();
}

internal sealed class LeaveChatCallValidator : AbstractValidator<LeaveChatCallCommand>
{
    public LeaveChatCallValidator() => RuleFor(c => c.ConversationId).NotEmpty();
}

internal sealed class DeclineChatCallValidator : AbstractValidator<DeclineChatCallCommand>
{
    public DeclineChatCallValidator() => RuleFor(c => c.ConversationId).NotEmpty();
}
