using System.Text;
using Kiota.Builder.Configuration;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.OpenApi;
using static Coworkee.Developer.Tests.SdkApp;

namespace Coworkee.Developer.Tests;

/// <summary>The generator's cache and cleanup when runs go wrong, its document reads, and the path its READMEs call first.</summary>
public sealed class SdkGeneratorTests
{
    private static readonly SdkLanguage CSharp = SdkLanguage.Find("csharp")!;

    [Fact]
    public async Task A_run_that_ignores_the_timeout_keeps_its_folder_and_its_place_until_it_ends()
    {
        await using var app = await StartAsync();
        var generator = app.Generator();
        generator.Timeout = TimeSpan.FromMilliseconds(200);
        generator.FailureHold = TimeSpan.Zero;
        var orphan = new TaskCompletionSource();
        var folders = new List<string>();
        generator.Generate = async (configuration, _) =>
        {
            folders.Add(Path.GetDirectoryName(configuration.OutputPath)!);
            if (folders.Count == 1)
            {
                // Kiota stuck in a stage that does not watch the token
                await orphan.Task;
            }

            await WriteAsync(configuration);
        };

        await Should.ThrowAsync<TimeoutException>(() => PackageAsync(app, Ct));
        // the next request gets the same answer instead of starting a second run beside the stuck one, whose folder stays
        await Should.ThrowAsync<TimeoutException>(() => PackageAsync(app, Ct));
        folders.Count.ShouldBe(1);
        Directory.Exists(folders[0]).ShouldBeTrue();

        orphan.SetResult();
        await WaitUntilAsync(() => generator.Generations == 0);
        Directory.Exists(folders[0]).ShouldBeFalse();
        // the real package of the next run took longer than 200 ms on a loaded CI runner
        generator.Timeout = TimeSpan.FromSeconds(30);
        (await PackageAsync(app, Ct)).ShouldNotBeEmpty();
        folders.Count.ShouldBe(2);
    }

    [Fact]
    public async Task A_run_that_never_returns_gives_up_its_place_after_a_while()
    {
        await using var app = await StartAsync();
        var generator = app.Generator();
        generator.Timeout = TimeSpan.FromMilliseconds(100);
        generator.Abandon = TimeSpan.FromMilliseconds(300);
        generator.FailureHold = TimeSpan.Zero;
        var never = new TaskCompletionSource();
        var runs = 0;
        generator.Generate = async (configuration, _) =>
        {
            if (Interlocked.Increment(ref runs) == 1)
            {
                await never.Task;
            }

            await WriteAsync(configuration);
        };

        await Should.ThrowAsync<TimeoutException>(() => PackageAsync(app, Ct));
        await WaitUntilAsync(() => generator.Generations == 0);

        // the next request starts a fresh run instead of getting the stuck one's timeout for good; the real package of that run took longer
        // than 100 ms on a loaded CI runner
        generator.Timeout = TimeSpan.FromSeconds(30);
        (await PackageAsync(app, Ct)).ShouldNotBeEmpty();
        runs.ShouldBe(2);
        never.SetResult();
    }

    [Fact]
    public async Task A_failed_generation_nobody_waited_for_any_more_is_not_kept()
    {
        await using var app = await StartAsync();
        var generator = app.Generator();
        generator.FailureHold = TimeSpan.Zero;
        var gate = new TaskCompletionSource();
        var runs = 0;
        generator.Generate = async (configuration, _) =>
        {
            if (Interlocked.Increment(ref runs) == 1)
            {
                await gate.Task;
                throw new InvalidOperationException("broken description");
            }

            await WriteAsync(configuration);
        };

        using (var aborted = new CancellationTokenSource())
        {
            var waiting = PackageAsync(app, aborted.Token);
            await WaitUntilAsync(() => runs == 1);
            await aborted.CancelAsync();
            await Should.ThrowAsync<OperationCanceledException>(() => waiting);
        }

        gate.SetResult();
        await WaitUntilAsync(() => generator.Generations == 0);
        (await PackageAsync(app, Ct)).ShouldNotBeEmpty();
        runs.ShouldBe(2);
    }

