using Coworkee.Contracts.Monitoring;

namespace Coworkee.Client.Blazor.Monitoring;

/// <summary>The environment view of the administrators of the system tenant (<c>/api/v1/admin/environment</c>).</summary>
public interface IEnvironmentApi
{
    /// <summary>Every resource with its variables, secret values left out; 401 <c>environment.step_up_required</c> without a fresh sign-in.</summary>
    Task<EnvironmentListingDto> GetAsync(CancellationToken ct = default);

    /// <summary>One value; every call is written to the security log with <paramref name="purpose"/> (<see cref="EnvironmentValuePurposes"/>).</summary>
    Task<EnvironmentValueDto> GetValueAsync(EnvironmentResourceKind kind, string resource, string name, string purpose, CancellationToken ct = default);
}
