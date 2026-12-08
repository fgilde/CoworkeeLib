using System.Text.Json;

namespace Coworkee.Contracts.Extraction;

/// <param name="Values">The corrected object, in the shape of the schema.</param>
public sealed record SaveExtractionCorrectionsRequest(JsonElement Values);
