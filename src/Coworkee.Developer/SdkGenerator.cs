using System.Collections.Concurrent;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using Kiota.Builder;
using Kiota.Builder.Configuration;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.OpenApi;

namespace Coworkee.Developer;

/// <summary>
/// Generates the SDK downloads with Kiota in this process from the app's own OpenAPI document. One generation per (document hash, language,
/// version): concurrent requests wait for the same one, a failed one is tried again by the next request once its run has ended. Each generation is
/// bounded in time (<see cref="Timeout"/>) and size (<see cref="MaxBytes"/>) and works in a temporary folder that goes when its run ends.
/// </summary>
internal sealed class SdkGenerator(IHostEnvironment environment, IHostApplicationLifetime lifetime, ILoggerFactory loggers)
{
    private static readonly HttpClient Http = new();

    private readonly ConcurrentDictionary<SdkKey, Task<byte[]>> _cache = new();

    // a version's document changes only with a new deployment: it is read, cleaned and hashed once
    private readonly ConcurrentDictionary<int, Task<SdkDocument>> _documents = new();

    public SdkNames Names { get; } = SdkNames.From(environment.ApplicationName);

    internal TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(60);

    // ponytail: a Kiota run that ignores the timeout keeps its thread and folder; after this long its place in the cache goes anyway, so the next
    // request may start a fresh run beside it. A run that can really be stopped needs Kiota in a child process
    internal TimeSpan Abandon { get; set; } = TimeSpan.FromMinutes(10);

    internal long MaxBytes { get; set; } = 64 * 1024 * 1024;

    // a language that fails every time would otherwise run again for the very next visitor (with public docs, anyone): its failure stays this long
    internal TimeSpan FailureHold { get; set; } = TimeSpan.FromMinutes(1);

    /// <summary>Generations in the cache, finished or running.</summary>
    internal int Generations => _cache.Count;

    /// <summary>Runs the generator; Kiota unless a test replaces it.</summary>
    internal Func<GenerationConfiguration, CancellationToken, Task> Generate { get; set; } = async (configuration, cancellationToken) =>
    {
        var builder = new KiotaBuilder(loggers.CreateLogger<KiotaBuilder>(), configuration, Http, false, null);
        if (!await builder.GenerateClientAsync(cancellationToken))
        {
            throw new InvalidOperationException("Kiota generated no client.");
        }
    };

    /// <summary>The file name of the zip of <paramref name="language"/> for API version <paramref name="version"/>, for the download and the portal.</summary>
    public string ZipName(SdkLanguage language, int version) => $"{Names.Lower}-sdk-{language.Id}-v{version}.zip";

    /// <summary>The zip of <paramref name="language"/> for API version <paramref name="version"/>; its README names <paramref name="baseUrl"/>.</summary>
    /// <exception cref="TimeoutException">The generation took longer than <see cref="Timeout"/>.</exception>
    public async Task<byte[]> PackageAsync(SdkLanguage language, int version, IOpenApiDocumentProvider documents, string baseUrl, CancellationToken cancellationToken)
    {
        var document = await DocumentAsync(version, documents, cancellationToken);
        var zipped = await GetAsync(new SdkKey(document.Hash, language.Id, version), language, document.Json).WaitAsync(cancellationToken);
        var package = new SdkPackage(language, Names, version, baseUrl, document.Sample);
        using var output = new MemoryStream();
        output.Write(zipped);
        using (var zip = new ZipArchive(output, ZipArchiveMode.Update, leaveOpen: true))
        {
            foreach (var (path, content) in language.Files(package))
            {
                await using var entry = await zip.CreateEntry(path).OpenAsync(cancellationToken);
                await entry.WriteAsync(Encoding.UTF8.GetBytes(content.ReplaceLineEndings("\n")), cancellationToken);
            }
        }

        return output.ToArray();
    }

    /// <summary>How to install and call the SDK of <paramref name="language"/> for API version <paramref name="version"/>, as its README says.</summary>
    public async Task<SdkGuide> GuideAsync(SdkLanguage language, int version, IOpenApiDocumentProvider documents, string baseUrl, CancellationToken cancellationToken)
    {
        var document = await DocumentAsync(version, documents, cancellationToken);
        return language.Guide(new SdkPackage(language, Names, version, baseUrl, document.Sample));
    }

