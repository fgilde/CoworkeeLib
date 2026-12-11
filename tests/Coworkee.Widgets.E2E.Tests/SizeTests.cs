using System.IO.Compression;
using System.Net;
using Coworkee.Widgets.Sample;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Logging;
using Microsoft.Playwright;

namespace Coworkee.Widgets.E2E.Tests;

/// <summary>
/// What a visitor downloads on a cold load: the trimmed Release publish of the sample (<c>dotnet publish tests/Coworkee.Widgets.Sample -c Release</c>),
/// each file the browser asks for counted with its brotli size, as the API sends it to browsers that accept br.
/// </summary>
[Trait("Category", "Size")]
public sealed class SizeTests(E2EHost fixture)
{
    private const long BudgetKb = 3_000; // the spike: 2,830 KB with ICU EFIGS

    private static readonly string Publish = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "Coworkee.Widgets.Sample", "bin", "Release", "net10.0", "publish"));

    [Fact]
    public async Task Cold_load_stays_within_budget()
    {
        fixture.RequireBrowser();
        var widgets = Path.Combine(Publish, "wwwroot", "widgets");
        if (!Directory.Exists(Path.Combine(widgets, "_framework"))) Assert.Skip("No Release publish of the sample: dotnet publish tests/Coworkee.Widgets.Sample -c Release");
        await using var app = await StartAsync(widgets);
        var (api, page) = (new Uri(app.Urls.First()), new Uri(app.Urls.Last()));
        await using var host = await fixture.OpenAsync();
        var responses = new List<IResponse>();
        host.Page.Response += (_, response) =>
        {
            var path = new Uri(response.Url).AbsolutePath;
            if (new Uri(response.Url).Port == api.Port && (path.StartsWith("/widgets/", StringComparison.Ordinal) || path.StartsWith("/_content/", StringComparison.Ordinal)))
                lock (responses) responses.Add(response);
        };

        await host.Page.GotoAsync($"http://site.test:{page.Port}/host.html?key=0");
        await host.ReadyAsync();
        await host.Page.WaitForLoadStateAsync(LoadState.NetworkIdle);

        var files = new List<(string Path, long Brotli)>();
        foreach (var response in responses.ToList())
            files.Add((new Uri(response.Url).AbsolutePath, Brotli(await response.BodyAsync())));
        var total = files.Sum(f => f.Brotli) / 1024;
        var output = TestContext.Current.TestOutputHelper!;
        output.WriteLine($"Cold load of the sample widgets: {total:N0} KB brotli in {files.Count} files");
        foreach (var (path, size) in files.OrderByDescending(f => f.Brotli).Take(100)) output.WriteLine($"  {size / 1024,6:N0} KB  {path}");
        files.ShouldContain(f => f.Path.EndsWith(".wasm", StringComparison.Ordinal));
        total.ShouldBeLessThanOrEqualTo(BudgetKb);
    }

    // the SDK precompresses the published files with brotli at its highest quality
    private static long Brotli(byte[] body)
    {
        using var compressed = new MemoryStream();
        using (var brotli = new BrotliStream(compressed, CompressionLevel.SmallestSize, leaveOpen: true)) brotli.Write(body);
        return compressed.Length;
    }

    // the published files as the API serves them (widgets under /widgets/, the packages' files under /_content/), the loader and the manifest;
    // the second port serves the customer page
    private static async Task<WebApplication> StartAsync(string widgets)
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseKestrel(kestrel =>
        {
            kestrel.Listen(IPAddress.Loopback, 0);
            kestrel.Listen(IPAddress.Loopback, 0);
        });
        builder.Logging.ClearProviders();
        var app = builder.Build();
        var registry = new WidgetRegistry();
        SampleWidgets.Register(registry);
        var manifest = WidgetManifestBuilder.Build(registry);
        app.Use((context, next) =>
        {
            context.Response.Headers.AccessControlAllowOrigin = "*";
            return next(context);
        });
        // as the API serves it: with the captcha (cw-captcha.js) inlined
        app.MapGet("/widgets/cw.js", () => Results.Content(Server.WidgetAssetEndpoints.Loader.Value, "text/javascript; charset=utf-8"));
        app.MapGet("/widgets/manifest.json", () => Results.Json(manifest));
        app.MapGet("/host.html", (HttpContext context) =>
        {
            var api = $"http://localhost:{app.Urls.Select(u => new Uri(u).Port).First()}/";
            var html = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Pages", "host.html")).Replace("<!--hostile-->", "", StringComparison.Ordinal)
                .Replace("__API__", api, StringComparison.Ordinal);
            return Results.Content(html, "text/html; charset=utf-8");
        });
        app.UseStaticFiles(new StaticFileOptions { FileProvider = new PhysicalFileProvider(widgets), RequestPath = "/widgets", ServeUnknownFileTypes = true });
        app.UseStaticFiles(new StaticFileOptions { FileProvider = new PhysicalFileProvider(Path.Combine(widgets, "_content")), RequestPath = "/_content", ServeUnknownFileTypes = true });
        await app.StartAsync();
        return app;
    }
}
