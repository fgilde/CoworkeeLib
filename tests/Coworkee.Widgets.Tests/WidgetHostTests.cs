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
}
