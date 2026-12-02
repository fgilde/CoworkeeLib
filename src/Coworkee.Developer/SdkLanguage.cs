using System.Reflection;
using System.Text;
using Coworkee.Contracts.Identity;
using Kiota.Builder;

namespace Coworkee.Developer;

/// <summary>What an SDK download is made of: the generated client (in the zip folder <see cref="Folder"/>) and the files <see cref="Files"/> adds.</summary>
internal sealed record SdkLanguage(string Id, string Name, GenerationLanguage Kiota, Func<SdkNames, string> Folder, Func<SdkNames, string> Namespace, Func<SdkPackage, IEnumerable<(string Path, string Content)>> Files)
{
    // Java and PHP are left out: the Kiota builder line that runs on Microsoft.OpenApi 2 has an open advisory for their generators (GHSA-rm89-rhwj-9j92)
    public static readonly IReadOnlyList<SdkLanguage> All =
    [
        new("typescript", "TypeScript", GenerationLanguage.TypeScript, _ => "src/", n => n.App + ".Sdk", TypeScript),
        new("csharp", "C#", GenerationLanguage.CSharp, _ => "", n => n.App + ".Sdk", CSharp),
        new("python", "Python", GenerationLanguage.Python, n => n.Lower + "_sdk/", n => n.Lower + "_sdk", Python),
        new("go", "Go", GenerationLanguage.Go, _ => "", n => n.Lower + ".local/sdk", Go),
    ];

    // the generated code relies on these packages; the C# version is the runtime the builder runs on (Microsoft.Kiota.Bundle)
    private const string TypeScriptRuntime = "^1.0.0-preview.115";

    private const string PythonRuntime = ">=1.9.9,<2.0.0";

    private static readonly string CSharpRuntime = typeof(Microsoft.Kiota.Bundle.DefaultRequestAdapter).Assembly
        .GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion.Split('+')[0];

    public static SdkLanguage? Find(string id) => All.FirstOrDefault(l => string.Equals(l.Id, id, StringComparison.OrdinalIgnoreCase));

    private static IEnumerable<(string, string)> TypeScript(SdkPackage p)
    {
        var client = Path.GetFileNameWithoutExtension(p.ClientFile);
        string[] runtime = ["kiota-abstractions", "kiota-bundle", "kiota-http-fetchlibrary", "kiota-serialization-form", "kiota-serialization-json", "kiota-serialization-multipart", "kiota-serialization-text"];
        yield return ("package.json", $$"""
            {
              "name": "{{p.Names.Lower}}-sdk",
              "version": "{{p.Version}}.0.0",
              "description": "Client for version {{p.Version}} of the {{p.Names.App}} API, generated with Kiota",
              "type": "module",
              "main": "dist/{{client}}.js",
              "types": "dist/{{client}}.d.ts",
              "files": ["dist"],
              "scripts": { "build": "tsc", "prepare": "tsc" },
              "dependencies": {
            {{string.Join(",\n", runtime.Select(r => $"    \"@microsoft/{r}\": \"{TypeScriptRuntime}\""))}}
              },
              "devDependencies": { "typescript": "^5.6.0" }
            }

            """);
        yield return ("tsconfig.json", """
            {
              "compilerOptions": {
                "target": "ES2022",
                "module": "NodeNext",
                "moduleResolution": "NodeNext",
                "declaration": true,
                "outDir": "dist",
                "rootDir": "src",
                "strict": true,
                "skipLibCheck": true
              },
              "include": ["src"]
            }

            """);
        yield return ("README.md", Readme(p, "TypeScript", $"""
            ## Install

            Build the package in this folder, then add it to your app from there:

            ```bash
            npm install && npm run build
            cd path/to/your-app && npm install path/to/this-folder
            ```
            """, $$"""
            ```ts
            import { ApiKeyAuthenticationProvider, ApiKeyLocation } from '@microsoft/kiota-abstractions';
            import { DefaultRequestAdapter } from '@microsoft/kiota-bundle';
            import { create{{p.Names.Client}} } from '{{p.Names.Lower}}-sdk';

            const auth = new ApiKeyAuthenticationProvider(process.env.{{p.Names.EnvironmentVariable}}!, '{{ApiKeyDefaults.Header}}', ApiKeyLocation.Header);
            const adapter = new DefaultRequestAdapter(auth);
            adapter.baseUrl = '{{p.BaseUrl}}';
            const client = create{{p.Names.Client}}(adapter);
            {{(p.Sample is { } s ? $"const result = await client.{string.Join('.', s.Select(Camel))}.get();" : "// e.g. const result = await client.api.v1.<resource>.get();")}}
            ```
            """));
    }