    [Fact]
    public async Task A_failing_language_is_not_generated_again_back_to_back()
    {
        await using var app = await StartAsync();
        var generator = app.Generator();
        generator.FailureHold = TimeSpan.FromMilliseconds(500);
        var runs = 0;
        generator.Generate = async (configuration, _) =>
        {
            if (Interlocked.Increment(ref runs) == 1)
            {
                throw new InvalidOperationException("broken description");
            }

            await WriteAsync(configuration);
        };

        await Should.ThrowAsync<InvalidOperationException>(() => PackageAsync(app, Ct));
        // the next visitor gets the same failure instead of a second Kiota run
        await Should.ThrowAsync<InvalidOperationException>(() => PackageAsync(app, Ct));
        runs.ShouldBe(1);

        await WaitUntilAsync(() => generator.Generations == 0);
        (await PackageAsync(app, Ct)).ShouldNotBeEmpty();
        runs.ShouldBe(2);
    }

    [Fact]
    public async Task A_held_failure_ends_when_the_app_stops()
    {
        await using var app = await StartAsync();
        var generator = app.Generator();
        generator.FailureHold = TimeSpan.FromHours(1);
        generator.Generate = (_, _) => throw new InvalidOperationException("broken description");

        await Should.ThrowAsync<InvalidOperationException>(() => PackageAsync(app, Ct));
        generator.Generations.ShouldBe(1);

        await app.StopAsync(Ct);
        await WaitUntilAsync(() => generator.Generations == 0);
    }

    [Fact]
    public async Task The_document_of_a_version_is_read_once_for_every_download_and_guide()
    {
        await using var app = await StartAsync();
        var generator = app.Generator();
        generator.Generate = (configuration, _) => WriteAsync(configuration);
        var v1 = new CountingDocuments(app, 1);

        await generator.PackageAsync(CSharp, 1, v1, "https://shop.example.com", Ct);
        await generator.PackageAsync(CSharp, 1, v1, "https://shop.example.com", Ct);
        await generator.PackageAsync(SdkLanguage.Find("go")!, 1, v1, "https://shop.example.com", Ct);
        await generator.GuideAsync(CSharp, 1, v1, "https://shop.example.com", Ct);

        v1.Reads.ShouldBe(1);
        var v2 = new CountingDocuments(app, 2);
        (await generator.GuideAsync(CSharp, 2, v2, "https://shop.example.com", Ct)).FirstCall.ShouldContain("client.Api.V2.Parcels.GetAsync()");
        v2.Reads.ShouldBe(1);
    }

    [Fact]
    public void A_nullable_reference_becomes_its_schema_before_kiota_reads_it()
    {
        var json = System.Text.Json.Nodes.JsonNode.Parse("""
            { "a": { "description": "d", "oneOf": [ { "type": "null" }, { "$ref": "#/components/schemas/Size" } ] },
              "b": { "oneOf": [ { "type": "string" }, { "type": "integer" } ] } }
            """);

        SdkGenerator.Unwrap(json);

        json!["a"]!.ToJsonString().ShouldBe("""{"description":"d","$ref":"#/components/schemas/Size"}""");
        // a real choice stays one
        json["b"]!["oneOf"]!.AsArray().Count.ShouldBe(2);
    }

    [Fact]
    public void Nullable_choices_and_type_arrays_lose_only_their_null()
    {
        var json = System.Text.Json.Nodes.JsonNode.Parse("""
            { "three": { "anyOf": [ { "$ref": "#/components/schemas/A" }, { "type": "null" }, { "$ref": "#/components/schemas/B" } ] },
              "typed": { "type": [ "string", "null" ], "format": "date-time" },
              "several": { "type": [ "string", "integer", "null" ] },
              "outer": { "description": "outer", "oneOf": [ { "type": "null" }, { "description": "inner", "$ref": "#/components/schemas/C" } ] },
              "nested": { "items": { "oneOf": [ { "type": "null" }, { "$ref": "#/components/schemas/D" } ] } } }
            """);

        SdkGenerator.Unwrap(json);

        json!["three"]!.ToJsonString().ShouldBe("""{"anyOf":[{"$ref":"#/components/schemas/A"},{"$ref":"#/components/schemas/B"}]}""");
        json["typed"]!.ToJsonString().ShouldBe("""{"type":"string","format":"date-time"}""");
        json["several"]!.ToJsonString().ShouldBe("""{"type":["string","integer"]}""");
        // the outer description wins over the inner one
        json["outer"]!.ToJsonString().ShouldBe("""{"description":"outer","$ref":"#/components/schemas/C"}""");
        json["nested"]!.ToJsonString().ShouldBe("""{"items":{"$ref":"#/components/schemas/D"}}""");
    }

