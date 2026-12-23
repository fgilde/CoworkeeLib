using Coworkee.Core.Results;

namespace Coworkee.Application.Status;

/// <summary>
/// A status section administrators can act on (<see cref="Contracts.Settings.SystemStatusSection.Actions"/>): retry or delete what failed. Runs in the request's
/// transaction after the permission and system-tenant checks; the caller writes the audit entry and reloads open status pages.
/// </summary>
public interface ISystemStatusActions : ISystemStatusContributor
{
    /// <summary>The <see cref="Contracts.Settings.SystemStatusSection.Key"/> of the section.</summary>
    string Section { get; }

    /// <summary>Runs <paramref name="action"/> for the problem <paramref name="key"/>, or for all without one; the number of items it changed.</summary>
    Task<Result<int>> RunAsync(string action, string? key, CancellationToken cancellationToken);
}
