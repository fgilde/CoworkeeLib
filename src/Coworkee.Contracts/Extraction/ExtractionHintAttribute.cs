namespace Coworkee.Contracts.Extraction;

/// <summary>What <see cref="ExtractionSchema.For{T}"/> tells the AI about a property beyond its label and description.</summary>
[AttributeUsage(AttributeTargets.Property)]
public sealed class ExtractionHintAttribute : Attribute
{
    /// <summary>Other names the document may use for the value, e.g. "Inv. no." for an invoice number.</summary>
    public string[] Aliases { get; init; } = [];

    /// <summary>Values as they look in a document, e.g. "RE-2026-0042".</summary>
    public string[] Examples { get; init; } = [];

    /// <summary>The shape of the value, e.g. "ISO 6346 container number: 4 letters, 7 digits".</summary>
    public string? Format { get; init; }
}