    private async Task<SdkDocument> DocumentAsync(int version, IOpenApiDocumentProvider documents, CancellationToken cancellationToken)
    {
        var read = _documents.GetOrAdd(version, _ => ReadAsync(documents));
        try
        {
            return await read.WaitAsync(cancellationToken);
        }
        catch when (read.IsFaulted)
        {
            _documents.TryRemove(KeyValuePair.Create(version, read));
            throw;
        }
    }

    // the document without its servers: behind the BFF they name the API host, which the client must not call by default (the README sets the base URL)
    private static async Task<SdkDocument> ReadAsync(IOpenApiDocumentProvider documents)
    {
        var document = await documents.GetOpenApiDocumentAsync(CancellationToken.None);
        using var stream = new MemoryStream();
        await document.SerializeAsJsonAsync(stream, OpenApiSpecVersion.OpenApi3_1, CancellationToken.None);
        var json = JsonNode.Parse(stream.ToArray())!.AsObject();
        json.Remove("servers");
        Unwrap(json);
        var bytes = Encoding.UTF8.GetBytes(json.ToJsonString());
        return new SdkDocument(bytes, Convert.ToHexString(SHA256.HashData(bytes)), Sample(bytes));
    }

    // single flight: only the request whose task went into the cache starts the run, the others wait for that one
    private Task<byte[]> GetAsync(SdkKey key, SdkLanguage language, byte[] document)
    {
        var result = new TaskCompletionSource<byte[]>(TaskCreationOptions.RunContinuationsAsynchronously);
        var generation = _cache.GetOrAdd(key, result.Task);
        if (ReferenceEquals(generation, result.Task))
        {
            _ = Task.Run(() => RunAsync(key, result, language, document));
        }

        return generation;
    }

