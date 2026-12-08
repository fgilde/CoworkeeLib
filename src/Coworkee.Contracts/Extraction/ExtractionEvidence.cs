namespace Coworkee.Contracts.Extraction;

/// <param name="Field">The path of the value: <c>invoiceNumber</c>, an entry's value <c>lines[2].amount</c>.</param>
/// <param name="Confidence">How sure the AI is, from 0 to 1.</param>
/// <param name="Page">The page the value was found on, counted from 1.</param>
/// <param name="Quote">A short passage of the document the value comes from.</param>
public sealed record ExtractionEvidence(string Field, double? Confidence = null, int? Page = null, string? Quote = null);
