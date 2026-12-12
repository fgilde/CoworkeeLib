using System.Diagnostics;
using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;

namespace Coworkee.Ide.Tests;

public sealed partial class HostTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private const string Token = "test-token-0123456789abcdefghijklmnop";

    private static IdeOptions Options(string root, int? parent = null) => new(root, parent, new IdeTheme(true), "en");

    private static async Task<(WebApplication App, HttpClient Client)> StartAsync(TempApp app)
    {
        var host = IdeHost.Build(Options(app.Path), new FakeBackend(app.Path), new IdeChannel(TextWriter.Null, new IdeTheme(true)), Token);
        await host.StartAsync(Ct);
        var client = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false, CookieContainer = new CookieContainer() }) { BaseAddress = new Uri(host.Urls.First()) };
        return (host, client);
    }

    [Fact]
    public async Task Without_the_token_every_request_is_forbidden()
    {
        using var app = new TempApp();
        var (host, client) = await StartAsync(app);
        await using (host)
        using (client)
        {
            (await client.GetAsync("/", Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
            (await client.GetAsync("/_blazor/negotiate?negotiateVersion=1", Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        }
    }

    [Fact]
    public async Task The_token_in_the_query_sets_the_cookie_and_redirects_to_the_page()
    {
        using var app = new TempApp();
        var (host, client) = await StartAsync(app);
        await using (host)
        using (client)
        {
            var redirect = await client.GetAsync($"/?token={Token}", Ct);
            redirect.StatusCode.ShouldBe(HttpStatusCode.Redirect);
            redirect.Headers.Location!.OriginalString.ShouldBe("/");
            var cookie = string.Join(";", redirect.Headers.GetValues("Set-Cookie"));
            cookie.ShouldContain($"coworkee-ide-{new Uri(host.Urls.First()).Port}=");
            cookie.ShouldContain("httponly", Case.Insensitive);

            var page = await client.GetAsync("/", Ct);
            page.StatusCode.ShouldBe(HttpStatusCode.OK);
            (await page.Content.ReadAsStringAsync(Ct)).ShouldContain("Shop");
        }
    }

    [Fact]
    public async Task The_redirect_keeps_the_page_and_its_query_without_the_token()
    {
        using var app = new TempApp();
        var (host, client) = await StartAsync(app);
        await using (host)
        using (client)
        {
            var redirect = await client.GetAsync($"/entities/new?module=Sales&token={Token}", Ct);
            redirect.StatusCode.ShouldBe(HttpStatusCode.Redirect);
            redirect.Headers.Location!.OriginalString.ShouldBe("/entities/new?module=Sales");
        }
    }

    [Fact]
    public async Task Two_hosts_in_one_browser_keep_their_own_cookie()
    {
        using var app = new TempApp();
        var (first, firstClient) = await StartAsync(app);
        var second = IdeHost.Build(Options(app.Path), new FakeBackend(app.Path), new IdeChannel(TextWriter.Null, new IdeTheme(true)), "other-token-0123456789abcdefghijklmn");
        await second.StartAsync(Ct);
        await using (first)
        await using (second)
        using (firstClient)
        {
            // one cookie store for both, as in Rider's browser: cookies ignore the port
            var jar = new CookieContainer();
            using var browser = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false, CookieContainer = jar });
            await browser.GetAsync($"{first.Urls.First()}/?token={Token}", Ct);
            await browser.GetAsync($"{second.Urls.First()}/?token=other-token-0123456789abcdefghijklmn", Ct);

            (await browser.GetAsync($"{first.Urls.First()}/", Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
            (await browser.GetAsync($"{second.Urls.First()}/", Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
        }
    }

    [Fact]
    public async Task Stopping_the_host_ends_the_app_before_the_host_is_disposed()
    {
        using var app = new TempApp();
        var ended = new TaskCompletionSource();
        ProcessLauncher launcher = async (_, _, _, cancellationToken) =>
        {
            await Task.Delay(Timeout.Infinite, cancellationToken).ContinueWith(_ => ended.TrySetResult(), TaskScheduler.Default);
            return -1;
        };
        var host = IdeHost.Build(Options(app.Path), new FakeBackend(app.Path), new IdeChannel(TextWriter.Null, new IdeTheme(true)), Token, launcher);
        await host.StartAsync(Ct);
        _ = host.Services.GetRequiredService<AppRunner>().StartAsync();

        await host.StopAsync(Ct);

        // a shell kills a slow host before its container is disposed: the app has to end at the stop already
        await ended.Task.WaitAsync(TimeSpan.FromSeconds(5), Ct);
        await host.DisposeAsync();
    }

    [Theory]
    [InlineData("2026-12-12T10:00:00.0000000Z", "2026-12-12T10:00:00.0040000Z", true)]
    [InlineData("2026-12-12T10:00:00.9000000Z", "2026-12-12T10:00:00.0000000Z", true)]
    [InlineData("2026-12-12T10:00:05.0000000Z", "2026-12-12T10:00:00.0000000Z", false)]
    [InlineData(null, "2026-12-12T10:00:00.0000000Z", false)]
    public void Start_times_a_few_milliseconds_apart_are_the_same_process(string? actual, string recorded, bool same) =>
        IdeLock.SameStart(actual, recorded).ShouldBe(same);

    [Fact]
    public void The_lock_folder_is_per_user()
    {
        IdeLock.Folder.ShouldStartWith(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData));
    }

    [Fact]
    public async Task A_wrong_token_is_forbidden()
    {
        using var app = new TempApp();
        var (host, client) = await StartAsync(app);
        await using (host)
        using (client)
        {
            (await client.GetAsync("/?token=wrong", Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        }
    }

    [Fact]
    public async Task Run_writes_the_url_line_first_and_ends_when_stdin_closes()
    {
        using var app = new TempApp();
        var protocol = new StringWriter();

        (await IdeHost.RunAsync(Options(app.Path), new FakeBackend(app.Path), new StringReader(""), protocol, Ct)).ShouldBe(0);

        protocol.ToString().Split('\n')[0].TrimEnd('\r').ShouldMatch(UrlLine().ToString());
    }

    [Fact]
    public void A_second_host_keeps_a_first_one_whose_ide_still_runs()
    {
        using var app = new TempApp();
        using var self = Process.GetCurrentProcess();
        var first = LockFile(app, self.Id);
        IdeLock.Write(first, IdeLock.Entry.Of(self, self.Id));

        using (IdeLock.Acquire(app.Path, 4242))
        {
            File.Exists(first).ShouldBeTrue();
            File.Exists(LockFile(app, 4242)).ShouldBeTrue();
        }

        File.Exists(LockFile(app, 4242)).ShouldBeFalse();
        File.Delete(first);
    }

    [Fact]
    public async Task A_second_host_ends_an_orphan()
    {
        using var app = new TempApp();
        var deadParent = await DeadPidAsync();
        using var orphan = Process.Start(Sleeper())!;
        try
        {
            var file = LockFile(app, deadParent);
            IdeLock.Write(file, IdeLock.Entry.Of(orphan, deadParent));

            using (IdeLock.Acquire(app.Path, null))
            {
                orphan.WaitForExit(5000).ShouldBeTrue();
                File.Exists(file).ShouldBeFalse();
            }
        }
        finally
        {
            if (!orphan.HasExited)
            {
                orphan.Kill(true);
            }
        }
    }

    [Fact]
    public async Task A_lock_with_a_reused_pid_is_left_alone()
    {
        using var app = new TempApp();
        using var self = Process.GetCurrentProcess();
        // a dead parent: on Linux a small pid like 7 is a running kernel thread, and a running parent keeps its lock
        var deadParent = await DeadPidAsync();
        var file = LockFile(app, deadParent);
        IdeLock.Write(file, new IdeLock.Entry(self.Id, DateTime.UtcNow.AddDays(-1).ToString("O"), deadParent));

        using (IdeLock.Acquire(app.Path, null))
        {
            self.HasExited.ShouldBeFalse();
            File.Exists(file).ShouldBeFalse();
        }
    }

    private static string LockFile(TempApp app, int parent) => Path.Combine(IdeLock.Folder, $"{IdeLock.Hash(app.Path)}-{parent}.lock");

    private static ProcessStartInfo Sleeper() => OperatingSystem.IsWindows()
        ? new ProcessStartInfo("ping", "-n 30 127.0.0.1") { RedirectStandardOutput = true }
        : new ProcessStartInfo("sleep", "30");

    /// <summary>The pid of a process that has ended.</summary>
    private static async Task<int> DeadPidAsync()
    {
        using var process = Process.Start(OperatingSystem.IsWindows() ? new ProcessStartInfo("cmd", "/c exit") : new ProcessStartInfo("true"))!;
        await process.WaitForExitAsync(Ct);
        return process.Id;
    }

    [GeneratedRegex("""^\{"url":"http://127\.0\.0\.1:\d+/\?token=[A-Za-z0-9_-]{32,}"\}$""")]
    private static partial Regex UrlLine();
}
