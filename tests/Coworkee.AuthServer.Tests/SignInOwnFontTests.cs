using System.Net;
using Coworkee.Contracts.Configuration;
using Coworkee.Contracts.Theming;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;

namespace Coworkee.AuthServer.Tests;

/// <summary>Fetching an own font file: one fetch per address at a time, its own time limit, and every failure kept for a minute.</summary>
public sealed class SignInOwnFontTests
{
    private const string Url = "https://files.test/brand.woff2";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static readonly byte[] Woff2 = [.. "wOF2"u8, 0, 1, 0, 0];

    public static TheoryData<string> Failures => ["io-mid-body", "exception", "hangs"];

    [Theory]
    [MemberData(nameof(Failures))]
    public async Task A_failure_answers_not_found_and_is_not_fetched_again_within_the_minute(string failure)
    {
        var site = new FontSite(failure);
        var font = Font(site);

        (await font.ServeAsync(SignInOwnFont.FileName(Url), new DefaultHttpContext())).ShouldBeOfType<NotFound>();
        (await font.ServeAsync(SignInOwnFont.FileName(Url), new DefaultHttpContext())).ShouldBeOfType<NotFound>();

        site.Fetches.ShouldBe(1);
    }

    [Fact]
    public async Task Concurrent_first_requests_share_one_fetch()
    {
        var site = new FontSite("slow");
        var font = Font(site);

        var answers = await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => font.ServeAsync(SignInOwnFont.FileName(Url), new DefaultHttpContext())));

        answers.ShouldAllBe(a => a is FileContentHttpResult);
        site.Fetches.ShouldBe(1);
    }

    [Fact]
    public async Task A_request_that_goes_away_leaves_the_fetch_to_the_others()
    {
        var site = new FontSite("slow");
        var font = Font(site);
        using var aborted = new CancellationTokenSource();
        var leaving = new DefaultHttpContext { RequestAborted = aborted.Token };

        var first = font.ServeAsync(SignInOwnFont.FileName(Url), leaving);
        var second = font.ServeAsync(SignInOwnFont.FileName(Url), new DefaultHttpContext());
        await aborted.CancelAsync();

        await Should.ThrowAsync<OperationCanceledException>(first);
        (await second).ShouldBeOfType<FileContentHttpResult>();
        site.Fetches.ShouldBe(1);
    }

    private static SignInOwnFont Font(FontSite site)
    {
        var monitor = Substitute.For<IOptionsMonitor<AuthServerOptions>>();
        monitor.CurrentValue.Returns(new AuthServerOptions { Design = new SignInDesign { FontUrl = Url } });
        var http = Substitute.For<IHttpClientFactory>();
        http.CreateClient(SignInOwnFont.HttpClientName).Returns(_ => new HttpClient(site, disposeHandler: false));
        return new SignInOwnFont(http, new MemoryCache(new MemoryCacheOptions()), new AuthServerOptionsInForce(monitor, NullLogger<AuthServerOptionsInForce>.Instance),
            NullLogger<SignInOwnFont>.Instance) { FetchTimeout = TimeSpan.FromMilliseconds(300) };
    }

    private sealed class FontSite(string mode) : HttpMessageHandler
    {
        private int _fetches;

        public int Fetches => _fetches;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref _fetches);
            switch (mode)
            {
                case "exception":
                    throw new InvalidOperationException("a resilience handler gave up");
                case "hangs":
                    await Task.Delay(Timeout.Infinite, cancellationToken);
                    break;
                case "slow":
                    await Task.Delay(100, CancellationToken.None);
                    break;
            }

            return new HttpResponseMessage(HttpStatusCode.OK) { Content = mode == "io-mid-body" ? new StreamContent(new BrokenStream()) : new ByteArrayContent(Woff2) };
        }
    }

    // a body that breaks after its first bytes
    private sealed class BrokenStream : MemoryStream
    {
        private bool _read;

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            if (_read)
            {
                throw new IOException("the connection was reset");
            }

            _read = true;
            "wOF2"u8.CopyTo(buffer.Span);
            return ValueTask.FromResult(4);
        }
    }
}
