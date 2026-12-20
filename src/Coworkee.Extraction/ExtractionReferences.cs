using System.Globalization;
using Coworkee.Application.Ai;
using Coworkee.Contracts.Extraction;
using Microsoft.Extensions.DependencyInjection;
using SkiaSharp;

namespace Coworkee.Extraction;

/// <summary>
/// The reference pictures of a schema's fields as labelled files for the AI: opened as the current user, the region drawn in red, each with a text
/// that names the field and the region. Pictures only, and only when the model reads them; one that cannot be opened is left out.
/// </summary>
internal static class ExtractionReferences
{
    /// <summary>The most reference pictures of one extraction (the document itself and the model's limit of files per request stay below).</summary>
    public const int MaxPictures = 8;

    /// <summary>The largest reference picture.</summary>
    public const int MaxBytes = 2 * 1024 * 1024;

    public const string Preamble =
        "The following pictures are excerpts of earlier documents. Each shows where the value of one field usually stands. Use them only to see where to look: the values to extract are in the document, NOT in the examples.";

    public const string DocumentLabel = "The document to extract from:";

    public static async Task<List<AiChatFile>> CollectAsync(IServiceProvider services, IAiStructuredGenerator ai, ExtractionSchema schema, CancellationToken cancellationToken)
    {
        var files = new List<AiChatFile>();
        foreach (var field in schema.Fields.SelectMany(f => f.Fields is { Count: > 0 } nested ? [f, .. nested] : new[] { f }))
        {
            foreach (var reference in (field.References ?? []).Take(ExtractionField.MaxReferences))
            {
                if (files.Count == MaxPictures)
                {
                    return files;
                }

                if (services.GetKeyedService<IDocumentSourceResolver>(reference.SourceKind) is not { } resolver
                    || await resolver.OpenAsync(reference.SourceId, cancellationToken) is not { IsSuccess: true } opened
                    || opened.Value is not { Bytes.Length: > 0 and <= MaxBytes } content
                    || !content.ContentType.StartsWith("image/", StringComparison.OrdinalIgnoreCase)
                    || !await ai.ReadsAsync(content.ContentType, cancellationToken))
                {
                    continue;
                }

                var (bytes, type) = Mark(content, reference.Region);
                var label = Label(field, reference);
                files.Add(new AiChatFile(content.FileName, type, bytes, files.Count == 0 ? $"{Preamble}\n\n{label}" : label));
            }
        }

        return files;
    }

    /// <summary>What the model reads before a reference picture.</summary>
    public static string Label(ExtractionField field, ExtractionReference reference)
    {
        static string Percent(double value) => Math.Round(value * 100).ToString(CultureInfo.InvariantCulture);
        var text = $"Example for the field \"{field.Label}\" ({field.Name}).";
        if (reference.Hint is { Length: > 0 } hint)
        {
            text += $" Hint: {hint}.";
        }

        if (reference.Region is { IsValid: true } region)
        {
            text += $" The relevant area is marked red in the picture and lies at about x={Percent(region.X)}%, y={Percent(region.Y)}%, width={Percent(region.Width)}%, " +
                $"height={Percent(region.Height)}% (relative to the picture, origin top left).";
        }

        return text + " Use this example to see where the field stands in the document. Do NOT take the values from the example.";
    }

    /// <summary>The picture with the region drawn as a red frame; the picture as it is without a region, or when it cannot be decoded.</summary>
    public static (byte[] Bytes, string ContentType) Mark(DocumentContent content, ExtractionRegion? region)
    {
        if (region is not { IsValid: true })
        {
            return (content.Bytes, content.ContentType);
        }

        using var image = SKImage.FromEncodedData(content.Bytes);
        if (image is null)
        {
            return (content.Bytes, content.ContentType);
        }

        using var surface = SKSurface.Create(new SKImageInfo(image.Width, image.Height, SKColorType.Rgba8888, SKAlphaType.Premul));
        var canvas = surface.Canvas;
        canvas.DrawImage(image, 0, 0);
        using var paint = new SKPaint { Color = SKColors.Red, Style = SKPaintStyle.Stroke, StrokeWidth = Math.Max(3f, Math.Min(image.Width, image.Height) / 150f), IsAntialias = true };
        canvas.DrawRect(SKRect.Create((float)(region.X * image.Width), (float)(region.Y * image.Height), (float)(region.Width * image.Width), (float)(region.Height * image.Height)), paint);
        using var snapshot = surface.Snapshot();
        var png = content.ContentType.Equals("image/png", StringComparison.OrdinalIgnoreCase);
        using var data = snapshot.Encode(png ? SKEncodedImageFormat.Png : SKEncodedImageFormat.Jpeg, 90);
        return (data.ToArray(), png ? "image/png" : "image/jpeg");
    }
}
