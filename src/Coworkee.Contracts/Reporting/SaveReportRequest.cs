namespace Coworkee.Contracts.Reporting;

/// <param name="GroupIds">The groups of <see cref="ReportVisibility.Groups"/>.</param>
public sealed record SaveReportRequest(
    string Name,
    string? Description,
    string? Icon,
    ReportVisibility Visibility,
    IReadOnlyList<Guid> RoleIds,
    ReportDefinition Definition,
    IReadOnlyList<Guid>? GroupIds = null)
{
    /// <summary>The most groups a report is shared with; the sharing dialog shows the count against it.</summary>
    public const int MaxGroups = 100;
}
