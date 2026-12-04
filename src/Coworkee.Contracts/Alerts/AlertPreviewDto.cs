namespace Coworkee.Contracts.Alerts;

/// <summary>What a rule would find now, read with the permissions of the person who asks.</summary>
/// <param name="Count">The rows that match now.</param>
/// <param name="Rows">The first of them.</param>
/// <param name="Problem">Why the rule cannot be checked as it is.</param>
public sealed record AlertPreviewDto(int Count, IReadOnlyList<AlertPreviewRowDto> Rows, string? Problem = null);

/// <param name="Value">The date of an Overdue or Stale rule.</param>
public sealed record AlertPreviewRowDto(Guid Id, string? Label, string? Value);
