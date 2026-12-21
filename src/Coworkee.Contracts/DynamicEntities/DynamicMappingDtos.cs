using Coworkee.Contracts.Data;

namespace Coworkee.Contracts.DynamicEntities;

/// <summary>
/// A mapping from the records of one set to another (dynamic or compiled on both sides): a formula per target property. It transfers records,
/// shows them "as" the target (read-only) and is the base of computed import fields. <see cref="Rules"/> is empty for whoever does not manage mappings.
/// </summary>
/// <param name="KeyTarget">The target field that finds a record transferred before: a transfer updates it instead of creating another one. Null: every transfer creates.</param>
/// <param name="CanTransfer">Whether the user may transfer with it (he may import the target).</param>
public sealed record DynamicMappingDto(
    Guid Id, string Title, string SourceSet, string TargetSet, IReadOnlyList<MappingRule> Rules, uint ConcurrencyToken, string? KeyTarget = null, bool CanTransfer = true);

/// <param name="KeyTarget">One of the targets of <paramref name="Rules"/>, or null (see <see cref="DynamicMappingDto.KeyTarget"/>).</param>
public sealed record DynamicMappingRequest(string Title, string SourceSet, string TargetSet, IReadOnlyList<MappingRule> Rules, string? KeyTarget = null);

/// <summary>
/// What the editor offers: the names a formula over the source may start with, the fields of the target, and everything a formula may name
/// (<paramref name="Fields"/>: references with their members, collections) for the completion and the field explorer.
/// </summary>
public sealed record DynamicMappingFieldsDto(IReadOnlyList<string> Source, IReadOnlyList<ImportFieldDto> Target, IReadOnlyList<FormulaFieldDto>? Fields = null);

/// <summary>Rules tried on records of the source: the chosen ones, else the first few.</summary>
public sealed record DynamicMappingPreviewRequest(string SourceSet, IReadOnlyList<MappingRule> Rules, IReadOnlyList<Guid>? Ids = null);

/// <summary>Records of the source as the target would get them: the value per target (a text, number, true/false or date) or why not.</summary>
public sealed record DynamicMappedRecordDto(Guid Id, IReadOnlyDictionary<string, object?> Values, IReadOnlyDictionary<string, string> Errors);

/// <param name="Columns">The target fields in the order of the rules, with their labels.</param>
public sealed record DynamicMappingViewDto(IReadOnlyList<ImportFieldDto> Columns, IReadOnlyList<DynamicMappedRecordDto> Records);

/// <summary>The records to view or transfer; none: the first ones the user sees (view) or all of them up to the limit (transfer, through the API only: the lists transfer the selected rows).</summary>
public sealed record DynamicMappingRecordsRequest(IReadOnlyList<Guid>? Ids = null);

/// <summary>Rules the AI proposes for targets without one; nothing of the records is sent, only names, labels and types.</summary>
public sealed record DynamicMappingSuggestRequest(string SourceSet, string TargetSet, IReadOnlyList<MappingRule>? Rules = null);
