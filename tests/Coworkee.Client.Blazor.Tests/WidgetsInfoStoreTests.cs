using System.Net;
using System.Text;
using Coworkee.Client.Blazor.Api;
using Coworkee.Client.Blazor.Security;
using Coworkee.Client.Blazor.Theming;
using Coworkee.Contracts.ApiDocs;
using Coworkee.Contracts.Widgets;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace Coworkee.Client.Blazor.Tests;

/// <summary>The widgets info is read once for the menu, the palette, the assistant and the pages, and again after the client settings reloaded.</summary>
public sealed class WidgetsInfoStoreTests : ClientTestBase
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task One_read_serves_every_caller_until_the_client_settings_reload()
    {
        Api.GetWidgetsAsync(Arg.Any<CancellationToken>()).Returns(Info());
        Api.GetClientSettingsAsync(Arg.Any<CancellationToken>()).Returns(new Dictionary<string, string?>());
        var store = Services.GetRequiredService<WidgetsInfoStore>();

        (await store.AvailableAsync()).ShouldBeTrue();
        (await store.GetAsync()).ShouldNotBeNull().BaseUrl.ShouldBe("https://api.example.com/widgets");
        await Api.Received(1).GetWidgetsAsync(Arg.Any<CancellationToken>());

        // a settings change reaches every client as a reload of the client settings
        await Services.GetRequiredService<ThemeService>().LoadAsync();
        await store.GetAsync();
        await Api.Received(2).GetWidgetsAsync(Arg.Any<CancellationToken>());
    }

    // the info names the OData sets the caller may read: a role granted or taken away live (the permission signal) reads it again
    [Fact]
    public async Task The_sets_are_read_again_once_the_permissions_changed()
    {
        Api.GetWidgetsAsync(Arg.Any<CancellationToken>()).Returns(Info(), Info(("Orders", "Order")));
        var store = Services.GetRequiredService<WidgetsInfoStore>();
        (await store.GetAsync()).ShouldNotBeNull().Sets.ShouldBeEmpty();
        (await store.GetAsync()).ShouldNotBeNull().Sets.ShouldBeEmpty();

        Services.GetRequiredService<PermissionStore>().Reset();

        (await store.GetAsync()).ShouldNotBeNull().Sets["Orders"].ShouldBe("Order");
        await Api.Received(2).GetWidgetsAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task A_failed_read_is_tried_again()
    {
        Api.GetWidgetsAsync(Arg.Any<CancellationToken>()).Returns(_ => throw new HttpRequestException("down"), _ => Task.FromResult<WidgetsInfoDto?>(Info()));
        var store = Services.GetRequiredService<WidgetsInfoStore>();

        await Should.ThrowAsync<HttpRequestException>(store.GetAsync);

        (await store.AvailableAsync()).ShouldBeTrue();
    }

    [Fact]
    public async Task A_faulted_read_is_tried_again()
    {
        Api.GetWidgetsAsync(Arg.Any<CancellationToken>()).Returns(Task.FromException<WidgetsInfoDto?>(new HttpRequestException("down")), Task.FromResult<WidgetsInfoDto?>(Info()));
        var store = Services.GetRequiredService<WidgetsInfoStore>();

        await Should.ThrowAsync<HttpRequestException>(store.GetAsync);

        (await store.AvailableAsync()).ShouldBeTrue();
        await Api.Received(2).GetWidgetsAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task The_api_docs_are_read_once_until_the_client_settings_reload_and_a_refusal_is_no_docs()
    {
        Api.GetApiDocsAsync(Arg.Any<CancellationToken>()).Returns(Task.FromException<ApiDocsDto>(new ApiException(403, null, null)),
            Task.FromException<ApiDocsDto>(new HttpRequestException("down")), Task.FromResult(new ApiDocsDto("/scalar")));
        Api.GetClientSettingsAsync(Arg.Any<CancellationToken>()).Returns(new Dictionary<string, string?>());
        var store = Services.GetRequiredService<ApiDocsStore>();

        // not for this visitor: a stable answer, kept
        (await store.GetAsync()).ShouldBeNull();
        (await store.GetAsync()).ShouldBeNull();
        await Api.Received(1).GetApiDocsAsync(Arg.Any<CancellationToken>());

        // after a settings reload read again; the API down is asked again next time
        await Services.GetRequiredService<ThemeService>().LoadAsync();
        await Should.ThrowAsync<HttpRequestException>(store.GetAsync);
        (await store.GetAsync()).ShouldNotBeNull().Url.ShouldBe("/scalar");
        await Api.Received(3).GetApiDocsAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task A_refusal_is_asked_again_once_the_permissions_changed()
    {
        Api.GetApiDocsAsync(Arg.Any<CancellationToken>()).Returns(Task.FromException<ApiDocsDto>(new ApiException(403, null, null)), Task.FromResult(new ApiDocsDto("/scalar")));
        var store = Services.GetRequiredService<ApiDocsStore>();
        (await store.GetAsync()).ShouldBeNull();
        (await store.GetAsync()).ShouldBeNull();

        // a role granted live: the permissions reload, and the menu, rebuilt on the same signal, asks again
        Services.GetRequiredService<PermissionStore>().Reset();

        (await store.GetAsync()).ShouldNotBeNull().Url.ShouldBe("/scalar");
        await Api.Received(2).GetApiDocsAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task A_refused_widgets_info_is_no_answer_to_keep()
    {
        Api.GetWidgetsAsync(Arg.Any<CancellationToken>()).Returns(Task.FromException<WidgetsInfoDto?>(new ApiException(403, null, null)), Task.FromResult<WidgetsInfoDto?>(Info()));
        var store = Services.GetRequiredService<WidgetsInfoStore>();

        await Should.ThrowAsync<ApiException>(store.GetAsync);

        (await store.AvailableAsync()).ShouldBeTrue();
    }

    [Fact]
    public async Task Without_the_widgets_module_the_api_answers_no_widgets()
    {
        var api = new CoworkeeApi(new HttpClient(new Status(HttpStatusCode.NotFound)) { BaseAddress = new Uri("http://test/") });

        (await api.GetWidgetsAsync(Ct)).ShouldBeNull();
    }

    [Fact]
    public async Task Other_failures_of_the_widgets_info_are_no_answer()
    {
        var api = new CoworkeeApi(new HttpClient(new Status(HttpStatusCode.InternalServerError)) { BaseAddress = new Uri("http://test/") });

        (await Should.ThrowAsync<ApiException>(() => api.GetWidgetsAsync(Ct))).Status.ShouldBe(500);
    }

    private static WidgetsInfoDto Info(params (string Set, string Type)[] sets) =>
        new("https://api.example.com/widgets", new WidgetManifestDto([], [], "cw-overlay", []), sets.ToDictionary(s => s.Set, s => s.Type));

    private sealed class Status(HttpStatusCode status) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent("""{"status":0}""", Encoding.UTF8, "application/problem+json") });
    }
}
