using System.Text.Json;
using Bunit;
using Coworkee.Widgets.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.JSInterop;
using Microsoft.JSInterop.Infrastructure;
using NSubstitute;

namespace Coworkee.Widgets.Tests;

public sealed class WidgetHostTests
{
    [Fact]
    public void Unknown_culture_falls_back_to_english()
    {
        WidgetCulture.From("xx").Name.ShouldBe("en");
        WidgetCulture.From(null).Name.ShouldBe("en");
        WidgetCulture.From("de-DE").Name.ShouldBe("de-DE");
    }

    [Fact]
    public void The_config_comes_from_the_loader_or_the_start_fails_clearly()
    {
        var js = Substitute.For<IJSInProcessRuntime>();
        js.Invoke<JsonElement>("cw._config", Arg.Any<object?[]?>()).Returns(JsonSerializer.SerializeToElement(new { apiBase = "https://api.example/", key = "pk_1", culture = "de", theme = "dark" }));
        WidgetHostExtensions.ReadConfig(js).ShouldBe(new WidgetConfig("https://api.example/", "pk_1", "de", "dark"));
        js.Invoke<JsonElement>("cw._config", Arg.Any<object?[]?>()).Returns(JsonSerializer.SerializeToElement(new { apiBase = "https://app.example/", culture = "de", theme = "dark", bff = true }));
        WidgetHostExtensions.ReadConfig(js).Bff.ShouldBeTrue(); // the developer portal's "as me" frame

        js.Invoke<JsonElement>("cw._config", Arg.Any<object?[]?>()).Returns(JsonSerializer.SerializeToElement<object?>(null));
        Should.Throw<InvalidOperationException>(() => WidgetHostExtensions.ReadConfig(js)).Message.ShouldContain("cw.js");
    }

    [Theory]
    [InlineData("https://api.example", "https://api.example/")]
    [InlineData("http://localhost:5000/base/", "http://localhost:5000/base/")]
    [InlineData("not a url", null)]
    [InlineData("javascript:alert(1)", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void A_bad_api_address_gives_no_base_instead_of_throwing(string? apiBase, string? expected)
    {
        var services = new ServiceCollection();
        services.AddCoworkeeWidgetComponents(_ => { });
        services.AddSingleton(new WidgetConfig(apiBase!, null, "en", "light"));
        services.AddSingleton(Substitute.For<IWidgetSession>());

        services.BuildServiceProvider().GetRequiredService<IHttpClientFactory>().CreateClient(CoworkeeWidget.HttpClientName).BaseAddress?.ToString().ShouldBe(expected);
    }

    [Fact]
    public async Task The_overlay_boots_without_an_api_address()
    {
        await using var ctx = new WidgetTestContext { Api = new HttpClient() };

        ctx.Render<CwOverlay>();

        await Eventually.AssertAsync(() => ctx.JSInterop.VerifyInvoke("cw._overlayReady"));
    }

    [Fact]
    public async Task The_loader_session_reads_the_token_and_follows_the_loader()
    {
        var js = Substitute.For<IJSInProcessRuntime>();
        js.Invoke<string?>("cw._session", Arg.Any<object?[]?>()).Returns("Ann");
        js.Invoke<string?>("cw._token", Arg.Any<object?[]?>()).Returns("t");
        js.InvokeAsync<bool>("cw._login", Arg.Any<object?[]?>()).Returns(true);
        using var session = new LoaderWidgetSession(js);
        var changed = 0;
        session.Changed += () => changed++;

        (session.IsSignedIn, session.AccessToken, session.UserName).ShouldBe((true, "t", "Ann"));
        (await session.LoginAsync(silent: true)).ShouldBeTrue();
        await js.Received(1).InvokeAsync<bool>("cw._login", Arg.Is<object?[]?>(a => a!.Length == 1 && (bool)a[0]! == true));
        await session.LogoutAsync();
        await js.Received(1).InvokeAsync<IJSVoidResult>("cw._logout", Arg.Any<object?[]?>());

        session.OnSignInChanged("Bob");
        (changed, session.UserName).ShouldBe((1, "Bob"));
        js.Invoke<string?>("cw._token", Arg.Any<object?[]?>()).Returns((string?)null);
        session.OnSignInChanged(null);
        (changed, session.IsSignedIn, session.UserName).ShouldBe((2, false, null));
    }

    // only the widgets app behind the loader uses these (AddCoworkeeWidgets); an app registers its own sign-in, languages and realtime
    // (AddCoworkeeCmsWidgets: AppWidgetSession, AppWidgetLanguages, AppWidgetRealtime), reads no loader config and has no overlay
    private static readonly string[] LoaderOnly = ["LoaderWidgetSession.cs", "LoaderWidgetLanguages.cs", "BffWidgetSession.cs", "WidgetHostExtensions.cs", "CwOverlay.razor"];

    [Fact]
    public void Every_loader_function_the_widgets_call_is_in_the_loader_and_those_of_widgets_inside_an_app_in_cw_bus()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(root.FullName, "Coworkee.slnx"))) root = root.Parent!;
        var src = Path.Combine(root.FullName, "src");
        // "cw.name" as the .NET side invokes it, in the widgets library and the app's host of them
        var calls = new[] { Path.Combine(src, "Coworkee.Widgets"), Path.Combine(src, "Coworkee.Client.Blazor.Cms", "Widgets") }
            .SelectMany(d => Directory.EnumerateFiles(d, "*.*", SearchOption.AllDirectories))
            .Where(f => f.EndsWith(".cs", StringComparison.Ordinal) || f.EndsWith(".razor", StringComparison.Ordinal))
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .SelectMany(f => System.Text.RegularExpressions.Regex.Matches(File.ReadAllText(f), @"""cw\.(\w+)""").Select(m => (File: Path.GetFileName(f), Name: m.Groups[1].Value)))
            .ToList();
        static string[] Members(string file) => System.Text.RegularExpressions.Regex
            .Matches(File.ReadAllText(file), @"^ {4}(\w+)(\(|:)", System.Text.RegularExpressions.RegexOptions.Multiline).Select(m => m.Groups[1].Value).ToArray();

        calls.Select(c => c.Name).ShouldContain("_captcha");
        calls.Select(c => c.Name).Distinct().Except(Members(Path.Combine(src, "Coworkee.Widgets.Server", "Assets", "cw.js"))).ShouldBeEmpty("missing in cw.js");
        calls.Where(c => !LoaderOnly.Contains(c.File)).Select(c => c.Name).Distinct()
            .Except(Members(Path.Combine(src, "Coworkee.Widgets", "wwwroot", "cw-bus.js"))).ShouldBeEmpty("missing in cw-bus.js, the loader of widgets inside an app");
    }
}
