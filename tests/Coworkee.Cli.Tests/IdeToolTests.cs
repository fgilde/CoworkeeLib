using System.Diagnostics;
using System.Net;
using System.Text.Json;

namespace Coworkee.Cli.Tests;

/// <summary>The tool as users get it (packed, installed, started inside the app) serves the page and its static files: else the IDE pane is blank or unstyled.</summary>
public sealed class IdeToolTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Packed_tool_serves_the_page_and_its_assets()
    {
        using var temp = new TempFolder();
        using var app = GenerationTests.MinimalApp();
        var project = Path.Combine(Dotnet.RepositoryRoot(), "src", "Coworkee.Cli", "Coworkee.Cli.csproj");
        await Dotnet.RunAsync(temp.Path, "pack", project, "-c", "Release", "-o", Path.Combine(temp.Path, "pkg"), "-p:Version=9.9.9-ide", "--artifacts-path", Path.Combine(temp.Path, "artifacts"));
        await Dotnet.RunAsync(temp.Path, "tool", "install", "coworkee.cli", "--tool-path", Path.Combine(temp.Path, "tools"), "--add-source", Path.Combine(temp.Path, "pkg"), "--version", "9.9.9-ide");

        var start = new ProcessStartInfo(Path.Combine(temp.Path, "tools", OperatingSystem.IsWindows() ? "coworkee.exe" : "coworkee"))
        {
            WorkingDirectory = app.Path, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
        };
        foreach (var arg in new[] { "ide", "--solution", app.Path })
        {
            start.ArgumentList.Add(arg);
        }

        using var host = Process.Start(start)!;
        var errors = host.StandardError.ReadToEndAsync(Ct);
        try
        {
            var line = await host.StandardOutput.ReadLineAsync(Ct).AsTask().WaitAsync(TimeSpan.FromSeconds(60), Ct);
            if (line is null)
            {
                host.Kill(true);
                Assert.Fail("no url line: " + await errors);
            }

            var url = new Uri(JsonDocument.Parse(line).RootElement.GetProperty("url").GetString()!);

            using var client = new HttpClient(new HttpClientHandler { CookieContainer = new CookieContainer() }) { BaseAddress = new Uri(url.GetLeftPart(UriPartial.Authority)) };
            (await client.GetAsync(url.PathAndQuery, Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
            foreach (var asset in new[] { "/_framework/blazor.web.js", "/_content/MudBlazor/MudBlazor.min.css", "/_content/MudBlazor/MudBlazor.min.js" })
            {
                (await client.GetAsync(asset, Ct)).StatusCode.ShouldBe(HttpStatusCode.OK, asset);
            }

            host.StandardInput.Close();
            (await Task.Run(() => host.WaitForExit(10_000), Ct)).ShouldBeTrue("the host ends when stdin closes");
        }
        finally
        {
            if (!host.HasExited)
            {
                host.Kill(true);
            }
        }
    }
}
