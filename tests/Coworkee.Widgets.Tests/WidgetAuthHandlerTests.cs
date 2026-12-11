using System.Net;
using NSubstitute;

namespace Coworkee.Widgets.Tests;

public sealed class WidgetAuthHandlerTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task<HttpRequestMessage> SendAsync(IWidgetSession session, string? key, HttpStatusCode status = HttpStatusCode.OK, string url = "http://api/x",
        bool bff = false)
    {
        var inner = new StubHandler(_ => new HttpResponseMessage(status));
        using var invoker = new HttpMessageInvoker(new WidgetAuthHandler(session, new WidgetConfig("http://api/", key, "en", "light", bff)) { InnerHandler = inner });
        await invoker.SendAsync(new HttpRequestMessage(HttpMethod.Get, url), Ct);
        return inner.Requests.ShouldHaveSingleItem();
    }

    [Fact]
    public async Task A_token_wins_over_the_key()
    {
        var session = Substitute.For<IWidgetSession>();
        session.AccessToken.Returns("t");

        var request = await SendAsync(session, "pk_1");

        request.Headers.Authorization!.ToString().ShouldBe("Bearer t");
        request.Headers.Contains("X-Api-Key").ShouldBeFalse();
    }

    // the developer portal's "as me" frame: through the app's backend, with the browser's cookie and the backend's CSRF header, never a token or key
    [Fact]
    public async Task Through_the_backend_the_cookie_and_the_csrf_header_go_and_nothing_else()
    {
        var session = Substitute.For<IWidgetSession>();
        session.AccessToken.Returns("t");

        var request = await SendAsync(session, "pk_1", bff: true);

        request.Headers.GetValues("X-CSRF").ShouldBe(["1"]);
        request.Headers.Authorization.ShouldBeNull();
        request.Headers.Contains("X-Api-Key").ShouldBeFalse();
        request.Options.TryGetValue(new HttpRequestOptionsKey<IDictionary<string, object>>("WebAssemblyFetchOptions"), out var fetch).ShouldBeTrue();
        fetch!["credentials"].ShouldBe("include");
        (await SendAsync(session, "pk_1", url: "https://elsewhere.example/x", bff: true)).Headers.Contains("X-CSRF").ShouldBeFalse(); // only to the backend
    }

    [Fact]
    public void The_backend_session_is_the_user_the_loader_asked_for()
    {
        var js = Substitute.For<Microsoft.JSInterop.IJSInProcessRuntime>();
        js.Invoke<System.Text.Json.JsonElement>("cw._bffUser", Arg.Any<object?[]?>()).Returns(System.Text.Json.JsonSerializer.SerializeToElement(new { name = "Ada", id = "7" }));
        var session = new BffWidgetSession(js);
        (session.IsSignedIn, session.UserName, session.UserId, session.AccessToken).ShouldBe((true, "Ada", "7", null));

        js.Invoke<System.Text.Json.JsonElement>("cw._bffUser", Arg.Any<object?[]?>()).Returns(System.Text.Json.JsonSerializer.SerializeToElement<object?>(null));
        var signedOut = new BffWidgetSession(js);
        (signedOut.IsSignedIn, signedOut.UserName, signedOut.UserId).ShouldBe((false, null, null));
    }

    [Fact]
    public async Task A_key_alone_is_sent_as_header()
    {
        var request = await SendAsync(new LoaderWidgetSession(Substitute.For<Microsoft.JSInterop.IJSInProcessRuntime>()), "pk_1");

        request.Headers.GetValues("X-Api-Key").ShouldBe(["pk_1"]);
        request.Headers.Authorization.ShouldBeNull();
    }

    [Fact]
    public async Task Anonymous_sends_neither()
    {
        var request = await SendAsync(new LoaderWidgetSession(Substitute.For<Microsoft.JSInterop.IJSInProcessRuntime>()), null);

        request.Headers.Authorization.ShouldBeNull();
        request.Headers.Contains("X-Api-Key").ShouldBeFalse();
    }

    [Fact]
    public async Task A_401_with_a_key_refuses_the_key()
    {
        var session = new LoaderWidgetSession(Substitute.For<Microsoft.JSInterop.IJSInProcessRuntime>());
        var changed = 0;
        session.Changed += () => changed++;

        await SendAsync(session, "pk_1", HttpStatusCode.Forbidden);
        session.KeyRefused.ShouldBeFalse();
        await SendAsync(session, null, HttpStatusCode.Unauthorized);
        session.KeyRefused.ShouldBeFalse();
        await SendAsync(session, "pk_1", HttpStatusCode.Unauthorized);

        session.KeyRefused.ShouldBeTrue();
        changed.ShouldBe(1);
    }

    // the token and the key belong to the API: a component that fetches an absolute address elsewhere sends neither
    [Fact]
    public async Task Other_hosts_get_neither_token_nor_key()
    {
        var session = Substitute.For<IWidgetSession>();
        session.AccessToken.Returns("t");
        foreach (var url in new[] { "https://cdn.example/x.json", "https://api/x", "http://api:8080/x" })
        {
            var request = await SendAsync(session, "pk_1", url: url);
            request.Headers.Authorization.ShouldBeNull(url);
            request.Headers.Contains("X-Api-Key").ShouldBeFalse(url);
        }

        (await SendAsync(session, "pk_1", url: "HTTP://API/y")).Headers.Authorization!.ToString().ShouldBe("Bearer t");
        var loader = new LoaderWidgetSession(Substitute.For<Microsoft.JSInterop.IJSInProcessRuntime>());
        (await SendAsync(loader, "pk_1", HttpStatusCode.Unauthorized, "https://cdn.example/x")).Headers.Contains("X-Api-Key").ShouldBeFalse();
        loader.KeyRefused.ShouldBeFalse(); // another host's 401 says nothing about the key
    }
}
