using Coworkee.AspNetCore.Http;
using Coworkee.Core.Results;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;

namespace Coworkee.AspNetCore.Tests;

/// <summary>A query whose result may be null: the endpoint answers 200 without a body, and the client reads null instead of failing on the empty body.</summary>
public sealed class NullResultRoundTripTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_null_result_reaches_the_client_as_null_and_a_value_as_the_value()
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        await using var app = builder.Build();
        app.MapGet("/status/none", () => Task.FromResult(Result<Status?>.Success(null)).ToHttpResult());
        app.MapGet("/status/some", () => Task.FromResult(Result<Status?>.Success(new Status("Sent"))).ToHttpResult());
        await app.StartAsync(Ct);
        var http = app.GetTestClient();

        var empty = await http.GetAsync("/status/none", Ct);
        (empty.StatusCode, (await empty.Content.ReadAsByteArrayAsync(Ct)).Length).ShouldBe((System.Net.HttpStatusCode.OK, 0));

        var client = new StatusClient(http);
        (await client.GetAsync<Status?>("status/none", Ct)).ShouldBeNull();
        (await client.SendAsync<Status?>(HttpMethod.Get, "status/none", null, Ct)).ShouldBeNull();
        (await client.GetAsync<Status?>("status/some", Ct))!.State.ShouldBe("Sent");
    }

    public sealed record Status(string State);

    private sealed class StatusClient(HttpClient http) : Client.CoworkeeApiClient(http);
}
