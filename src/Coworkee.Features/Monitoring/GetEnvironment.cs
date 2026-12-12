using Coworkee.Application.Authorization;
using Coworkee.Application.Messaging;
using Coworkee.Contracts.Monitoring;
using Coworkee.Core.Results;

namespace Coworkee.Features.Monitoring;

/// <summary>The environment view: every resource of the deployment with its variables, secret values left out.</summary>
[AiTool(Exclude = true)]
[NoPermissionRequired("The administrators of the system tenant with a sign-in of the last 5 minutes (EnvironmentAccess): nothing an administrator could grant.")]
public sealed record GetEnvironment : IQuery<Result<EnvironmentListingDto>>;
