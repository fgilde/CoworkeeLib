using Coworkee.Contracts.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using NSubstitute;
using StackExchange.Redis;

namespace Coworkee.Realtime.Tests;

/// <summary>The cache card of the System status page: the Redis tools of the app host it links to.</summary>
public sealed class CacheStatusTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_cache_card_lists_the_Redis_tools_the_app_has()
    {
        var redis = Substitute.For<IConnectionMultiplexer>();
        redis.IsConnected.Returns(false);
        var services = new ServiceCollection().AddSingleton(redis).BuildServiceProvider();
        var tools = new CoworkeeServicesOptions
        {
            ["webdatastudio"] = new() { Url = "https://data.example.com" },
            ["redisinsight-signin"] = new() { Url = "https://insight.example.com" },
        };

        var section = await new CacheStatus(services, Options.Create(tools)).GetAsync(Ct);

        section.Entries.ShouldHaveSingleItem().Value.ShouldBe("Disconnected");
        section.Links.ShouldNotBeNull().Select(l => (l.Title, l.Url)).ShouldBe([("WebDataStudio", "https://data.example.com"), ("RedisInsight", "https://insight.example.com")]);
    }

    [Fact]
    public async Task Without_Redis_the_cache_card_links_no_tool()
    {
        var tools = new CoworkeeServicesOptions { ["webdatastudio"] = new() { Url = "https://data.example.com" } };

        var section = await new CacheStatus(new ServiceCollection().BuildServiceProvider(), Options.Create(tools)).GetAsync(Ct);

        section.Links.ShouldBeNull();
    }
}
