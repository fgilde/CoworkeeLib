using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using Coworkee.Application.Authorization;
using Coworkee.AspNetCore;
using Coworkee.AspNetCore.Authentication;
using Coworkee.Contracts.Identity;
using Coworkee.Contracts.Widgets;
using Coworkee.Core.Modularity;
using Coworkee.Core.Security;
using Coworkee.Domain;
using Coworkee.Infrastructure.Persistence;
using Coworkee.OData;
using Coworkee.Realtime;
using Coworkee.Testing;
using Coworkee.Widgets.Sample;
using Coworkee.Widgets.Server;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;
using Microsoft.Playwright;

[assembly: AssemblyFixture(typeof(Coworkee.Widgets.E2E.Tests.E2EHost))]
[assembly: CollectionBehavior(CollectionBehavior.CollectionPerAssembly)]

namespace Coworkee.Widgets.E2E.Tests;

/// <summary>
/// One Kestrel app on two ports. Port A (<see cref="Api"/>, <c>localhost</c>) is the app's API with the widgets module and the sample widgets, on a
/// database with a tenant, the set <c>Notes</c> and a publishable key for <see cref="SiteOrigin"/>. Port B serves the customer pages of <c>Pages/</c>
/// under names the browser maps to the loopback address: <c>site.test</c> (the key's origin), <c>unlisted.test</c> (in no list) and <c>portal.localhost</c> (the
/// app's own web app, <see cref="Portal"/>; a localhost name, as the browser sends Fetch Metadata only to secure origins). The auth server
/// is <see cref="Authority"/>, which only exists in the tests' routes; the API accepts the tokens <see cref="Token"/> signs.
/// </summary>
public sealed class E2EHost : DatabaseFixture
{
    public const string Authority = "http://auth.test";

    private const string Audience = "e2e";

    private static readonly SymmetricSecurityKey SigningKey = new(RandomNumberGenerator.GetBytes(32));

    private string? _noBrowser;
    private string? _noDatabase;
    private bool _database;
    private WebApplication? _app;
    private IPlaywright? _playwright;
    private int _portB;
    private Task<E2EAuth>? _auth;

    public IBrowser Browser { get; private set; } = null!;

    /// <summary>The API with a trailing slash: <c>http://localhost:A/</c>.</summary>
    public string Api { get; private set; } = "";

    /// <summary>The publishable key of <see cref="SiteOrigin"/> with the view permission of the notes.</summary>
    public string Key { get; private set; } = "";

    public Guid TenantId { get; private set; }

    public Guid AdminId { get; private set; }

    public const string AdminName = "Ada Admin";

    public IServiceProvider Services => _app!.Services;

    public string SiteOrigin => $"http://site.test:{_portB}";

    public string Site(string page) => $"{SiteOrigin}/{page}";

    public string Unlisted(string page) => $"http://unlisted.test:{_portB}/{page}";

    /// <summary>A page of the app's own web app (an entry of <c>Coworkee:Widgets:AppOrigins</c>), like the developer portal that frames the preview.</summary>
    public string Portal(string page) => $"http://portal.localhost:{_portB}/{page}";

    protected override string[] SchemasToExclude => ["hangfire"];

    public override async ValueTask InitializeAsync()
    {
        // CI installs the browser; offline without one every test skips
        if (Microsoft.Playwright.Program.Main(["install", "chromium"]) != 0)
        {
            _noBrowser = "Playwright browser not installed";
            return;
        }

        _playwright = await Playwright.CreateAsync();
        Browser = await _playwright.Chromium.LaunchAsync(new() { Args = ["--host-resolver-rules=MAP *.test 127.0.0.1"] });
        try
        {
            await base.InitializeAsync();
            _database = true;
        }
        catch (Exception exception)
        {
            _noDatabase = "No database container (Docker): " + exception.Message;
            return;
        }

        await StartAsync();
        await SeedAsync();
    }

    /// <summary>The auth server, started with the first call (the other tests do without it).</summary>
    public Task<E2EAuth> AuthAsync()
    {
        RequireApp();
        lock (this) return _auth ??= E2EAuth.StartAsync(ConnectionString, Provider);
    }

