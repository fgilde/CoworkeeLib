using System.Net;
using System.Text;
using Coworkee.Client.Blazor.Cms.Api;

namespace Coworkee.Client.Blazor.Cms.Tests;

public sealed class CmsApiTests
{
    private readonly List<string> _requested = [];

    private CmsApi Api(HttpStatusCode status = HttpStatusCode.OK, string body = """{"id":"6f1b7c1e-3a59-4c43-9d55-0d7c3f0c2a11","slug":"imprint","title":"Imprint","html":"<p>x</p>","withLayout":true,"version":1}""") =>
        new(new HttpClient(new Handler(request =>
        {
            _requested.Add(request.RequestUri!.PathAndQuery);
            return new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        })) { BaseAddress = new Uri("https://app.test/") });

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_slug_in_any_case_asks_for_the_lower_case_page()
    {
        var page = await Api().GetPageAsync("Help/Getting-Started", Ct);

        page!.Title.ShouldBe("Imprint");
        _requested.ShouldBe(["/api/v1/cms/pages/by-slug/help/getting-started"]);
    }

    [Theory]
    [InlineData("../admin")]
    [InlineData("imprint?x=1")]
    [InlineData("a//b")]
    [InlineData("-imprint")]
    [InlineData("imprint/")]
    [InlineData("")]
    public async Task A_slug_no_page_can_have_never_reaches_the_api(string slug)
    {
        (await Api().GetPageAsync(slug, Ct)).ShouldBeNull();

        _requested.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_slug_longer_than_a_page_can_have_never_reaches_the_api()
    {
        (await Api().GetPageAsync(new string('a', 201), Ct)).ShouldBeNull();

        _requested.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_missing_page_is_null_and_other_failures_are_errors()
    {
        (await Api(HttpStatusCode.NotFound, "{}").GetPageAsync("gone", Ct)).ShouldBeNull();

        (await Should.ThrowAsync<Blazor.Api.ApiException>(() => Api(HttpStatusCode.InternalServerError, "{}").GetPageAsync("imprint", Ct))).Status.ShouldBe(500);
    }

    private sealed class Handler(Func<HttpRequestMessage, HttpResponseMessage> answer) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => Task.FromResult(answer(request));
    }
}
