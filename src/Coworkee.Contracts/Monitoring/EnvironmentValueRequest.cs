namespace Coworkee.Contracts.Monitoring;

/// <summary>Reads one value of the environment view.</summary>
/// <param name="Purpose"><see cref="EnvironmentValuePurposes.Reveal"/> or <see cref="EnvironmentValuePurposes.Copy"/>; the security log names it.</param>
/// <param name="Kind">The kind of the resource: a container app and a job may have the same name.</param>
public sealed record EnvironmentValueRequest(string Name, string Purpose, EnvironmentResourceKind Kind);