    public override async ValueTask DisposeAsync()
    {
        // a start still running is awaited and then disposed; a failed start disposed its app itself
        if (_auth is not null)
        {
            try
            {
                await (await _auth).DisposeAsync();
            }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
            }
        }

        if (_app is not null) await _app.DisposeAsync();
        if (_playwright is not null)
        {
            await Browser.DisposeAsync();
            _playwright.Dispose();
        }

        if (_database) await base.DisposeAsync();
    }

    /// <summary>Skips the test without a browser.</summary>
    public void RequireBrowser()
    {
        if (_noBrowser is not null) Assert.Skip(_noBrowser);
    }

    /// <summary>Skips the test without a browser or a database.</summary>
    public void RequireApp()
    {
        RequireBrowser();
        if (_noDatabase is not null) Assert.Skip(_noDatabase);
    }

    /// <summary>A fresh browser context without service workers (so routes see every request; <paramref name="serviceWorkers"/>: with them) and its first page, with the page's errors.</summary>
    public async Task<HostPage> OpenAsync(string? url = null, bool serviceWorkers = false)
    {
        var context = await Browser.NewContextAsync(new()
        {
            ServiceWorkers = serviceWorkers ? ServiceWorkerPolicy.Allow : ServiceWorkerPolicy.Block,
            ViewportSize = new() { Width = 1400, Height = 1000 },
        });
        var page = await context.NewPageAsync();
        var host = new HostPage(context, page);
        if (url is not null) await page.GotoAsync(url);
        return host;
    }

    /// <summary>A token of the auth server for <paramref name="userId"/> of the tenant, also as ID token (it carries the name).</summary>
    public string Token(Guid userId, string name) => new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
    {
        Issuer = Authority,
        Audience = Audience,
        Expires = DateTime.UtcNow.AddHours(1),
        Claims = new Dictionary<string, object> { ["sub"] = userId.ToString(), ["tenant"] = TenantId.ToString(), ["name"] = name },
        SigningCredentials = new SigningCredentials(SigningKey, SecurityAlgorithms.HmacSha256),
    });

    /// <summary>The API as the administrator.</summary>
    public HttpClient Admin()
    {
        var client = new HttpClient { BaseAddress = new Uri(Api) };
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", Token(AdminId, AdminName));
        return client;
    }

    /// <summary>
    /// A new user of the tenant without roles: no consent for any site yet. He may read the notes: the table of host.html reads them as him once
    /// he signed in, and without the permission that read answers 403, a console error that lands before or after a test's last check.
    /// </summary>
    public async Task<(Guid Id, string Name)> UserAsync()
    {
        using var admin = Admin();
        var response = await admin.PostAsJsonAsync("api/v1/identity/users", new CreateUserRequest($"{Guid.NewGuid():N}@acme.test", "Passw0rd!x", "Some", "One"));
        response.EnsureSuccessStatusCode();
        var id = (await response.Content.ReadFromJsonAsync<UserDto>())!.Id;
        (await admin.PutAsJsonAsync($"api/v1/identity/permissions/grants/{PermissionProviderType.User}/{id}", new NameListRequest([E2EPermissions.NotesView])))
            .EnsureSuccessStatusCode();
        return (id, "Some One");
    }

    /// <summary>Adds a note of the tenant, as a change in the app would (realtime included).</summary>
    public async Task<Guid> AddNoteAsync(string title)
    {
        await using var scope = Services.CreateAsyncScope();
        using (CurrentUserScope.BeginSystem(TenantId))
        {
            var db = scope.ServiceProvider.GetRequiredService<E2EDbContext>();
            var note = new E2ENote { TenantId = TenantId, Title = title };
            db.Add(note);
            await db.SaveChangesAsync();
            return note.Id;
        }
    }

    /// <summary>Removes a note a test added, quietly (no realtime), so the other tests see the seeded notes.</summary>
    public async Task RemoveNoteAsync(Guid id)
    {
        await using var scope = Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<E2EDbContext>().Set<E2ENote>().IgnoreQueryFilters().Where(n => n.Id == id).ExecuteDeleteAsync();
    }

    private async Task StartAsync()
    {
        // port B is known before the start: the portal's origin is one of the app's own
        var probe = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        _portB = ((IPEndPoint)probe.LocalEndpoint).Port;
        probe.Stop();
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = Environments.Development });
        builder.WebHost.UseKestrel(kestrel =>
        {
            kestrel.Listen(IPAddress.Loopback, 0);
            kestrel.Listen(IPAddress.Loopback, _portB);
        });
        builder.Logging.SetMinimumLevel(LogLevel.Warning).AddFilter("Hangfire", LogLevel.None);
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Coworkee:SetupToken"] = "token",
            ["ConnectionStrings:test"] = ConnectionString,
            ["Coworkee:Database:Provider"] = Provider,
            ["Coworkee:Jobs:ConnectionStringName"] = "test",
            ["Coworkee:Jobs:RunServer"] = "false",
            ["Coworkee:ApiAuth:Authority"] = Authority,
            ["Coworkee:Widgets:AppOrigins:0"] = Portal(""),
        });
        builder.AddCoworkee<E2EModule>();
        builder.Services.AddCoworkeeApiAuthentication(builder.Configuration, Audience);
        // the auth server's keys without its metadata: the tokens of Token
        builder.Services.Configure<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme,
            jwt => jwt.Configuration = new OpenIdConnectConfiguration { Issuer = Authority, SigningKeys = { SigningKey } });
        var app = builder.Build();
        await using (var scope = app.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<E2EDbContext>().Database.EnsureCreatedAsync();
        }

        // port B: the customer's pages, nothing of the app
        app.Use((context, next) => context.Connection.LocalPort == _portB ? HostPageAsync(context) : next(context));
        ServePublish(app);
        app.UseCoworkee();
        await app.StartAsync();
        (Api, _app) = ($"http://localhost:{app.Urls.Select(u => new Uri(u).Port).First(p => p != _portB)}/", app);
    }

    /// <summary>
    /// CW_E2E_WIDGETS names the <c>wwwroot/widgets</c> folder of a Release publish of the sample: the tests then run against the trimmed app with
    /// its lazy assemblies (<c>dotnet publish tests/Coworkee.Widgets.Sample -c Release</c>) instead of the Debug build's static web assets.
    /// </summary>
    private static void ServePublish(WebApplication app)
    {
        if (Environment.GetEnvironmentVariable("CW_E2E_WIDGETS") is not { Length: > 0 } widgets) return;
        if (!Directory.Exists(Path.Combine(widgets, "_framework"))) throw new DirectoryNotFoundException("CW_E2E_WIDGETS has no _framework: " + widgets);
        foreach (var (folder, path) in new[] { (widgets, "/widgets"), (Path.Combine(widgets, "_content"), "/_content") })
        {
            var files = new PhysicalFileProvider(folder);
            // routing ran first and matched the Debug build's static asset endpoint, which the static files middleware leaves alone: drop it for
            // the files the publish has (cw.js, the manifest and the login page stay the API's)
            app.Use((context, next) =>
            {
                if (context.Request.Path.StartsWithSegments(path, out var rest) && files.GetFileInfo(rest.Value ?? "").Exists) context.SetEndpoint(null);
                return next(context);
            });
            app.UseStaticFiles(new StaticFileOptions
            {
                FileProvider = files,
                RequestPath = path,
                ServeUnknownFileTypes = true,
                // as the API answers them (WidgetHostingExtensions.AnyOrigin): with the header also to a request without Origin
                OnPrepareResponse = file => file.Context.Response.Headers.AccessControlAllowOrigin = "*",
            });
        }
    }

    // host.html (?workers=none: with a policy against workers), shop.html (a styled page with an anonymous form, ?workers=none too), and hostile.html: host.html with the rules of Pages/hostile.html; the key and the API's address filled in. portal.html with the web
    // app's policy, which lets it frame the API (?bare=1: without that entry), and the portal's widget-preview.js; portal-session.html the same as the
    // signed-in administrator through the stand-in of the app's backend (BackendAsync)
    private async Task HostPageAsync(HttpContext context)
    {
        var name = context.Request.Path.Value?.TrimStart('/');
        string Read(string file) => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Pages", file));
        var api = new Uri(Api).GetLeftPart(UriPartial.Authority);
        if (name == "widget-preview.js")
        {
            context.Response.ContentType = "text/javascript";
            await context.Response.WriteAsync(Read(name));
            return;
        }

        // the app's service worker (Coworkee.Bff's) and the offline page it keeps on install
        if (name == "service-worker.js")
        {
            await Coworkee.Bff.Pwa.PwaServiceWorker.Serve(context).ExecuteAsync(context);
            return;
        }

        if (name == "bff/pwa/offline")
        {
            context.Response.ContentType = "text/html; charset=utf-8";
            await context.Response.WriteAsync("<!DOCTYPE html><title>Offline</title>");
            return;
        }

        // /_content and /test: the files of the app's packages (cw-bus.js, cw-captcha.js) and the API's test endpoint, for app.html
        if (context.Request.Path.StartsWithSegments("/bff") || context.Request.Path.StartsWithSegments("/api") || context.Request.Path.StartsWithSegments("/odata")
            || context.Request.Path.StartsWithSegments("/_content") || context.Request.Path.StartsWithSegments("/test"))
        {
            await BackendAsync(context);
            return;
        }

        if (name is "portal.html" or "portal-bff.html")
        {
            context.Response.ContentType = "text/html; charset=utf-8";
            context.Response.Headers.ContentSecurityPolicy =
                $"default-src 'self'; script-src 'self' 'unsafe-inline'; style-src 'self' 'unsafe-inline'; frame-src 'self' data: blob:{(context.Request.Query["bare"] == "1" ? "" : " " + api)}";
            await context.Response.WriteAsync(Read(name).Replace("__API_ORIGIN__", api, StringComparison.Ordinal).Replace("__API__", Api, StringComparison.Ordinal));
            return;
        }

        // the app's own page with widgets it renders itself: no loader, cw-bus.js as CmsHtml imports it, the API through the app's backend
        if (name == "app.html")
        {
            context.Response.ContentType = "text/html; charset=utf-8";
            await context.Response.WriteAsync(Read(name));
            return;
        }

        if (name == "shop.html")
        {
            context.Response.ContentType = "text/html; charset=utf-8";
            if (context.Request.Query["workers"] == "none") context.Response.Headers.ContentSecurityPolicy = "worker-src 'none'";
            await context.Response.WriteAsync(Read(name).Replace("__API__", Api, StringComparison.Ordinal));
            return;
        }

        if (name is not ("host.html" or "hostile.html"))
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }

        var page = Read("host.html").Replace("<!--hostile-->", name == "hostile.html" ? Read("hostile.html") : "", StringComparison.Ordinal)
            .Replace("__API__", Api, StringComparison.Ordinal).Replace("__KEY__", Key, StringComparison.Ordinal);
        context.Response.ContentType = "text/html; charset=utf-8";
        context.Response.Headers.CacheControl = "no-store";
        // ?workers=none: a site whose policy forbids workers (cw.js solves the proof of work on the page then)
        if (context.Request.Query["workers"] == "none") context.Response.Headers.ContentSecurityPolicy = "worker-src 'none'";
        await context.Response.WriteAsync(page);
    }

    /// <summary>What reached the stand-in backend from the "as me" frame: path, X-CSRF, Authorization and Cookie headers.</summary>
    public System.Collections.Concurrent.ConcurrentQueue<(string Path, string? Csrf, string? Authorization, string? Cookie)> BackendRequests { get; } = new();

    /// <summary>The cookie of the stand-in backend's session: with it the administrator is signed in.</summary>
    public const string SessionCookie = "e2e-session";

    // a stand-in of the app's backend (Coworkee.Bff) on the portal's origin: the frame page from the API with bff=1, /bff/user, and the API and OData
    // with the administrator's token while the session cookie is there, as its forwarders do; never a token to the browser
    private async Task BackendAsync(HttpContext context)
    {
        var request = context.Request;
        var signedIn = request.Cookies[SessionCookie] == "1";
        if (request.Path == "/bff/user")
        {
            await context.Response.WriteAsJsonAsync(signedIn ? new BffUserDto(true, AdminName, null, AdminId, TenantId, []) : BffUserDto.Anonymous);
            return;
        }

        var frame = request.Path == "/bff/widgets/frame";
        // as the backend: the frame page only inside a frame of this origin (the browser's Fetch Metadata)
        if (frame && !(request.Headers["Sec-Fetch-Dest"] == "iframe" && request.Headers["Sec-Fetch-Site"] == "same-origin"))
        {
            context.Response.StatusCode = StatusCodes.Status400BadRequest;
            return;
        }

        if (!frame)
        {
            BackendRequests.Enqueue((request.Path + request.QueryString, request.Headers["X-CSRF"].FirstOrDefault(), request.Headers.Authorization.FirstOrDefault(),
                request.Headers.Cookie.FirstOrDefault()));
        }

        using var http = new HttpClient();
        var target = frame ? $"{Api}widgets/frame{request.QueryString}&bff=1" : Api.TrimEnd('/') + request.Path + request.QueryString;
        using var forwarded = new HttpRequestMessage(new HttpMethod(request.Method), target);
        if (!frame && signedIn) forwarded.Headers.Authorization = new AuthenticationHeaderValue("Bearer", Token(AdminId, AdminName));
        // the widget captcha's token, as the backend forwards every header of a call
        if (request.Headers[WidgetCaptchaDto.Header] is { Count: > 0 } captcha) forwarded.Headers.Add(WidgetCaptchaDto.Header, captcha.ToString());
        if (request.ContentLength > 0 || request.Headers.ContainsKey("Transfer-Encoding"))
        {
            forwarded.Content = new StreamContent(request.Body);
            if (request.ContentType is { } type) forwarded.Content.Headers.ContentType = MediaTypeHeaderValue.Parse(type);
        }

        using var response = await http.SendAsync(forwarded);
        context.Response.StatusCode = (int)response.StatusCode;
        if (response.Content.Headers.ContentType is { } contentType) context.Response.ContentType = contentType.ToString();
        if (response.Headers.TryGetValues("Content-Security-Policy", out var policy)) context.Response.Headers.ContentSecurityPolicy = policy.First();
        await response.Content.CopyToAsync(context.Response.Body);
    }

    private async Task SeedAsync()
    {
        using var http = new HttpClient { BaseAddress = new Uri(Api) };
        var setup = await http.PostAsJsonAsync("api/v1/setup/complete", new CompleteSetupRequest("token", "Acme", "admin@acme.test", "Admin#12345", "Ada", "Admin"));
        setup.EnsureSuccessStatusCode();
        (TenantId, AdminId) = (await setup.Content.ReadFromJsonAsync<SetupResultDto>()) is { } result ? (result.TenantId, result.AdminUserId) : default;

        using var admin = Admin();
        var created = await admin.PostAsJsonAsync("api/v1/identity/api-keys",
            new CreateApiKeyRequest("Site", null, DateTimeOffset.UtcNow.AddDays(30), [E2EPermissions.NotesView], ApiKeyKind.Publishable, [SiteOrigin]));
        created.EnsureSuccessStatusCode();
        Key = (await created.Content.ReadFromJsonAsync<CreatedApiKeyDto>())!.Secret;

        foreach (var title in (string[])["Alpha", "Bravo", "Charlie", "Delta"]) await AddNoteAsync(title);
    }
}

