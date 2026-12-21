namespace Coworkee.Contracts.DataFilters;

/// <summary>
/// Whether data filters of a set would narrow what the user sees but do not, because they do not apply to him (an administrator: Bypass, every
/// group). He may ask for them anyway with the header <c>X-Coworkee-Apply-Data-Filters: 1</c> (or <c>?applyDataFilters=1</c> on a download).
/// </summary>
public sealed record DataFilterExemptionDto(bool Exempt);
