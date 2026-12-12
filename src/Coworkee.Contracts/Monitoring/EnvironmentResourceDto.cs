namespace Coworkee.Contracts.Monitoring;

/// <summary>One resource of the deployment (a container app, a job, the own process) and its environment variables.</summary>
public sealed record EnvironmentResourceDto(string Name, EnvironmentResourceKind Kind, string? Image, IReadOnlyList<EnvironmentVariableDto> Variables);