/// <summary>A page in its own browser context, with the console errors and uncaught exceptions of the page.</summary>
public sealed class HostPage : IAsyncDisposable
{
    public HostPage(IBrowserContext context, IPage page)
    {
        (Context, Page) = (context, page);
        page.Console += (_, message) =>
        {
            if (message.Type == "error") Errors.Add($"{message.Text} ({message.Location})");
        };
        page.PageError += (_, error) => Errors.Add(error);
        page.RequestFailed += (_, request) => FailedRequests.Add($"{request.Method} {request.Url}: {request.Failure}");
    }

    public List<string> FailedRequests { get; } = [];

    public IBrowserContext Context { get; }

    public IPage Page { get; }

    public List<string> Errors { get; } = [];

    /// <summary>
    /// Waits until Blazor runs and the widgets of the page rendered (the sample lists show items). A boot that fails ends the wait at once with its
    /// error (<c>cw.ready</c> rejects); that, a timeout or a missing render name the page's errors, its failed requests and the files it loaded.
    /// </summary>
    public async Task ReadyAsync()
    {
        try
        {
            // cw.js sets cw.ready when it runs; it settles after the boot: started (cw.timings.started is set), or the boot's own error. Waiting for
            // timings.started alone sat out the whole timeout after a failed boot and kept the reason to itself
            await Page.WaitForFunctionAsync("() => !!window.cw?.ready", null, new() { Timeout = 60_000 });
            await Page.EvaluateAsync("() => cw.ready").WaitAsync(TimeSpan.FromSeconds(60));
            await Page.Locator("#list-g .cw-sample-list__item").First.WaitForAsync(new() { Timeout = 30_000 });
        }
        catch (Exception exception) when (exception is TimeoutException or PlaywrightException)
        {
            throw new InvalidOperationException($"The widgets did not start: {exception.Message} {await DiagnosticsAsync()}", exception);
        }
    }