    [Fact]
    public void Odd_type_arrays_and_literal_values_survive_the_unwrap()
    {
        var json = System.Text.Json.Nodes.JsonNode.Parse("""
            { "onlyNull": { "type": [ "null" ], "description": "d" },
              "odd": { "type": [ "string", 1, "null" ] },
              "literal": { "type": "object", "example": { "type": [ "string", "null" ] }, "default": { "oneOf": [ { "type": "null" }, { "type": "string" } ] },
                "properties": { "example": { "oneOf": [ { "type": "null" }, { "type": "string" } ] } } } }
            """);

        SdkGenerator.Unwrap(json);

        json!["onlyNull"]!.ToJsonString().ShouldBe("""{"description":"d"}""");
        json["odd"]!.ToJsonString().ShouldBe("""{"type":["string",1]}""");
        // example payloads stay as written; a property named example is a schema
        json["literal"]!.ToJsonString().ShouldBe("""
            {"type":"object","example":{"type":["string","null"]},"default":{"oneOf":[{"type":"null"},{"type":"string"}]},"properties":{"example":{"type":"string"}}}
            """);
    }

    [Fact]
    public void The_first_call_takes_the_shortest_path_every_language_spells_as_kiota_names_it()
    {
        var sample = SdkGenerator.Sample(Document("/api/v1/class", "/api/v1/import", "/api/v1/a$b/c", "/api/v1/things/{id}", "/api/v1/api-keys", "/api/v1/zebras"));

        // reserved words (class in TypeScript, import in Python) are escaped by Kiota: such paths are left out
        sample.ShouldBe(["api", "v1", "api-keys"]);
        SdkGenerator.Sample(Document("/api/v1/class")).ShouldBeNull();
    }

    [Theory]
    [InlineData("csharp", "client.Api.V1.ApiKeys.Twofa.GetAsync()")]
    [InlineData("typescript", "client.api.v1.apiKeys.twofa.get()")]
    [InlineData("python", "client.api.v1.api_keys.twofa.get()")]
    [InlineData("go", "client.Api().V1().ApiKeys().Twofa().Get(")]
    public void The_first_call_names_the_request_builders_as_kiota_does(string language, string call)
    {
        var package = new SdkPackage(SdkLanguage.Find(language)!, new SdkNames("Shop"), 1, "https://shop.example.com", ["api", "v1", "api-keys", "2fa"]);

        package.Language.Guide(package).FirstCall.ShouldContain(call);
    }

    private static Task<byte[]> PackageAsync(WebApplication app, CancellationToken cancellationToken) =>
        app.Generator().PackageAsync(CSharp, 1, app.Services.GetRequiredKeyedService<IOpenApiDocumentProvider>("v1"), "https://shop.example.com",
            cancellationToken);

    private static byte[] Document(params string[] paths) => Encoding.UTF8.GetBytes(
        $$"""{ "openapi": "3.1.1", "paths": { {{string.Join(", ", paths.Select(p => $"\"{p}\": {{ \"get\": {{}} }}"))}} } }""");

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        for (var i = 0; i < 100 && !condition(); i++)
        {
            await Task.Delay(50, Ct);
        }

        condition().ShouldBeTrue();
    }

    private static async Task WriteAsync(GenerationConfiguration configuration)
    {
        Directory.CreateDirectory(configuration.OutputPath);
        await File.WriteAllTextAsync(Path.Combine(configuration.OutputPath, configuration.ClientClassName + ".cs"), "// client", Ct);
    }

    private sealed class CountingDocuments(WebApplication app, int version) : IOpenApiDocumentProvider
    {
        private readonly IOpenApiDocumentProvider _inner = app.Services.GetRequiredKeyedService<IOpenApiDocumentProvider>($"v{version}");

        public int Reads { get; private set; }

        public Task<OpenApiDocument> GetOpenApiDocumentAsync(CancellationToken cancellationToken = default)
        {
            Reads++;
            return _inner.GetOpenApiDocumentAsync(cancellationToken);
        }
    }
}
