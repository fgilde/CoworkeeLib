using System.Text.RegularExpressions;
using Coworkee.Contracts.ExternalApis;
using Coworkee.Core.Results;
using Microsoft.OpenApi;
using Microsoft.OpenApi.Reader;
using Microsoft.OpenApi.YamlReader;

namespace Coworkee.ExternalApis;

/// <summary>
/// Operations of an OpenAPI 3 or Swagger 2 document (JSON or YAML; Microsoft.OpenApi and its YAML reader read both): per path and method the key (operationId, else method and
/// path), the parameters in path, query and header, and the fields of a JSON body (an array body sends the records as an array). References to
/// other files are not followed.
/// </summary>
internal static partial class OpenApiImport
{
    /// <summary>The longest document read.</summary>
    public const int MostCharacters = 5_000_000;

    public sealed record Imported(IReadOnlyList<ExternalApiOperationRequest> Operations, IReadOnlyList<string> Warnings);

    [GeneratedRegex("[^A-Za-z0-9_-]+")]
    private static partial Regex NotKey();

    public static Result<Imported> Read(string document)
    {
        if (string.IsNullOrWhiteSpace(document) || document.Length > MostCharacters)
        {
            return Error.Validation("Document", "The document is empty or larger than 5 million characters.");
        }

        // JSON starts with "{" (after a byte order mark or blanks); everything else is read as YAML
        var json = document.TrimStart('\uFEFF', ' ', '\t', '\r', '\n').StartsWith('{');
        var format = json ? OpenApiConstants.Json : OpenApiConstants.Yaml;
        var settings = new OpenApiReaderSettings { LoadExternalRefs = false };
        settings.TryAddReader(OpenApiConstants.Yaml, new OpenApiYamlReader());
        ReadResult read;
        try
        {
            read = OpenApiDocument.Parse(document, format, settings);
        }
        catch (Exception exception) when (exception is OpenApiException or FormatException or System.Text.Json.JsonException or InvalidOperationException
            or SharpYaml.YamlException)
        {
            return Error.Validation("Document", $"The document is no OpenAPI or Swagger document (JSON or YAML): {exception.Message}");
        }

        if (read.Document?.Paths is not { Count: > 0 } paths)
        {
            var reason = read.Diagnostic?.Errors.FirstOrDefault()?.Message;
            return Error.Validation("Document", reason is null ? "The document has no operations." : $"The document is no OpenAPI or Swagger document (JSON or YAML): {reason}");
        }

        var operations = new List<ExternalApiOperationRequest>();
        var warnings = (read.Diagnostic?.Errors ?? []).Take(10).Select(e => e.Message).ToList();
        foreach (var (path, item) in paths)
        {
            foreach (var (method, operation) in item.Operations ?? [])
            {
                if (!ExternalApiAdmin.Methods.Contains(method.Method.ToUpperInvariant()))
                {
                    continue;
                }

                var key = Key(operation.OperationId ?? $"{method.Method}-{path}");
                if (operations.Any(o => o.Key == key))
                {
                    warnings.Add($"{key}: the key is there twice; the second is left out.");
                    continue;
                }

                var parameters = (item.Parameters ?? []).Concat(operation.Parameters ?? [])
                    .Where(p => p.Name is not null && p.In is ParameterLocation.Path or ParameterLocation.Query or ParameterLocation.Header)
                    // an operation's parameter replaces the path's of the same name and place
                    .GroupBy(p => (p.Name, p.In)).Select(g => g.Last())
                    .Select(p => new ExternalApiParameter(p.Name!, p.In switch
                    {
                        ParameterLocation.Path => ExternalApiParameterLocation.Path,
                        ParameterLocation.Header => ExternalApiParameterLocation.Header,
                        _ => ExternalApiParameterLocation.Query,
                    }, p.Required || p.In == ParameterLocation.Path, null, Cut(p.Description)))
                    .ToList();
                var (mode, fields) = Body(operation.RequestBody);
                operations.Add(new ExternalApiOperationRequest(
                    Guid.Empty, key, Cut(operation.Summary ?? operation.OperationId ?? $"{method.Method} {path}", 200)!, method.Method.ToUpperInvariant(), path, parameters, mode, fields));
            }
        }

        return new Imported(operations, warnings);
    }

    private static (ExternalApiBodyMode Mode, IReadOnlyList<string> Fields) Body(IOpenApiRequestBody? body)
    {
        var schema = body?.Content?.FirstOrDefault(c => c.Key.Contains("json", StringComparison.OrdinalIgnoreCase)).Value?.Schema;
        if (schema is null)
        {
            return (body?.Content is { Count: > 0 } ? ExternalApiBodyMode.PerRecord : ExternalApiBodyMode.None, []);
        }

        var array = schema.Type is { } type && type.HasFlag(JsonSchemaType.Array);
        var item = array ? schema.Items : schema;
        return (array ? ExternalApiBodyMode.Array : ExternalApiBodyMode.PerRecord, [.. (item?.Properties?.Keys ?? []).Take(200)]);
    }

    private static string Key(string text)
    {
        var key = NotKey().Replace(text, "-").Trim('-', '_');
        return key.Length == 0 ? "operation" : key.Length > 100 ? key[..100] : key;
    }

    private static string? Cut(string? text, int length = 500) => text is null ? null : text.Length <= length ? text : text[..length];
}