    private async Task<string> DiagnosticsAsync()
    {
        string page;
        try
        {
            page = await Page.EvaluateAsync<string>("""
                () => JSON.stringify({ cw: !!window.cw, timings: window.cw?.timings, blazor: typeof Blazor, now: Math.round(performance.now()),
                  files: performance.getEntriesByType('resource').map(r => `${Math.round(r.startTime)}+${Math.round(r.duration)} ${r.name.split('?')[0].split('/').pop()}`) })
                """).WaitAsync(TimeSpan.FromSeconds(5));
        }
        catch (Exception exception) when (exception is TimeoutException or PlaywrightException)
        {
            page = "unreadable: " + exception.Message;
        }

        return $"Errors: [{string.Join(" | ", Errors)}] Failed requests: [{string.Join(" | ", FailedRequests)}] Page: {page}";
    }

    public ValueTask DisposeAsync() => new(Context.CloseAsync());
}

public static class E2EPermissions
{
    public const string NotesView = "E2E.Notes.View";
}

[Realtime(E2EPermissions.NotesView)]
public sealed class E2ENote : AggregateRoot, IMultiTenant
{
    public Guid TenantId { get; set; }

    public required string Title { get; set; }
}

public sealed class E2EDbContext(DbContextOptions<E2EDbContext> options, ICurrentUser currentUser, IEnumerable<IModelContributor> contributors)
    : CoworkeeDbContext(options, currentUser, contributors);