    private static IEnumerable<(string, string)> CSharp(SdkPackage p)
    {
        yield return ($"{p.Names.App}.Sdk.csproj", $"""
            <Project Sdk="Microsoft.NET.Sdk">
              <!-- client for version {p.Version} of the {p.Names.App} API, generated with Kiota -->
              <PropertyGroup>
                <TargetFramework>net8.0</TargetFramework>
                <Nullable>enable</Nullable>
                <ImplicitUsings>enable</ImplicitUsings>
                <RootNamespace>{p.Names.App}.Sdk</RootNamespace>
                <Version>{p.Version}.0.0</Version>
                <!-- builds the same inside a solution with central package versions or warnings as errors -->
                <ManagePackageVersionsCentrally>false</ManagePackageVersionsCentrally>
                <TreatWarningsAsErrors>false</TreatWarningsAsErrors>
                <NoWarn>$(NoWarn);CS1591;CS0618</NoWarn>
              </PropertyGroup>
              <ItemGroup>
                <PackageReference Include="Microsoft.Kiota.Bundle" Version="{CSharpRuntime}" />
              </ItemGroup>
            </Project>

            """);
        yield return ("README.md", Readme(p, "C#", $"""
            ## Install

            Add the project to your solution and reference it (it targets .NET 8 and references Microsoft.Kiota.Bundle {CSharpRuntime}):

            ```bash
            dotnet sln add {p.Names.App}.Sdk.csproj
            dotnet add YourApp.csproj reference {p.Names.App}.Sdk.csproj
            ```
            """, $$"""
            ```csharp
            using Microsoft.Kiota.Abstractions.Authentication;
            using Microsoft.Kiota.Bundle;
            using {{p.Names.App}}.Sdk;

            var auth = new ApiKeyAuthenticationProvider(Environment.GetEnvironmentVariable("{{p.Names.EnvironmentVariable}}")!, "{{ApiKeyDefaults.Header}}", ApiKeyAuthenticationProvider.KeyLocation.Header);
            var adapter = new DefaultRequestAdapter(auth) { BaseUrl = "{{p.BaseUrl}}" };
            var client = new {{p.Names.Client}}(adapter);
            {{(p.Sample is { } s ? $"var result = await client.{string.Join('.', s.Select(Pascal))}.GetAsync();" : "// e.g. var result = await client.Api.V1.<Resource>.GetAsync();")}}
            ```
            """));
    }

    private static IEnumerable<(string, string)> Python(SdkPackage p)
    {
        var package = p.Language.Namespace(p.Names);
        yield return ("requirements.txt", $"microsoft-kiota-bundle{PythonRuntime}\n");
        yield return ("README.md", Readme(p, "Python", $"""
            ## Install

            Copy the folder `{package}` into your project and install the Kiota runtime:

            ```bash
            pip install -r requirements.txt
            ```
            """, $"""
            ```python
            import asyncio
            import os

            from kiota_abstractions.authentication import ApiKeyAuthenticationProvider, KeyLocation
            from kiota_bundle.default_request_adapter import DefaultRequestAdapter
            from {package}.{Path.GetFileNameWithoutExtension(p.ClientFile)} import {p.Names.Client}


            async def main():
                auth = ApiKeyAuthenticationProvider(KeyLocation.Header, os.environ["{p.Names.EnvironmentVariable}"], "{ApiKeyDefaults.Header}")
                adapter = DefaultRequestAdapter(auth)
                adapter.base_url = "{p.BaseUrl}"
                client = {p.Names.Client}(adapter)
                {(p.Sample is { } s ? $"result = await client.{string.Join('.', s.Select(Snake))}.get()" : "# e.g. result = await client.api.v1.<resource>.get()")}
                print(result)


            asyncio.run(main())
            ```
            """));
    }

