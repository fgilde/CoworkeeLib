namespace Coworkee.Contracts.Extraction;

/// <summary>
/// One value to extract. <see cref="Name"/> is its key in the extracted JSON object (letters, digits and underscores), <see cref="Label"/> what people
/// read. Description, aliases, examples, format hint and allowed values go into the prompt: the more of them, the better the AI finds the value.
/// </summary>
public sealed record ExtractionField
{
    public required string Name { get; init; }

    public required string Label { get; init; }

    public ExtractionFieldType Type { get; init; } = ExtractionFieldType.Text;

    public string? Description { get; init; }

    /// <summary>A required value the AI does not find comes back empty with a warning.</summary>
    public bool Required { get; init; }

    /// <summary>The only values the field takes: the members of an <see cref="ExtractionFieldType.Enum"/>, the names of a lookup.</summary>
    public IReadOnlyList<string>? AllowedValues { get; init; }

    public IReadOnlyList<string>? Aliases { get; init; }

    public IReadOnlyList<string>? Examples { get; init; }

    public string? FormatHint { get; init; }

    /// <summary>The fields of each entry of an <see cref="ExtractionFieldType.Items"/> field.</summary>
    public IReadOnlyList<ExtractionField>? Fields { get; init; }
}
