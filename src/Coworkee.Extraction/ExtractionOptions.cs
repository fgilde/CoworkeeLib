namespace Coworkee.Extraction;

/// <summary>Options of one extraction.</summary>
public sealed record ExtractionOptions
{
    /// <summary>Instructions for the AI beyond those of the schema, e.g. "the customer is the addressee, not the sender".</summary>
    public string? Instructions { get; init; }

    /// <summary>Whether the document itself goes to the AI next to its text.</summary>
    public ExtractionFileMode File { get; init; } = ExtractionFileMode.Auto;
}

public enum ExtractionFileMode
{
    /// <summary>When the model reads files of its kind and the document is short enough for one request, or has no text at all.</summary>
    Auto,

    /// <summary>With every part, when the model reads files of its kind.</summary>
    Always,

    /// <summary>Only the text (a document without text fails).</summary>
    Never,
}