    private static IEnumerable<(string, string)> Go(SdkPackage p)
    {
        var module = p.Language.Namespace(p.Names);
        yield return ("go.mod", $"module {module}\n\ngo 1.22\n");
        yield return ("README.md", Readme(p, "Go", $"""
            ## Install

            In your module, point the import at this folder and let Go fetch the Kiota runtime:

            ```bash
            go mod edit -require {module}@v0.0.0 -replace {module}=path/to/this-folder
            go mod tidy
            ```
            """, $$"""
            ```go
            package main

            import (
                "context"
                "fmt"
                "os"

                auth "github.com/microsoft/kiota-abstractions-go/authentication"
                bundle "github.com/microsoft/kiota-bundle-go"
                sdk "{{module}}"
            )

            func main() {
                provider, err := auth.NewApiKeyAuthenticationProvider(os.Getenv("{{p.Names.EnvironmentVariable}}"), "{{ApiKeyDefaults.Header}}", auth.HEADER_KEYLOCATION)
                if err != nil {
                    panic(err)
                }
                adapter, err := bundle.NewDefaultRequestAdapter(provider)
                if err != nil {
                    panic(err)
                }
                adapter.SetBaseUrl("{{p.BaseUrl}}")
                client := sdk.New{{p.Names.Client}}(adapter)
                {{(p.Sample is { } s ? $"result, err := client.{string.Join('.', s.Select(x => Pascal(x) + "()"))}.Get(context.Background(), nil)" : "// e.g. result, err := client.Api().V1().<Resource>().Get(context.Background(), nil)")}}
                fmt.Println(result, err)
            }
            ```
            """));
    }

    private static string Readme(SdkPackage p, string language, string install, string firstCall) => $"""
        # {p.Names.App} SDK for {language}

        A client for version {p.Version} of the {p.Names.App} API at {p.BaseUrl}, generated with [Kiota](https://learn.microsoft.com/openapi/kiota/)
        from its OpenAPI document ({p.BaseUrl}/openapi/v{p.Version}.json). Download it again after the API changed.

        {install}

        ## Authentication

        Calls authenticate with a personal API key: create one in the app under Account, API keys ({p.BaseUrl}/profile/api-keys).
        The key acts as you, limited to the permissions chosen for it. Send it in the `{ApiKeyDefaults.Header}` header (as below) or as
        `Authorization: Bearer {ApiKeyDefaults.Prefix}…`; keep it out of source control, e.g. in the environment variable `{p.Names.EnvironmentVariable}`.

        ## First call

        {firstCall}

        """;

    // Kiota's names of a path segment: words split at characters that are not letters or digits
    private static string[] Words(string segment) => [.. System.Text.RegularExpressions.Regex.Split(segment, "[^A-Za-z0-9]+").Where(w => w.Length > 0)];

    private static string Pascal(string segment) => string.Concat(Words(segment).Select(w => char.ToUpperInvariant(w[0]) + w[1..]));

    private static string Camel(string segment) => Pascal(segment) is { Length: > 0 } pascal ? char.ToLowerInvariant(pascal[0]) + pascal[1..] : "";

    private static string Snake(string segment) => string.Join('_', Words(segment).Select(w => w.ToLowerInvariant()));
}

/// <summary>The names of the generated client, derived from the app (host application name without a trailing <c>.Api</c>, <c>.Host</c> or <c>.Web</c>).</summary>
internal sealed record SdkNames(string App)
{
    private static readonly string[] HostSuffixes = ["Api", "Host", "Web", "Server"];

    public string Client => App + "Client";

    public string Lower => App.ToLowerInvariant();

    public string EnvironmentVariable => App.ToUpperInvariant() + "_API_KEY";

    public static SdkNames From(string applicationName)
    {
        var segments = applicationName.Split('.', StringSplitOptions.RemoveEmptyEntries).ToList();
        if (segments.Count > 1 && HostSuffixes.Contains(segments[^1], StringComparer.OrdinalIgnoreCase))
        {
            segments.RemoveAt(segments.Count - 1);
        }

        var name = new StringBuilder();
        foreach (var segment in segments)
        {
            var letters = new string([.. segment.Where(char.IsLetterOrDigit)]);
            if (letters.Length > 0)
            {
                name.Append(char.ToUpperInvariant(letters[0])).Append(letters[1..]);
            }
        }

        return new SdkNames(name.Length == 0 || char.IsDigit(name[0]) ? "App" + name : name.ToString());
    }
}

/// <summary>One download: the names, the API version, the address its README names and the generated client's entry file.</summary>
internal sealed record SdkPackage(SdkLanguage Language, SdkNames Names, int Version, string BaseUrl, string ClientFile, IReadOnlyList<string>? Sample);
