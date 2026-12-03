using System.Net;
using System.Net.Http.Json;
using Coworkee.Contracts.ApiDocs;
using Kiota.Builder.Configuration;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.TestHost;
using static Coworkee.Developer.Tests.SdkApp;

namespace Coworkee.Developer.Tests;

public sealed class SdkDownloadTests
{
    [Theory]
    [InlineData("Production", true)]
    [InlineData("Development", false)]
    public async Task Without_docs_or_portal_the_sdk_addresses_answer_404(string environment, bool portal)
    {
        await using var app = await StartAsync(environment, portal, publicDocs: true);
        var client = app.SignedIn();

        (await client.GetAsync("/api/v1/developer/sdks", Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await client.GetAsync("/api/v1/developer/sdks/csharp", Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Signed_in_mode_refuses_visitors_without_a_sign_in_or_the_permission()
    {
        await using var app = await StartAsync();
        Fake(app);

        foreach (var path in new[] { "/api/v1/developer/sdks", "/api/v1/developer/sdks/csharp" })
        {
            var anonymous = await app.GetTestClient().GetAsync(path, Ct);
            anonymous.StatusCode.ShouldBe(HttpStatusCode.Unauthorized, path);
            anonymous.Content.Headers.ContentType!.MediaType.ShouldBe("application/problem+json");
            (await app.SignedIn(permission: false).GetAsync(path, Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden, path);
            (await app.SignedIn().GetAsync(path, Ct)).StatusCode.ShouldBe(HttpStatusCode.OK, path);
        }
    }

    [Fact]
    public async Task Public_mode_serves_visitors_without_a_sign_in()
    {
        await using var app = await StartAsync(publicDocs: true);
        Fake(app);
        var client = app.GetTestClient();

        (await client.GetAsync("/api/v1/developer/sdks", Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
        var download = await client.GetAsync("/api/v1/developer/sdks/typescript", Ct);
        download.StatusCode.ShouldBe(HttpStatusCode.OK);
        download.Content.Headers.ContentType!.MediaType.ShouldBe("application/zip");
        download.Content.Headers.ContentDisposition!.FileNameStar.ShouldBe("shop-sdk-typescript-v1.zip");
    }

    [Fact]
    public async Task The_list_names_the_languages_and_api_versions()
    {
        await using var app = await StartAsync();

        var sdks = await app.SignedIn().GetFromJsonAsync<DeveloperSdksDto>("/api/v1/developer/sdks", Ct);

        sdks!.Languages.Select(l => l.Id).ShouldBe(["typescript", "csharp", "python", "go"]);
        sdks.Languages.Single(l => l.Id == "csharp").Name.ShouldBe("C#");
        sdks.Versions.ShouldBe([1, 2]);
        // the portal saves the zip under the name a direct download gets
        sdks.Languages.Single(l => l.Id == "csharp").FileName.ShouldBe("shop-sdk-csharp-v1.zip");
    }

    [Fact]
    public async Task The_list_says_how_to_install_and_call_each_sdk_of_the_asked_version_at_the_apps_address()
    {
        await using var app = await StartAsync();
        var client = app.SignedIn();
        client.DefaultRequestHeaders.Add("X-Forwarded-Proto", "https");
        client.DefaultRequestHeaders.Add("X-Forwarded-Host", "shop.example.com");

        var v1 = (await client.GetFromJsonAsync<DeveloperSdksDto>("/api/v1/developer/sdks", Ct))!.Languages.ToDictionary(l => l.Id);
        var v2 = (await client.GetFromJsonAsync<DeveloperSdksDto>("/api/v1/developer/sdks?version=2", Ct))!.Languages.ToDictionary(l => l.Id);

        v1["csharp"].Install!.ShouldContain("dotnet add YourApp.csproj reference Shop.Sdk.csproj");
        v1["csharp"].FirstCall!.ShouldContain("BaseUrl = \"https://shop.example.com\"");
        v1["csharp"].FirstCall!.ShouldContain("await client.Api.V1.Things.GetAsync();");
        v1["typescript"].FirstCall!.ShouldContain("'X-Api-Key'");
        v1["python"].FirstCall!.ShouldContain("from shop_sdk.shop_client import ShopClient");
        v1["go"].Install!.ShouldContain("go mod tidy");
        v2["csharp"].FirstCall!.ShouldContain("await client.Api.V2.Parcels.GetAsync();");
        (await client.GetAsync("/api/v1/developer/sdks?version=3", Ct)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await app.GetTestClient().GetAsync("/api/v1/developer/sdks?version=2", Ct)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    // forwarded values that are not a scheme, a plain host or a plain path stay out of the code samples: the request's own value is used
    [Theory]
    [InlineData("https", "shop.example.com", "@evil.example", "https://shop.example.com")]
    [InlineData("https", "shop.example.com", "//evil.example", "https://shop.example.com")]
    [InlineData("https", "shop.example.com@evil.example", "/app", "https://localhost/app")]
    [InlineData("https", "evil.example/x", "/app", "https://localhost/app")]
    [InlineData("javascript", "shop.example.com", "/app", "http://shop.example.com/app")]
    public async Task Forwarded_values_that_are_no_plain_scheme_host_or_path_are_ignored(string proto, string host, string prefix, string expected)
    {
        await using var app = await StartAsync();
        var client = app.SignedIn();
        client.DefaultRequestHeaders.Add("X-Forwarded-Proto", proto);
        client.DefaultRequestHeaders.Add("X-Forwarded-Host", host);
        client.DefaultRequestHeaders.Add("X-Forwarded-Prefix", prefix);

        var sdks = (await client.GetFromJsonAsync<DeveloperSdksDto>("/api/v1/developer/sdks", Ct))!;

        sdks.Languages.Single(l => l.Id == "csharp").FirstCall!.ShouldContain($"BaseUrl = \"{expected}\"");
        sdks.Languages.ShouldAllBe(l => !l.FirstCall!.Contains("evil.example"));
    }

    [Theory]
    [InlineData("/api/v1/developer/sdks/cobol", "Unknown SDK language", "typescript, csharp, python, go")]
    [InlineData("/api/v1/developer/sdks/csharp?version=3", "Unknown API version", "it has 1, 2")]
    public async Task An_unknown_language_or_version_is_a_400_problem_naming_the_choices(string path, string title, string choices)
    {
        await using var app = await StartAsync();

        var response = await app.SignedIn().GetAsync(path, Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>(Ct);
        problem!.Title.ShouldBe(title);
        problem.Detail!.ShouldContain(choices);
    }

    [Fact]
    public async Task Concurrent_downloads_of_one_language_and_version_generate_once()
    {
        await using var app = await StartAsync();
        var gate = new TaskCompletionSource();
        var runs = 0;
        app.Generator().Generate = async (configuration, cancellationToken) =>
        {
            Interlocked.Increment(ref runs);
            await gate.Task.WaitAsync(cancellationToken);
            await WriteAsync(configuration);
        };
        var client = app.SignedIn();

        var downloads = Enumerable.Range(0, 6).Select(_ => client.GetAsync("/api/v1/developer/sdks/csharp", Ct)).ToList();
        await Task.Delay(300, Ct);
        gate.SetResult();

        (await Task.WhenAll(downloads)).ShouldAllBe(r => r.StatusCode == HttpStatusCode.OK);
        runs.ShouldBe(1);
        (await client.GetAsync("/api/v1/developer/sdks/csharp", Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
        runs.ShouldBe(1);
        (await client.GetAsync("/api/v1/developer/sdks/typescript", Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
        runs.ShouldBe(2);
    }

    [Fact]
    public async Task The_version_picks_the_document_and_has_its_own_generation()
    {
        await using var app = await StartAsync();
        var documents = new List<string>();
        app.Generator().Generate = async (configuration, _) =>
        {
            documents.Add(await File.ReadAllTextAsync(configuration.OpenAPIFilePath, Ct));
            await WriteAsync(configuration);
        };
        var client = app.SignedIn();

        (await client.GetAsync("/api/v1/developer/sdks/csharp", Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
        var v2 = await client.GetAsync("/api/v1/developer/sdks/csharp?version=2", Ct);

        v2.Content.Headers.ContentDisposition!.FileNameStar.ShouldBe("shop-sdk-csharp-v2.zip");
        // each version keeps its generation
        (await client.GetAsync("/api/v1/developer/sdks/csharp?version=1", Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
        documents.Count.ShouldBe(2);
        documents[0].ShouldContain("/api/v1/things");
        documents[0].ShouldNotContain("/api/v2/parcels");
        documents[1].ShouldContain("/api/v2/parcels");
        // the generator never sees the API host the document would name behind the BFF
        documents.ShouldAllBe(d => !d.Contains("\"servers\""));
    }

    [Fact]
    public async Task A_generator_failure_is_a_problem_response_and_the_next_request_tries_again()
    {
        await using var app = await StartAsync();
        // the failure would otherwise be kept a minute (SdkGeneratorTests)
        app.Generator().FailureHold = TimeSpan.Zero;
        var runs = 0;
        app.Generator().Generate = async (configuration, _) =>
        {
            if (Interlocked.Increment(ref runs) == 1)
            {
                throw new InvalidOperationException("broken description");
            }

            await WriteAsync(configuration);
        };
        var client = app.SignedIn();

        var failed = await client.GetAsync("/api/v1/developer/sdks/csharp", Ct);

        failed.StatusCode.ShouldBe(HttpStatusCode.InternalServerError);
        failed.Content.Headers.ContentType!.MediaType.ShouldBe("application/problem+json");
        var problem = await failed.Content.ReadFromJsonAsync<ProblemDetails>(Ct);
        problem!.Title.ShouldBe("The SDK could not be generated");
        problem.Detail!.ShouldNotContain("broken description");
        (await client.GetAsync("/api/v1/developer/sdks/csharp", Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
        runs.ShouldBe(2);
    }

    [Fact]
    public async Task A_generation_longer_than_the_limit_is_a_problem_response()
    {
        await using var app = await StartAsync();
        app.Generator().Timeout = TimeSpan.FromMilliseconds(200);
        app.Generator().Generate = (_, _) => Task.Delay(Timeout.Infinite, CancellationToken.None);

        var response = await app.SignedIn().GetAsync("/api/v1/developer/sdks/go", Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
        (await response.Content.ReadFromJsonAsync<ProblemDetails>(Ct))!.Detail.ShouldStartWith("Generating the Go SDK took longer than");
    }

    [Fact]
    public async Task An_sdk_larger_than_the_limit_is_a_problem_response()
    {
        await using var app = await StartAsync();
        app.Generator().MaxBytes = 5;
        app.Generator().Generate = (configuration, _) => WriteAsync(configuration);

        (await app.SignedIn().GetAsync("/api/v1/developer/sdks/csharp", Ct)).StatusCode.ShouldBe(HttpStatusCode.InternalServerError);
    }

    [Fact]
    public async Task The_temporary_folder_is_removed_after_success_and_failure()
    {
        await using var app = await StartAsync();
        var folders = new List<string>();
        app.Generator().Generate = async (configuration, _) =>
        {
            folders.Add(Path.GetDirectoryName(configuration.OutputPath)!);
            await WriteAsync(configuration);
            if (folders.Count == 2)
            {
                throw new InvalidOperationException("fails after writing");
            }
        };
        var client = app.SignedIn();

        (await client.GetAsync("/api/v1/developer/sdks/csharp", Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await client.GetAsync("/api/v1/developer/sdks/python", Ct)).StatusCode.ShouldBe(HttpStatusCode.InternalServerError);

        folders.Count.ShouldBe(2);
        folders.ShouldAllBe(f => !Directory.Exists(f));
    }

    private static void Fake(Microsoft.AspNetCore.Builder.WebApplication app) => app.Generator().Generate = (configuration, _) => WriteAsync(configuration);

    private static async Task WriteAsync(GenerationConfiguration configuration)
    {
        Directory.CreateDirectory(configuration.OutputPath);
        await File.WriteAllTextAsync(Path.Combine(configuration.OutputPath, configuration.ClientClassName + ".cs"), "// client", Ct);
    }
}
