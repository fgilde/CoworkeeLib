using System.Net;
using Coworkee.Client.Blazor.Api;

namespace Coworkee.Client.Blazor.Tests;

/// <summary>
/// A query whose result may be null: the API answers 200 without a body (or 204). Every client of ApiClientBase (the library's, the generated ones of
/// the apps) reads null instead of throwing "ExpectedJsonTokens" (the CoShipee shipment page with no dispatch status).
/// </summary>
public sealed class EmptyAnswerTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(HttpStatusCode.OK, "")]
    [InlineData(HttpStatusCode.OK, "  \n")]
    [InlineData(HttpStatusCode.OK, "null")]
    [InlineData(HttpStatusCode.NoContent, null)]
    public async Task An_answer_without_a_body_is_a_null_result(HttpStatusCode status, string? body)
    {
        var api = new StatusApi(new HttpClient(new Answer(status, body)) { BaseAddress = new Uri("http://app/") });

        (await api.GetAsync()).ShouldBeNull();
        (await api.PostAsync()).ShouldBeNull();
        if (body != "null")
        {
            // no body: the default of a value type too (a JSON null stays an error for an int)
            (await api.CountAsync()).ShouldBe(0);
        }
    }

    [Fact]
    public async Task A_body_is_still_read()
    {
        var api = new StatusApi(new HttpClient(new Answer(HttpStatusCode.OK, """{"state":"Sent"}""")) { BaseAddress = new Uri("http://app/") });

        (await api.GetAsync())!.State.ShouldBe("Sent");
    }

    public sealed record Status(string State);

    private sealed class StatusApi(HttpClient http) : ApiClientBase(http)
    {
        public Task<Status?> GetAsync() => GetAsync<Status?>("api/v1/status", Ct);

        public Task<Status?> PostAsync() => SendAsync<Status?>(HttpMethod.Post, "api/v1/status", new { }, Ct);

        public Task<int> CountAsync() => GetAsync<int>("api/v1/count", Ct);
    }

    private sealed class Answer(HttpStatusCode status, string? body) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(status) { Content = body is null ? null : new StringContent(body) });
    }
}
