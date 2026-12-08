using System.ComponentModel;
using Coworkee.Application.Messaging;
using Coworkee.Contracts.Realtime;
using Coworkee.Core.Results;
using FluentValidation;
using Microsoft.Extensions.Options;

namespace Coworkee.Realtime.Status;

/// <summary>Sets the status of the current user; everyone of the tenant sees it live. Null or <see cref="UserStatusKeys.Online"/> goes back to the automatic states.</summary>
[Description("Sets the status of the current user, e.g. busy until 2 pm with a short text; status online or none goes back to the automatic states.")]
public sealed record SetUserStatusCommand(string? Status, string? Text = null, DateTimeOffset? Until = null) : ICommand<Result<UserStatusSetupDto>>;

/// <summary>The windows of the current user saw nobody for a while, or someone again.</summary>
[AiTool(Exclude = true)]
public sealed record SetUserAwayCommand(bool Away) : ICommand<Result>;

/// <summary>The statuses to choose from and the own status.</summary>
[Description("Lists the statuses the current user may choose and his own status.")]
public sealed record GetUserStatusQuery : IQuery<Result<UserStatusSetupDto>>;

/// <summary>The people of the tenant who are online, with their status.</summary>
[Description("Lists the people of the tenant who are online with their status (busy, away, ...).")]
public sealed record GetPresenceQuery : IQuery<Result<IReadOnlyList<PresenceDto>>>;

internal sealed class SetUserStatusValidator : AbstractValidator<SetUserStatusCommand>
{
    public SetUserStatusValidator(IOptions<UserStatusOptions> options, TimeProvider clock)
    {
        RuleFor(c => c.Status).Must(s => s is null or UserStatusKeys.Online || options.Value.Allows(s)).WithMessage("There is no such status.");
        RuleFor(c => c.Text).MaximumLength(UserStatusOptions.TextLength);
        RuleFor(c => c.Until).Must(u => u is null || u > clock.GetUtcNow()).WithMessage("The end lies in the past.");
    }
}

internal static class UserStatusErrors
{
    public static readonly Error NoTenant = Error.Validation("status.no_tenant", "Only people of a tenant have a status.");
}