[DependsOn(typeof(CoworkeeWidgetsServerModule), typeof(CoworkeeODataModule), typeof(CoworkeeRealtimeModule))]
public sealed class E2EModule : CoworkeeModule, IWebModule
{
    // an anonymous form of a web component that asks for the widget captcha when one is chosen
    public void ConfigureApplication(WebApplication app) => app.MapPost("/test/captcha", () => "sent").AllowWidgetAnonymous(captcha: true);

    public override void ConfigureServices(ModuleServiceContext context)
    {
        context.Services.AddCoworkeeDbContext<E2EDbContext>((provider, options) => options.UseCoworkeeDatabase(provider.GetRequiredService<IConfiguration>(), "test"));
        context.Services.AddSingleton<IModelContributor, E2ENoteModel>();
        context.Services.AddSingleton<IPermissionDefinitionContributor, E2EPermissionDefinitions>();
        context.Services.AddODataEntity<E2ENote>("Notes", E2EPermissions.NotesView);
        context.Services.AddCoworkeeWidgetsHost(SampleWidgets.Register);
    }
}

internal sealed class E2ENoteModel : IModelContributor
{
    public void Apply(ModelBuilder modelBuilder) => modelBuilder.Entity<E2ENote>().ToTable("Notes");
}

internal sealed class E2EPermissionDefinitions : IPermissionDefinitionContributor
{
    public void Define(PermissionDefinitionContext context) => context.Group("E2E", "End to end").Add(E2EPermissions.NotesView, "View notes");
}
