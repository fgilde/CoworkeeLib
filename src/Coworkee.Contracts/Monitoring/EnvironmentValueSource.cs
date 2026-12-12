namespace Coworkee.Contracts.Monitoring;

/// <summary>Where the value of an environment variable comes from.</summary>
public enum EnvironmentValueSource
{
    /// <summary>A plain value of the variable.</summary>
    Variable,

    /// <summary>A Container Apps secret.</summary>
    Secret,

    /// <summary>A Container Apps secret that refers to Key Vault: the value is its Key Vault URL.</summary>
    KeyVault,
}
