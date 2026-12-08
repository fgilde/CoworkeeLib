using Coworkee.Contracts.Extraction;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Coworkee.Extraction;

/// <summary>Limits from "Coworkee:Extraction" and the schemas clients may name by key, added in code with AddDocumentExtraction.</summary>
public sealed class DocumentExtractionOptions
{
    public const string Section = "Coworkee:Extraction";

    /// <summary>The languages Tesseract reads scans and pictures in, joined with <c>+</c> (Tesseract codes: eng, deu, fra, spa, ita, ...).</summary>
    public string OcrLanguages { get; set; } = "eng+deu";

    /// <summary>Scans and pictures are read with OCR when the text extraction server is configured; false skips OCR.</summary>
    public bool Ocr { get; set; } = true;

    /// <summary>Long documents go to the AI in parts of at most this many pages; the parts' values are merged.</summary>
    public int PagesPerChunk { get; set; } = 8;

    /// <summary>A part ends earlier when its text grows beyond this many characters.</summary>
    public int MaxChunkCharacters { get; set; } = 60_000;

    /// <summary>Pages beyond this are not extracted (a warning says so).</summary>
    public int MaxPages { get; set; } = 200;

    /// <summary>The largest document read.</summary>
    public long MaxFileBytes { get; set; } = 50 * 1024 * 1024;

    /// <summary>How long the text extraction server may take for one document (OCR of many pages takes minutes).</summary>
    public TimeSpan TextTimeout { get; set; } = TimeSpan.FromMinutes(5);

    /// <summary>The days stored extractions are kept when the Retention module has no setting for them; 0 keeps them.</summary>
    public int KeepDays { get; set; }

    internal Dictionary<string, ExtractionSchema> Schemas { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Clients (the panel, the API) may extract with <paramref name="schema"/> by its key; <c>auto</c> is always there (<see cref="ExtractionSchema.Auto"/>).</summary>
    public DocumentExtractionOptions AddSchema(ExtractionSchema schema)
    {
        if (schema.Key is not { Length: > 0 } key)
        {
            throw new ArgumentException("A schema clients name needs a key.", nameof(schema));
        }

        if (schema.Problem() is { } problem)
        {
            throw new ArgumentException($"Schema '{key}': {problem}", nameof(schema));
        }

        Schemas[key] = schema;
        return this;
    }

    /// <summary>The schema of that key: an added one, or <see cref="ExtractionSchema.Auto"/> for <c>auto</c>.</summary>
    public ExtractionSchema? FindSchema(string key) =>
        Schemas.TryGetValue(key, out var schema) ? schema : string.Equals(key, "auto", StringComparison.OrdinalIgnoreCase) ? ExtractionSchema.Auto() : null;
}

public static class DocumentExtractionServiceCollectionExtensions
{
    /// <summary>Schemas and limits of the extraction, e.g. <c>services.AddDocumentExtraction(e => e.AddSchema(ExtractionSchema.For&lt;Invoice&gt;("invoice")))</c>.</summary>
    public static IServiceCollection AddDocumentExtraction(this IServiceCollection services, Action<DocumentExtractionOptions> configure) => services.Configure(configure);

    /// <summary>Documents of source kind <paramref name="kind"/> are opened by <typeparamref name="TResolver"/> (scoped, keyed by the kind).</summary>
    public static IServiceCollection AddDocumentSource<TResolver>(this IServiceCollection services, string kind)
        where TResolver : class, IDocumentSourceResolver
    {
        if (kind.Length is 0 or > 64 || kind.Contains(':', StringComparison.Ordinal))
        {
            throw new ArgumentException("A source kind has 1 to 64 characters without a colon.", nameof(kind));
        }

        services.TryAddKeyedScoped<IDocumentSourceResolver, TResolver>(kind);
        return services;
    }
}
