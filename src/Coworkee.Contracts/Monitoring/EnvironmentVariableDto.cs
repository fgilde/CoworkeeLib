namespace Coworkee.Contracts.Monitoring;

/// <summary>One environment variable.</summary>
/// <param name="Value">The plain value; null whenever <paramref name="Secret"/> (read it through the value endpoint); the Key Vault URL for a Key Vault reference.</param>
/// <param name="Secret">A Container Apps secret or a name that looks like one: masked until revealed.</param>
/// <param name="SecretRef">The name of the Container Apps secret the variable refers to.</param>
public sealed record EnvironmentVariableDto(string Name, string? Value, bool Secret, EnvironmentValueSource Source, string? SecretRef);
