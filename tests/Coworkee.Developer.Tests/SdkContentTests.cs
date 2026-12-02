using System.Diagnostics;
using System.IO.Compression;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using static Coworkee.Developer.Tests.SdkApp;

namespace Coworkee.Developer.Tests;

/// <summary>The zips Kiota really generates for the test API (version 1: things, version 2: parcels).</summary>
public sealed partial class SdkContentTests
{
    private const string BaseUrl = "https://shop.example.com/app";

    [Fact]
    public async Task The_csharp_zip_is_a_project_with_readme_that_builds_with_its_first_call()
    {
        await using var app = await StartAsync();

        var download = await DownloadAsync(app, "csharp");
        var files = await download.ZipAsync();

        files.Keys.ShouldContain("Shop.Sdk.csproj");
        files.Keys.ShouldContain("ShopClient.cs");
        files.Keys.ShouldContain("Models/ThingDto.cs");
        files.Keys.ShouldContain("Api/V1/Things/ThingsRequestBuilder.cs");
        files["Shop.Sdk.csproj"].ShouldContain("<PackageReference Include=\"Microsoft.Kiota.Bundle\" Version=\"1.22.2\" />");
        var readme = files["README.md"];
        ShouldExplainAuthentication(readme);
        var firstCall = Block(readme, "csharp");
        firstCall.ShouldContain($"BaseUrl = \"{BaseUrl}\"");
        firstCall.ShouldContain("await client.Api.V1.Things.GetAsync();");

        // dotnet build of the extracted project, with a console app around the README's first call
        var root = Directory.CreateTempSubdirectory("coworkee-sdk-test-");
        try
        {
            var sdk = Path.Combine(root.FullName, "sdk");
            await using (var zip = new ZipArchive(new MemoryStream(await download.Content.ReadAsByteArrayAsync(Ct))))
            {
                await zip.ExtractToDirectoryAsync(sdk, Ct);
            }

            var check = Directory.CreateDirectory(Path.Combine(root.FullName, "check")).FullName;
            await File.WriteAllTextAsync(Path.Combine(check, "Check.csproj"), """
                <Project Sdk="Microsoft.NET.Sdk">
                  <PropertyGroup>
                    <OutputType>Exe</OutputType>
                    <TargetFramework>net10.0</TargetFramework>
                    <Nullable>enable</Nullable>
                    <ImplicitUsings>enable</ImplicitUsings>
                    <TreatWarningsAsErrors>true</TreatWarningsAsErrors>
                  </PropertyGroup>
                  <ItemGroup>
                    <ProjectReference Include="../sdk/Shop.Sdk.csproj" />
                  </ItemGroup>
                </Project>
                """, Ct);
            await File.WriteAllTextAsync(Path.Combine(check, "Program.cs"), firstCall, Ct);

            await DotnetAsync(check, "build", "-nologo", "-v", "q");
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task The_typescript_zip_is_a_package_whose_imports_resolve()
    {
        await using var app = await StartAsync();

        var files = await (await DownloadAsync(app, "typescript")).ZipAsync();

        files.Keys.ShouldContain("src/shopClient.ts");
        files.Keys.ShouldContain("src/models/index.ts");
        files.Keys.ShouldContain("src/api/v1/things/index.ts");
        files.Keys.ShouldContain("tsconfig.json");
        var package = JsonDocument.Parse(files["package.json"]).RootElement;
        package.GetProperty("name").GetString().ShouldBe("shop-sdk");
        package.GetProperty("main").GetString().ShouldBe("dist/shopClient.js");
        var dependencies = package.GetProperty("dependencies").EnumerateObject().Select(d => d.Name).ToList();
        JsonDocument.Parse(files["tsconfig.json"]).RootElement.GetProperty("compilerOptions").GetProperty("rootDir").GetString().ShouldBe("src");
        foreach (var (path, source) in files.Where(f => f.Key.EndsWith(".ts", StringComparison.Ordinal)))
        {
            foreach (var import in Imports().Matches(source).Select(m => m.Groups[1].Value))
            {
                if (import.StartsWith('.'))
                {
                    var target = Path.GetFullPath(Path.Combine("/" + Path.GetDirectoryName(path), import)).Replace('\\', '/');
                    files.Keys.ShouldContain(Regex.Replace(target, "^[A-Za-z]:", "").TrimStart('/').Replace(".js", ".ts"), $"{path} imports {import}");
                }
                else
                {
                    dependencies.ShouldContain(import, $"{path} imports {import}");
                }
            }
        }

        files["src/shopClient.ts"].ShouldContain("export function createShopClient(");
        var readme = files["README.md"];
        ShouldExplainAuthentication(readme);
        var firstCall = Block(readme, "ts");
        firstCall.ShouldContain("import { createShopClient } from 'shop-sdk';");
        firstCall.ShouldContain($"adapter.baseUrl = '{BaseUrl}';");
        firstCall.ShouldContain("await client.api.v1.things.get();");
        foreach (var import in Imports().Matches(firstCall).Select(m => m.Groups[1].Value).Where(i => i != "shop-sdk"))
        {
            dependencies.ShouldContain(import);
        }
    }

    [Fact]
    public async Task The_python_zip_holds_the_package_requirements_and_readme()
    {
        await using var app = await StartAsync();

        var files = await (await DownloadAsync(app, "python")).ZipAsync();

        files.Keys.ShouldContain("shop_sdk/shop_client.py");
        files.Keys.ShouldContain("shop_sdk/models/thing_dto.py");
        files["shop_sdk/shop_client.py"].ShouldContain("class ShopClient(BaseRequestBuilder):");
        files["requirements.txt"].ShouldStartWith("microsoft-kiota-bundle>=");
        var firstCall = Block(files["README.md"], "python");
        ShouldExplainAuthentication(files["README.md"]);
        firstCall.ShouldContain("from shop_sdk.shop_client import ShopClient");
        firstCall.ShouldContain($"adapter.base_url = \"{BaseUrl}\"");
        firstCall.ShouldContain("result = await client.api.v1.things.get()");
    }

    [Fact]
    public async Task The_go_zip_is_a_module_named_as_its_imports()
    {
        await using var app = await StartAsync();

        var files = await (await DownloadAsync(app, "go")).ZipAsync();

        files["go.mod"].ShouldStartWith("module shop.local/sdk\n");
        files["shop_client.go"].ShouldContain("package sdk");
        files["shop_client.go"].ShouldContain("\"shop.local/sdk/api\"");
        files.Keys.ShouldContain("models/thing_dto.go");
        var firstCall = Block(files["README.md"], "go");
        ShouldExplainAuthentication(files["README.md"]);
        firstCall.ShouldContain("sdk \"shop.local/sdk\"");
        firstCall.ShouldContain("client := sdk.NewShopClient(adapter)");
        firstCall.ShouldContain($"adapter.SetBaseUrl(\"{BaseUrl}\")");
        firstCall.ShouldContain("client.Api().V1().Things().Get(context.Background(), nil)");
    }

    [Fact]
    public async Task Version_2_generates_the_version_2_client()
    {
        await using var app = await StartAsync();

        var files = await (await DownloadAsync(app, "csharp", "?version=2")).ZipAsync();

        files.Keys.ShouldContain("Api/V2/Parcels/ParcelsRequestBuilder.cs");
        files.Keys.ShouldNotContain("Api/V1/Things/ThingsRequestBuilder.cs");
        files["README.md"].ShouldContain("version 2 of the Shop API");
        files["README.md"].ShouldContain($"{BaseUrl}/openapi/v2.json");
    }

    [Fact]
    public async Task The_configured_public_address_of_the_app_goes_into_the_readme()
    {
        await using var app = await StartAsync(settings: new() { ["Coworkee:Notifications:PublicAppUrl"] = "https://shop.example.org/" });

        var readme = (await (await DownloadAsync(app, "csharp")).ZipAsync())["README.md"];

        readme.ShouldContain("https://shop.example.org/profile/api-keys");
        readme.ShouldNotContain("shop.example.com");
    }

    [Theory]
    [InlineData("python", "python")]
    [InlineData("csharp", "csharp")]
    public async Task The_portal_shows_the_install_and_first_call_of_the_readme(string language, string fence)
    {
        await using var app = await StartAsync();

        var readme = (await (await DownloadAsync(app, language)).ZipAsync())["README.md"];
        var client = app.SignedIn();
        client.DefaultRequestHeaders.Add("X-Forwarded-Proto", "https");
        client.DefaultRequestHeaders.Add("X-Forwarded-Host", "shop.example.com");
        client.DefaultRequestHeaders.Add("X-Forwarded-Prefix", "/app");
        var listed = (await client.GetFromJsonAsync<Contracts.ApiDocs.DeveloperSdksDto>("/api/v1/developer/sdks", Ct))!.Languages.Single(l => l.Id == language);

        // the listed client file is Kiota's name for it, the one the README of the generated zip imports
        (listed.FirstCall!.ReplaceLineEndings("\n") + "\n").ShouldBe(Block(readme, fence));
        (listed.Install!.ReplaceLineEndings("\n") + "\n").ShouldBe(Block(readme, "bash"));
    }

    private static async Task<HttpResponseMessage> DownloadAsync(Microsoft.AspNetCore.Builder.WebApplication app, string language, string query = "")
    {
        var client = app.SignedIn();
        // as the BFF forwards it
        client.DefaultRequestHeaders.Add("X-Forwarded-Proto", "https");
        client.DefaultRequestHeaders.Add("X-Forwarded-Host", "shop.example.com");
        client.DefaultRequestHeaders.Add("X-Forwarded-Prefix", "/app");
        var response = await client.GetAsync($"/api/v1/developer/sdks/{language}{query}", Ct);
        response.EnsureSuccessStatusCode();
        await response.Content.LoadIntoBufferAsync(Ct);
        return response;
    }

    private static void ShouldExplainAuthentication(string readme)
    {
        readme.ShouldContain($"{BaseUrl}/profile/api-keys");
        readme.ShouldContain("`X-Api-Key`");
        readme.ShouldContain("Authorization: Bearer cwk_");
        readme.ShouldContain("SHOP_API_KEY");
    }

    private static string Block(string readme, string language) =>
        Regex.Match(readme, $"```{language}\n(.*?)```", RegexOptions.Singleline) is { Success: true } match ? match.Groups[1].Value : throw new ShouldAssertException($"no {language} block in {readme}");

    private static async Task DotnetAsync(string directory, params string[] args)
    {
        var start = new ProcessStartInfo("dotnet") { WorkingDirectory = directory, RedirectStandardOutput = true, RedirectStandardError = true };
        start.Environment["DOTNET_CLI_UI_LANGUAGE"] = "en";
        args.ToList().ForEach(start.ArgumentList.Add);
        using var process = Process.Start(start)!;
        var output = process.StandardOutput.ReadToEndAsync(Ct);
        var error = process.StandardError.ReadToEndAsync(Ct);
        await process.WaitForExitAsync(Ct);
        process.ExitCode.ShouldBe(0, await output + await error);
    }

    [GeneratedRegex("""from '([^']+)'""")]
    private static partial Regex Imports();
}
