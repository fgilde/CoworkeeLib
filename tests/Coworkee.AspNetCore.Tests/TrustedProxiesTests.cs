using System.Net;
using Coworkee.AspNetCore.Http;
using Coworkee.Core.Modularity;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Coworkee.AspNetCore.Tests;

public sealed class TrustedProxiesTests
{
    private static TrustedProxies Build(Dictionary<string, string?> settings)
    {
        var builder = WebApplication.CreateBuilder();
        builder.Configuration.AddInMemoryCollection(settings);
        builder.AddCoworkee<TestModule>();
        return builder.Build().Services.GetRequiredService<TrustedProxies>();
    }

    [Fact]
    public void Without_configuration_the_defaults_apply()
    {
        var proxies = Build([]);

        proxies.IsTrusted(IPAddress.Parse("10.0.0.5")).ShouldBeTrue();
        proxies.IsTrusted(IPAddress.Parse("100.64.1.1")).ShouldBeTrue();
        proxies.IsTrusted(IPAddress.Parse("198.51.100.9")).ShouldBeFalse();
    }

    [Fact]
    public void Configured_proxies_replace_the_defaults()
    {
        var proxies = Build(new() { ["Coworkee:ForwardedHeaders:TrustedProxies:0"] = "10.1.2.3/32" });

        proxies.IsTrusted(IPAddress.Parse("10.1.2.3")).ShouldBeTrue();
        proxies.IsTrusted(IPAddress.Parse("10.0.0.5")).ShouldBeFalse();
        proxies.IsTrusted(IPAddress.Parse("127.0.0.1")).ShouldBeFalse();
    }

    [Fact]
    public void A_bad_entry_stops_the_start()
    {
        var builder = WebApplication.CreateBuilder();
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?> { ["Coworkee:ForwardedHeaders:TrustedProxies:0"] = "10.0.0.0/33" });
        builder.AddCoworkee<TestModule>();
        using var app = builder.Build();

        Should.Throw<OptionsValidationException>(() => app.Services.GetRequiredService<IStartupValidator>().Validate())
            .Message.ShouldContain("TrustedProxies");
    }

    // the check reads entries as the parser does: commas and line breaks part ranges, empty parts are skipped
    [Fact]
    public void An_entry_may_list_ranges_like_the_parser_reads_them()
    {
        var builder = WebApplication.CreateBuilder();
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Coworkee:ForwardedHeaders:TrustedProxies:0"] = "10.1.0.0/16, 192.168.7.0/24",
            ["Coworkee:ForwardedHeaders:TrustedProxies:1"] = "",
        });
        builder.AddCoworkee<TestModule>();
        using var app = builder.Build();

        Should.NotThrow(() => app.Services.GetRequiredService<IStartupValidator>().Validate());
        var proxies = app.Services.GetRequiredService<TrustedProxies>();
        proxies.IsTrusted(IPAddress.Parse("10.1.2.3")).ShouldBeTrue();
        proxies.IsTrusted(IPAddress.Parse("192.168.7.9")).ShouldBeTrue();
        proxies.IsTrusted(IPAddress.Parse("10.0.0.5")).ShouldBeFalse();
    }

    private sealed class TestModule : CoworkeeModule;
}
