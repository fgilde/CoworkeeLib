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
/// version): concurrent requests wait for the same one, a failed one is tried again by the next request. Each generation is bounded in time
/// (<see cref="Timeout"/>) and size (<see cref="MaxBytes"/>) and works in a temporary folder that is removed afterwards.
/// </summary>
internal sealed class SdkGenerator(IHostEnvironment environment, ILoggerFactory loggers)
{
    private static readonly HttpClient Http = new();

    private readonly ConcurrentDictionary<SdkKey, Task<GeneratedSdk>> _cache = new();

    public SdkNames Names { get; } = SdkNames.From(environment.ApplicationName);

    internal TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(60);

    internal long MaxBytes { get; set; } = 64 * 1024 * 1024;

    /// <summary>Runs the generator; Kiota unless a test replaces it.</summary>
    internal Func<GenerationConfiguration, CancellationToken, Task> Generate { get; set; } = async (configuration, cancellationToken) =>
    {
        var builder = new KiotaBuilder(loggers.CreateLogger<KiotaBuilder>(), configuration, Http, false, null);
        if (!await builder.GenerateClientAsync(cancellationToken))
        {
            throw new InvalidOperationException("Kiota generated no client.");
        }
    };

    /// <summary>The zip of <paramref name="language"/> for API version <paramref name="version"/>; its README names <paramref name="baseUrl"/>.</summary>
    /// <exception cref="TimeoutException">The generation took longer than <see cref="Timeout"/>.</exception>
    public async Task<byte[]> PackageAsync(SdkLanguage language, int version, IOpenApiDocumentProvider documents, string baseUrl, CancellationToken cancellationToken)
    {
        var document = await DocumentAsync(documents, cancellationToken);
        var sdk = await GetAsync(new SdkKey(Convert.ToHexString(SHA256.HashData(document)), language.Id, version), language, document, cancellationToken);
        var package = new SdkPackage(language, Names, version, baseUrl, sdk.ClientFile, sdk.Sample);
        using var output = new MemoryStream();
        output.Write(sdk.Zip);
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

    // the document without its servers: behind the BFF they name the API host, which the client must not call by default (the README sets the base URL)
    private static async Task<byte[]> DocumentAsync(IOpenApiDocumentProvider documents, CancellationToken cancellationToken)
    {
        var document = await documents.GetOpenApiDocumentAsync(cancellationToken);
        using var stream = new MemoryStream();
        await document.SerializeAsJsonAsync(stream, OpenApiSpecVersion.OpenApi3_1, cancellationToken);
        var json = JsonNode.Parse(stream.ToArray())!.AsObject();
        json.Remove("servers");
        return Encoding.UTF8.GetBytes(json.ToJsonString());
    }

    private async Task<GeneratedSdk> GetAsync(SdkKey key, SdkLanguage language, byte[] document, CancellationToken cancellationToken)
    {
        // a version's document changes only with a new deployment: generations of its earlier one are not asked for again
        foreach (var stale in _cache.Keys.Where(k => k.Version == key.Version && k.Hash != key.Hash))
        {
            _cache.TryRemove(stale, out _);
        }

        // single flight: only the request whose task went into the cache starts it, the others wait for that one
        var start = new Task<Task<GeneratedSdk>>(() => GenerateAsync(language, document));
        var proxy = start.Unwrap();
        var generation = _cache.GetOrAdd(key, proxy);
        if (ReferenceEquals(generation, proxy))
        {
            start.Start(TaskScheduler.Default);
        }

        try
        {
            return await generation.WaitAsync(cancellationToken);
        }
        catch when (generation.IsFaulted || generation.IsCanceled)
        {
            _cache.TryRemove(KeyValuePair.Create(key, generation));
            throw;
        }
    }

    private async Task<GeneratedSdk> GenerateAsync(SdkLanguage language, byte[] document)
    {
        var directory = Path.Combine(Path.GetTempPath(), "coworkee-sdk-" + Guid.NewGuid().ToString("N"));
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
            try
            {
                await Generate(configuration, timeout.Token).WaitAsync(timeout.Token);
            }
            catch (OperationCanceledException) when (timeout.IsCancellationRequested)
            {
                throw new TimeoutException($"Generating the {language.Name} SDK took longer than {Timeout.TotalSeconds:0} seconds.");
            }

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

            // the entry file of the client is the one file Kiota writes at the top
            var client = files.Select(f => Path.GetRelativePath(output, f)).Where(f => !f.Contains(Path.DirectorySeparatorChar)).Order().FirstOrDefault() ?? Names.Client;
            return new GeneratedSdk(zipped.ToArray(), client, Sample(document));
        }
        finally
        {
            try
            {
                Directory.Delete(directory, recursive: true);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                loggers.CreateLogger<SdkGenerator>().LogWarning(e, "The SDK generation folder {Directory} could not be removed", directory);
            }
        }
    }

    // the README's first call: the shortest GET without path parameters
    private static IReadOnlyList<string>? Sample(byte[] document) =>
        JsonNode.Parse(document)?["paths"]?.AsObject()
            .Where(p => !p.Key.Contains('{') && p.Value?["get"] is not null)
            .Select(p => p.Key.Split('/', StringSplitOptions.RemoveEmptyEntries))
            .Where(s => s.Length > 0)
            .OrderBy(s => s.Length).ThenBy(s => string.Join('/', s), StringComparer.Ordinal)
            .FirstOrDefault();

    private sealed record SdkKey(string Hash, string Language, int Version);

    private sealed record GeneratedSdk(byte[] Zip, string ClientFile, IReadOnlyList<string>? Sample);
}
