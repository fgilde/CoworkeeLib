namespace Coworkee.Contracts.Extraction;

/// <summary>What the client may offer: extraction needs a configured AI model; text and OCR come from the text extraction server (Apache Tika).</summary>
/// <param name="Ai">An AI model is configured.</param>
/// <param name="TextReader">The text extraction server is configured: text of PDFs, Office files and mails.</param>
/// <param name="Ocr">Scans and pictures are read with OCR.</param>
public sealed record ExtractionAvailabilityDto(bool Ai, bool TextReader, bool Ocr, bool CanView, bool CanRun, bool CanCorrect);
