namespace Coworkee.Contracts.Data;

public sealed record SaveImportProfileRequest(string Name, IReadOnlyDictionary<string, string> Columns, ImportMode Mode, string? KeyField, string? Culture)
{
    /// <summary>The computed fields (<see cref="ImportSettings.Expressions"/>).</summary>
    public IReadOnlyList<MappingRule>? Expressions { get; init; }
}
