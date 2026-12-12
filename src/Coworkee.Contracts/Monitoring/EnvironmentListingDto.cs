namespace Coworkee.Contracts.Monitoring;

/// <summary>The environment view: every resource of the deployment with its variables; secret values are never part of it.</summary>
/// <param name="DashboardUrl">The Aspire dashboard when the app runs under the app host locally; the other resources are there.</param>
/// <param name="SecondsLeft">Seconds until the sign-in is too old for the view (computed by the server, so the browser's clock does not matter).</param>
public sealed record EnvironmentListingDto(IReadOnlyList<EnvironmentResourceDto> Resources, EnvironmentSourceState State, string? DashboardUrl, int SecondsLeft);
