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

    /// <summary>
    /// <see cref="AllowedValues"/> are the known values, not the only ones: the AI takes one of them when the document means it, else the value as the
    /// document writes it (no <c>enum</c> in the JSON schema). For values matched afterwards, e.g. against a value list that can learn new ones.
    /// </summary>
    public bool OpenValues { get; init; }

    /// <summary>
    /// Pictures of earlier documents with the place of this field marked: sent to the AI as labelled examples before the document (pictures only,
    /// when the model reads them; <see cref="MaxReferences"/> per field).
    /// </summary>
    public IReadOnlyList<ExtractionReference>? References { get; init; }

    /// <summary>The most reference pictures of one field sent to the AI.</summary>
    public const int MaxReferences = 3;

    public IReadOnlyList<string>? Aliases { get; init; }

    public IReadOnlyList<string>? Examples { get; init; }

    public string? FormatHint { get; init; }

    /// <summary>The fields of each entry of an <see cref="ExtractionFieldType.Items"/> field.</summary>
    public IReadOnlyList<ExtractionField>? Fields { get; init; }
}

/// <summary>
/// A picture of an earlier document that shows where a field's value stands. <see cref="SourceKind"/> and <see cref="SourceId"/> name it like a
/// document to extract from (opened through the registered document source as the current user; one he may not read is left out).
/// </summary>
/// <param name="Region">The area of the value, relative to the picture (0 to 1, origin top left); it is drawn into the picture and named in its label.</param>
/// <param name="Hint">What to look at, e.g. "the number right of 'Invoice no.'".</param>
public sealed record ExtractionReference(string SourceKind, string SourceId, ExtractionRegion? Region = null, string? Hint = null);

/// <summary>A rectangle relative to a picture: <see cref="X"/> and <see cref="Y"/> its top left corner, all from 0 to 1.</summary>
public sealed record ExtractionRegion(double X, double Y, double Width, double Height)
{
    /// <summary>Whether the rectangle lies inside the picture and is not empty.</summary>
    public bool IsValid => X >= 0 && Y >= 0 && Width > 0 && Height > 0 && X + Width <= 1.0001 && Y + Height <= 1.0001;
}
