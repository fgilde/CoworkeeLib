using System.Net;
using System.Net.Http.Json;
using System.Text.RegularExpressions;
using Coworkee.AspNetCore.RateLimiting;
using Coworkee.Contracts.Widgets;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace Coworkee.Widgets.Server.Tests;

public sealed class WidgetHostingTests(WidgetsApp fixture)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task<HttpResponseMessage> GetAsync(HttpClient client, string url, string? origin = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        if (origin is not null)
        {
            request.Headers.Add("Origin", origin);
        }

        return await client.SendAsync(request, Ct);
    }

    private async Task<string> FrameAsync(string query)
    {
        var response = await GetAsync(fixture.Anonymous(), "/widgets/frame?" + query);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        response.Content.Headers.ContentType!.MediaType.ShouldBe("text/html");
        return await response.Content.ReadAsStringAsync(Ct);
    }

    [Fact]
    public async Task The_server_starts_without_a_widgets_app()
    {
        File.Exists(Path.Combine(AppContext.BaseDirectory, $"{fixture.App.Environment.ApplicationName}.staticwebassets.endpoints.json")).ShouldBeFalse();

        (await GetAsync(fixture.Anonymous(), "/widgets/cw.js")).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task A_host_without_widgets_of_its_own_starts_with_an_empty_manifest()
    {
        await using var app = await fixture.StartAsync(new Dictionary<string, string?> { ["Test:NoWidgetsHost"] = "true" });

        var manifest = await GetAsync(app.GetTestClient(), "/widgets/manifest.json");
        manifest.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await manifest.Content.ReadFromJsonAsync<WidgetManifestDto>(Ct))!.Widgets.ShouldBeEmpty();
    }

    [Fact]
    public async Task The_files_of_the_widgets_app_allow_any_origin_also_when_asked_without_one()
    {
        // the browser keeps a fingerprinted file for a year and hands its copy to every page of the same site: the frame on the API's origin asks
        // without Origin, the "as me" frame of the web app (a sister domain) then gets that copy, and without the header it refuses it
        var root = Directory.CreateTempSubdirectory("cw-assets-").FullName;
        try
        {
            Directory.CreateDirectory(Path.Combine(root, "widgets", "_framework"));
            await File.WriteAllTextAsync(Path.Combine(root, "widgets", "_framework", "App.abc123.wasm"), "wasm", Ct);
            var manifest = Path.Combine(root, "endpoints.json");
            await File.WriteAllTextAsync(manifest, """
                {"Version":1,"ManifestType":"Publish","Endpoints":[{"Route":"widgets/_framework/App.abc123.wasm","AssetFile":"widgets/_framework/App.abc123.wasm",
                "Selectors":[],"ResponseHeaders":[{"Name":"Cache-Control","Value":"max-age=31536000, immutable"},{"Name":"Content-Length","Value":"4"},
                {"Name":"Content-Type","Value":"application/wasm"},{"Name":"ETag","Value":"\"x\""}],"EndpointProperties":[]}]}
                """, Ct);
            var builder = WebApplication.CreateBuilder(new WebApplicationOptions { WebRootPath = root, EnvironmentName = Environments.Production });
            builder.WebHost.UseTestServer();
            builder.Services.AddCors(cors => cors.AddPolicy(WidgetCors.Assets, policy => policy.AllowAnyOrigin().WithMethods("GET")));
            await using var app = builder.Build();
            app.UseCors();
            WidgetHostingExtensions.MapWidgetsApp(app, manifest);
            await app.StartAsync(Ct);

            // the "as me" frame asks with ?cw-cors=1 (its own cache entry, cw.js): the same file with the same headers
            foreach (var (origin, query) in new[] { ((string?)null, ""), ("https://web.example", ""), ("https://web.example", "?cw-cors=1") })
            {
                var response = await GetAsync(app.GetTestClient(), "/widgets/_framework/App.abc123.wasm" + query, origin);
                response.StatusCode.ShouldBe(HttpStatusCode.OK);
                response.Headers.CacheControl!.MaxAge.ShouldBe(TimeSpan.FromDays(365));
                response.Headers.GetValues("Access-Control-Allow-Origin").ShouldBe(["*"], $"Origin: {origin ?? "none"}{query}");
                (await response.Content.ReadAsStringAsync(Ct)).ShouldBe("wasm");
            }
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task The_loader_and_manifest_are_served_to_any_origin()
    {
        var loader = await GetAsync(fixture.Anonymous(), "/widgets/cw.js", "https://x.example");
        loader.StatusCode.ShouldBe(HttpStatusCode.OK);
        loader.Headers.GetValues("Access-Control-Allow-Origin").ShouldBe(["*"]);
        loader.Content.Headers.ContentType!.MediaType.ShouldBe("text/javascript");
        loader.Headers.CacheControl!.NoCache.ShouldBeTrue();
        var script = await loader.Content.ReadAsStringAsync(Ct);
        script.ShouldContain("cwRegister");
        // the captcha of the in-app widgets (Coworkee.Widgets' cw-captcha.js) in its place, a classic script: no marker, no export left
        script.ShouldContain("const solvePuzzle = ");
        script.ShouldNotContain("/*cw-captcha.js*/");
        System.Text.RegularExpressions.Regex.IsMatch(script, "^export ", System.Text.RegularExpressions.RegexOptions.Multiline).ShouldBeFalse();

        var manifest = await GetAsync(fixture.Anonymous(), "/widgets/manifest.json", "https://x.example");
        manifest.Headers.GetValues("Access-Control-Allow-Origin").ShouldBe(["*"]);
        var widgets = (await manifest.Content.ReadFromJsonAsync<WidgetManifestDto>(Ct))!.Widgets;
        widgets.Single(w => w.Tag == "cw-test").Auth.ShouldContain("Anonymous");
        widgets.Single(w => w.Tag == "cw-private").Auth.ShouldNotContain("Anonymous");
    }

    [Fact]
    public async Task The_frame_writes_false_only_against_a_default_of_true()
    {
        var body = await FrameAsync("tag=cw-test&attrs=" + Uri.EscapeDataString("""{"header":false,"dense":false}"""));
        body.ShouldContain("""<cw-test header="false"></cw-test>""");

        (await FrameAsync("tag=cw-test&attrs=" + Uri.EscapeDataString("""{"header":true,"dense":true}"""))).ShouldContain("<cw-test header dense></cw-test>");
    }

    [Fact]
    public async Task The_frame_renders_only_registered_tags_and_encodes_attributes()
    {
        var body = await FrameAsync("tag=cw-test&attrs=" + Uri.EscapeDataString("""{"title":"<b>","page-size":5}"""));
        body.ShouldContain("""<cw-test title="&lt;b&gt;" page-size="5"></cw-test>""");
        body.ShouldNotContain("hostile.css");

        (await GetAsync(fixture.Anonymous(), "/widgets/frame?tag=cw-nope")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await GetAsync(fixture.Anonymous(), "/widgets/frame")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await FrameAsync("tag=cw-test&hostile=1")).ShouldContain("""<link rel="stylesheet" href="http://localhost/widgets/hostile.css">""");
        (await GetAsync(fixture.Anonymous(), "/widgets/hostile.css")).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task The_frame_refuses_injection()
    {
        var events = await FrameAsync("tag=cw-test&events=" + Uri.EscapeDataString("</script><script>alert(1)</script>,test-picked"));
        events.ShouldNotContain("<script>alert(1)");
        events.ShouldNotContain("alert(1)");
        events.ShouldContain("\"events\":[\"test-picked\"]");

        var attributes = await FrameAsync("tag=cw-test&attrs=" + Uri.EscapeDataString("""{"onload":"x","title":"a"}"""));
        attributes.ShouldContain("""<cw-test title="a"></cw-test>""");
        attributes.ShouldNotContain("onload");

        // a placeholder in a value is not replaced: the config is written once, in the script
        var placeholder = await FrameAsync("tag=cw-test&attrs=" + Uri.EscapeDataString("""{"title":"/*config*/null <!--element--> __nonce__"}"""));
        placeholder.ShouldContain("""<cw-test title="/*config*/null &lt;!--element--&gt; __nonce__"></cw-test>""");
        Regex.Count(placeholder, "\"tag\":\"cw-test\"").ShouldBe(1);

        // "as me" (bff=1, served by the app's backend on the app's origin): the loader comes from the widgets' address, the calls go through the
        // backend with its cookie, never with a key; the page holds no token
        var bff = await FrameAsync("tag=cw-test&bff=1&key=pk_0a1b2c&hostile=1");
        bff.ShouldContain("\"base\":\"http://localhost/widgets/\"");
        bff.ShouldContain("\"bff\":true");
        bff.ShouldContain("\"key\":null");
        bff.ShouldContain("""<link rel="stylesheet" href="http://localhost/widgets/hostile.css">""");
        bff.ShouldNotContain("access_token");
        (await FrameAsync("tag=cw-test&bff=" + Uri.EscapeDataString("1\"><script>"))).ShouldContain("\"bff\":false");
        (await FrameAsync("tag=cw-test")).ShouldContain("\"bff\":false");

        var key = await FrameAsync("tag=cw-test&key=pk_0a1b2c&culture=de-DE&theme=dark");
        key.ShouldContain("\"key\":\"pk_0a1b2c\",\"culture\":\"de-DE\",\"theme\":\"dark\"");

        string[] refused =
        [
            "key=" + Uri.EscapeDataString("\" onfocus=alert(1) x=\""),
            "key=" + Uri.EscapeDataString("pk_x\"><script>alert(2)</script>"),
            "key=" + Uri.EscapeDataString("pk_abc\n"),
            "culture=" + Uri.EscapeDataString("de\" onfocus=alert(1) x=\""),
            "theme=" + Uri.EscapeDataString("dark\" style=animation-name:cw-skeleton onanimationstart=alert(1) x=\""),
            "theme=no-such-theme",
        ];
        foreach (var query in refused)
        {
            var response = await GetAsync(fixture.Anonymous(), "/widgets/frame?tag=cw-test&" + query);
            response.StatusCode.ShouldBe(HttpStatusCode.BadRequest, query);
            var body = await response.Content.ReadAsStringAsync(Ct);
            body.ShouldNotContain("onfocus=");
            body.ShouldNotContain("onanimationstart=");
        }

        var builtIn = (await fixture.Anonymous().GetFromJsonAsync<Coworkee.Contracts.Theming.ThemeDto[]>("/api/v1/themes/built-in", Ct))!;
        (await GetAsync(fixture.Anonymous(), "/widgets/frame?tag=cw-test&theme=" + Uri.EscapeDataString(builtIn[0].Name))).StatusCode.ShouldBe(HttpStatusCode.OK);

        (await GetAsync(fixture.Anonymous(), "/widgets/frame?tag=cw-test&attrs=%7Bbad")).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task The_frame_runs_only_its_own_script()
    {
        var response = await GetAsync(fixture.Anonymous(), "/widgets/frame?tag=cw-test");
        var policy = response.Headers.GetValues("Content-Security-Policy").Single();
        var nonce = Regex.Match(policy, "'nonce-([^']+)'").Groups[1].Value;

        nonce.Length.ShouldBeGreaterThan(16);
        policy.ShouldContain("'strict-dynamic'");
        policy.ShouldContain("object-src 'none'");
        (await response.Content.ReadAsStringAsync(Ct)).ShouldContain($"<script nonce=\"{nonce}\">");
        (await GetAsync(fixture.Anonymous(), "/widgets/frame?tag=cw-test")).Headers.GetValues("Content-Security-Policy").Single().ShouldNotContain(nonce);
    }

    [Fact]
    public async Task Info_names_the_public_base_url()
    {
        var setup = await fixture.SetupAsync();
        var local = (await fixture.Anonymous().GetFromJsonAsync<WidgetsInfoDto>("/api/v1/widgets", Ct))!;
        local.BaseUrl.ShouldBe("http://localhost/widgets");
        local.Sets["TestNotes"].ShouldBe(nameof(TestNote));
        // a set behind a permission is named only to callers who may read it
        local.Sets.ShouldNotContainKey("TestSecrets");
        (await fixture.As(setup.AdminUserId, setup.TenantId).GetFromJsonAsync<WidgetsInfoDto>("/api/v1/widgets", Ct))!.Sets["TestSecrets"].ShouldBe(nameof(TestSecret));
        local.Manifest.Widgets.Select(w => w.Tag).ShouldBe(["cw-test", "cw-private"]);

        await using var app = await fixture.StartAsync(new Dictionary<string, string?> { ["Coworkee:Widgets:PublicUrl"] = "https://api.example/" });
        (await app.GetTestClient().GetFromJsonAsync<WidgetsInfoDto>("/api/v1/widgets", Ct))!.BaseUrl.ShouldBe("https://api.example/widgets");
    }

    // the editors pick the set and its columns: what $select takes from the caller, only on request (the widgets never ask for them)
    [Fact]
    public async Task Info_lists_the_columns_of_the_readable_sets_on_request()
    {
        var setup = await fixture.SetupAsync();
        (await fixture.Anonymous().GetFromJsonAsync<WidgetsInfoDto>("/api/v1/widgets", Ct))!.Columns.ShouldBeNull();

        var anonymous = (await fixture.Anonymous().GetFromJsonAsync<WidgetsInfoDto>("/api/v1/widgets?columns=true", Ct))!.Columns!;
        anonymous.Keys.ShouldBe(["TestNotes"]);
        anonymous["TestNotes"].ShouldContain("Id");
        anonymous["TestNotes"].ShouldContain("Title");
        anonymous["TestNotes"].ShouldNotContain("Internal"); // protected: denied to this caller

        var admin = (await fixture.As(setup.AdminUserId, setup.TenantId).GetFromJsonAsync<WidgetsInfoDto>("/api/v1/widgets?columns=true", Ct))!.Columns!;
        admin.Keys.ShouldContain("TestSecrets");
        admin["Users"].ShouldNotContain("PasswordHash"); // hidden: not in the model
        admin["TestNotes"].ShouldContain("Internal");
        admin["TestSecrets"].ShouldContain("Title");

        // every listed column reads: $select takes them all
        using var reader = fixture.As(setup.AdminUserId, setup.TenantId);
        (await reader.GetAsync("/odata/TestNotes?$select=" + string.Join(',', admin["TestNotes"]) + "&$top=1&$count=true", Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Info_and_boot_answer_signed_in_users_without_permissions()
    {
        var setup = await fixture.SetupAsync();
        var user = fixture.As(await WidgetsApp.UserAsync(fixture.As(setup.AdminUserId, setup.TenantId)), setup.TenantId);

        (await GetAsync(user, "/api/v1/widgets")).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await GetAsync(user, "/api/v1/widgets/boot?culture=en")).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Boot_answers_any_origin_with_theme_and_texts()
    {
        await fixture.SetupAsync();
        var response = await GetAsync(fixture.Anonymous(), "/api/v1/widgets/boot?culture=de", "https://unlisted.example");

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        response.Headers.GetValues("Access-Control-Allow-Origin").ShouldBe(["https://unlisted.example"]);
        var boot = (await response.Content.ReadFromJsonAsync<WidgetBootDto>(Ct))!;
        boot.Theme.ShouldNotBeNull();
        boot.Texts["Save"].ShouldBe("Speichern");

        var builtIn = (await fixture.Anonymous().GetFromJsonAsync<Coworkee.Contracts.Theming.ThemeDto[]>("/api/v1/themes/built-in", Ct))!;
        var other = builtIn.First(t => !t.IsDefault);
        var named = (await fixture.Anonymous().GetFromJsonAsync<WidgetBootDto>($"/api/v1/widgets/boot?theme={Uri.EscapeDataString(other.Name.ToUpperInvariant())}", Ct))!;
        named.Theme!.Name.ShouldBe(other.Name);
    }

    [Fact]
    public async Task Own_origins_feed_the_rate_limits()
    {
        await using var app = await fixture.StartAsync(new Dictionary<string, string?>
        {
            ["Coworkee:Widgets:PublicUrl"] = "https://API.example/",
            ["Coworkee:Widgets:AppOrigins:0"] = "https://app.example",
            ["Coworkee:RateLimiting:OwnOrigins:0"] = "https://configured.example",
        });

        app.Services.GetRequiredService<IOptions<CoworkeeRateLimitOptions>>().Value.OwnOrigins
            .ShouldBe(["https://configured.example", "https://api.example", "https://app.example"], ignoreOrder: true);
    }
}