    // a run that ended reports after its folder is gone; a timed-out run reports at once and its folder goes, and a failure leaves the cache, only
    // when it has ended, also one that ignored the timeout: until then the next request gets the same failure instead of starting a second run
    // beside it. No waiter is needed for either
    private async Task RunAsync(SdkKey key, TaskCompletionSource<byte[]> result, SdkLanguage language, byte[] document)
    {
        var directory = Path.Combine(Path.GetTempPath(), "coworkee-sdk-" + Guid.NewGuid().ToString("N"));
        var run = Task.CompletedTask;
        Action report;
        try
        {
            Directory.CreateDirectory(directory);
            var description = Path.Combine(directory, "openapi.json");
            await File.WriteAllBytesAsync(description, document);
            var output = Path.Combine(directory, "out");
            var configuration = new GenerationConfiguration
            {
                OpenAPIFilePath = description,
                OutputPath = output,
                Language = language.Kiota,
                ClientClassName = Names.Client,
                ClientNamespaceName = language.Namespace(Names),
                ExcludeBackwardCompatible = true,
                CleanOutput = true,
                ClearCache = true,
                NoWorkspace = true,
            };
            using var timeout = new CancellationTokenSource(Timeout);
            run = Generate(configuration, timeout.Token);
            try
            {
                await run.WaitAsync(timeout.Token);
            }
            catch (OperationCanceledException) when (timeout.IsCancellationRequested)
            {
                throw new TimeoutException($"Generating the {language.Name} SDK took longer than {Timeout.TotalSeconds:0} seconds.");
            }

            var zip = Package(language, output);
            report = () => result.SetResult(zip);
        }
        catch (Exception e)
        {
            report = () => result.SetException(e);
        }

        if (!run.IsCompleted)
        {
            report();
            report = () => { };
        }

        try
        {
            await run.WaitAsync(Abandon);
        }
        catch (TimeoutException) when (!run.IsCompleted)
        {
            loggers.CreateLogger<SdkGenerator>().LogWarning("A {Language} SDK generation still runs {Abandon} after it timed out; it is left behind", language.Name, Abandon);
        }
        catch (Exception e)
        {
            // already reported to the waiters (the failure itself, or the timeout of a run that went on)
            loggers.CreateLogger<SdkGenerator>().LogDebug(e, "An SDK generation run ended with an error");
        }

        try
        {
            Directory.Delete(directory, recursive: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            loggers.CreateLogger<SdkGenerator>().LogWarning(e, "The SDK generation folder {Directory} could not be removed", directory);
        }

        report();
        if (!result.Task.IsCompletedSuccessfully)
        {
            // the hold ends with the app: a stopping host does not wait for it
            await Task.Delay(FailureHold, lifetime.ApplicationStopping).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            _cache.TryRemove(KeyValuePair.Create(key, result.Task));
        }
    }

    private byte[] Package(SdkLanguage language, string output)
    {
        var files = Directory.Exists(output) ? Directory.GetFiles(output, "*", SearchOption.AllDirectories) : [];
        if (files.Length == 0)
        {
            throw new InvalidOperationException($"Kiota generated no {language.Name} files.");
        }

        if (files.Sum(f => new FileInfo(f).Length) > MaxBytes)
        {
            throw new InvalidOperationException($"The {language.Name} SDK is larger than {MaxBytes / 1024 / 1024} MB.");
        }

        var folder = language.Folder(Names);
        using var zipped = new MemoryStream();
        using (var zip = new ZipArchive(zipped, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var file in files)
            {
                zip.CreateEntryFromFile(file, folder + Path.GetRelativePath(output, file).Replace('\\', '/'), CompressionLevel.Optimal);
            }
        }

        return zipped.ToArray();
    }

    // a nullable reference is "oneOf": [{ "type": "null" }, schema] in OpenAPI 3.1: Kiota makes a composed type of it, whose TypeScript writer
    // fails on enums ("deserializeIntoX not found"). Without the null the schema says the same to a generated client, whose properties are
    // nullable anyway. ponytail: handles the null alternative of oneOf/anyOf (two-way becomes the schema, more stay a smaller choice, the outer
    // keys win over the inner ones) and "null" in a type array; OpenAPI 3.0's "nullable": true and nulls inside allOf are left as they are.
    // Literal values (example, default, enum, ...) are data, not schemas: they stay as written, except under a map of schemas named that way
    internal static void Unwrap(JsonNode? node, string? parent = null)
    {
        switch (node)
        {
            case JsonObject schema:
                foreach (var key in new[] { "oneOf", "anyOf" })
                {
                    if (schema[key] is not JsonArray choices || !choices.Any(IsNull))
                    {
                        continue;
                    }

                    foreach (var none in choices.Where(IsNull).ToList())
                    {
                        choices.Remove(none);
                    }

                    if (choices is [JsonObject other])
                    {
                        schema.Remove(key);
                        foreach (var (name, value) in other.ToList())
                        {
                            other.Remove(name);
                            schema[name] ??= value;
                        }
                    }
                }

                if (schema["type"] is JsonArray types && types.Any(IsNullType))
                {
                    var rest = types.Where(t => !IsNullType(t)).Select(t => t?.DeepClone()).ToList();
                    switch (rest)
                    {
                        case []:
                            schema.Remove("type");
                            break;
                        case [var single]:
                            schema["type"] = single;
                            break;
                        default:
                            schema["type"] = new JsonArray([.. rest]);
                            break;
                    }
                }

                var map = parent is "properties" or "patternProperties" or "$defs" or "definitions" or "schemas";
                foreach (var (name, value) in schema.ToList())
                {
                    if (map || name is not ("example" or "examples" or "default" or "enum" or "const"))
                    {
                        Unwrap(value, name);
                    }
                }

                break;
            case JsonArray items:
                foreach (var item in items.ToList())
                {
                    Unwrap(item);
                }

                break;
        }
    }

    private static bool IsNullType(JsonNode? type) => type is JsonValue value && value.TryGetValue<string>(out var name) && name == "null";

    private static bool IsNull(JsonNode? schema) => schema is JsonObject { Count: 1 } only && only["type"]?.GetValueKind() == System.Text.Json.JsonValueKind.String
        && only["type"]!.GetValue<string>() == "null";

    // the README's first call: the shortest GET without path parameters whose segments every language spells by Kiota's rules alone
    internal static IReadOnlyList<string>? Sample(byte[] document) =>
        JsonNode.Parse(document)?["paths"]?.AsObject()
            .Where(p => !p.Key.Contains('{') && p.Value?["get"] is not null)
            .Select(p => p.Key.Split('/', StringSplitOptions.RemoveEmptyEntries))
            .Where(s => s.Length > 0 && s.All(SdkLanguage.Spells))
            .OrderBy(s => s.Length).ThenBy(s => string.Join('/', s), StringComparer.Ordinal)
            .FirstOrDefault();

    private sealed record SdkKey(string Hash, string Language, int Version);

    private sealed record SdkDocument(byte[] Json, string Hash, IReadOnlyList<string>? Sample);
}
