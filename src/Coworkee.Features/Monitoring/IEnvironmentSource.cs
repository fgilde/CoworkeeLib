using Coworkee.Contracts.Monitoring;

namespace Coworkee.Features.Monitoring;

/// <summary>Where the environment view reads the resources of the deployment from; the first available source answers.</summary>
internal interface IEnvironmentSource
{
    bool IsAvailable { get; }

    EnvironmentSourceState State { get; }

    /// <summary>The resources with their variables; secret values (secret references) are not read here.</summary>
    Task<IReadOnlyList<EnvironmentResource>> ListAsync(CancellationToken ct);

    /// <summary>The value of one variable; for a secret reference it is read now, for this resource only.</summary>
    Task<string?> ValueAsync(EnvironmentResource resource, EnvironmentVariable variable, CancellationToken ct);
}

/// <summary>A resource with full values: never serialized, the listing maps it to <see cref="EnvironmentResourceDto"/>.</summary>
internal sealed record EnvironmentResource(string Name, EnvironmentResourceKind Kind, string? Image, IReadOnlyList<EnvironmentVariable> Variables);

internal sealed record EnvironmentVariable(string Name, string? Value, string? SecretRef = null, string? KeyVaultUrl = null);
