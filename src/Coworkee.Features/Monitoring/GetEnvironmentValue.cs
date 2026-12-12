using Coworkee.Application.Authorization;
using Coworkee.Application.Messaging;
using Coworkee.Contracts.Monitoring;
using Coworkee.Core.Results;
using FluentValidation;

namespace Coworkee.Features.Monitoring;

/// <summary>One value of the environment view; every read is written to the security log (without the value).</summary>
[AiTool(Exclude = true)]
[NoPermissionRequired("The administrators of the system tenant with a sign-in of the last 5 minutes (EnvironmentAccess): nothing an administrator could grant.")]
public sealed record GetEnvironmentValue(string Resource, EnvironmentResourceKind Kind, string Name, string Purpose) : IQuery<Result<EnvironmentValueDto>>;

internal sealed class GetEnvironmentValueValidator : AbstractValidator<GetEnvironmentValue>
{
    public GetEnvironmentValueValidator()
    {
        RuleFor(r => r.Resource).NotEmpty().MaximumLength(260);
        RuleFor(r => r.Kind).IsInEnum();
        RuleFor(r => r.Name).NotEmpty().MaximumLength(512);
        RuleFor(r => r.Purpose).Must(p => p is EnvironmentValuePurposes.Reveal or EnvironmentValuePurposes.Copy)
            .WithMessage("The purpose is reveal or copy.");
    }
}
