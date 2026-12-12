namespace Coworkee.Contracts.Monitoring;

/// <summary>Reads one value of the environment view.</summary>
/// <param name="Purpose"><see cref="EnvironmentValuePurposes.Reveal"/> or <see cref="EnvironmentValuePurposes.Copy"/>; the security log names it.</param>
public sealed record EnvironmentValueRequest(string Name, string Purpose);
