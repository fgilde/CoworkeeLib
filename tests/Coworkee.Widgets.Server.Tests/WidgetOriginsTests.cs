using System.Net;
using Coworkee.Contracts.Widgets;

namespace Coworkee.Widgets.Server.Tests;

public sealed class WidgetOriginsTests
{
    private static WidgetOriginSet Set(string? origins = null, bool onlyListed = false, string? ipRanges = null, string[]? keyOrigins = null, WidgetServerOptions? options = null) =>
        WidgetOrigins.Build(origins, onlyListed, ipRanges, keyOrigins ?? [], options ?? new WidgetServerOptions());

    [Fact]
    public void Normalize_lowercases_drops_default_ports_paths_and_refuses_null()
    {
        WidgetOrigin.Normalize("HTTPS://Shop.Example.com:443/x").ShouldBe("https://shop.example.com");
        WidgetOrigin.Normalize("http://a.example:8080").ShouldBe("http://a.example:8080");
        WidgetOrigin.Normalize("null").ShouldBeNull();
        WidgetOrigin.Normalize("*").ShouldBeNull();
        WidgetOrigin.Normalize("ftp://a").ShouldBeNull();
        WidgetOrigin.Normalize("").ShouldBeNull();
    }

    [Fact]
    public void The_public_root_is_the_public_url_else_the_request_else_relative()
    {
        GetWidgetsInfoHandler.PublicRoot(new WidgetServerOptions { PublicUrl = "https://api.example/" }, null).ShouldBe("https://api.example");
        var request = new Microsoft.AspNetCore.Http.DefaultHttpContext().Request;
        request.Scheme = "https";
        request.Host = new Microsoft.AspNetCore.Http.HostString("api.test:8443");
        GetWidgetsInfoHandler.PublicRoot(new WidgetServerOptions(), request).ShouldBe("https://api.test:8443");
        // no request (an MCP tool, a job): the address stays relative to the API instead of "://"
        GetWidgetsInfoHandler.PublicRoot(new WidgetServerOptions(), null).ShouldBe("");
    }

    [Fact]
    public void Own_origins_pass_even_when_only_listed()
    {
        var set = Set(onlyListed: true, options: new WidgetServerOptions { PublicUrl = "https://api.example", AppOrigins = ["https://app.example"] });

        foreach (var origin in new[] { "https://api.example", "https://app.example" })
        {
            set.MayUseAnonymous(origin).ShouldBeTrue(origin);
            set.MayLogin(origin).ShouldBeTrue(origin);
        }

        set.MayUseAnonymous("https://other.example").ShouldBeFalse();
        set.MayLogin("https://other.example").ShouldBeFalse();
    }

    [Fact]
    public void Listed_and_key_origins_pass_and_any_origin_uses_anonymous_widgets_unless_only_listed()
    {
        var set = Set(" HTTPS://Site.Example/shop \n\r\nhttps://second.example", keyOrigins: ["https://shop.example"]);

        set.Listed.ShouldBe(["https://site.example", "https://second.example"], ignoreOrder: true);
        foreach (var origin in new[] { "https://site.example", "https://second.example", "https://shop.example" })
        {
            set.MayLogin(origin).ShouldBeTrue(origin);
        }

        set.MayLogin("https://other.example").ShouldBeFalse();
        set.MayLogin("null").ShouldBeFalse();
        set.MayUseAnonymous("https://other.example").ShouldBeTrue();
        (set with { OnlyListed = true }).MayUseAnonymous("https://other.example").ShouldBeFalse();
        (set with { OnlyListed = true }).MayUseAnonymous("https://shop.example").ShouldBeTrue();
    }

    [Fact]
    public void Anonymous_ip_ranges_come_from_the_setting()
    {
        var set = Set(ipRanges: "203.0.113.0/24\n2001:db8::/32");
        set.MayUseAnonymousFrom(IPAddress.Parse("203.0.113.9")).ShouldBeTrue();
        set.MayUseAnonymousFrom(IPAddress.Parse("2001:db8::1")).ShouldBeTrue();
        set.MayUseAnonymousFrom(IPAddress.Parse("198.51.100.1")).ShouldBeFalse();
        set.MayUseAnonymousFrom(null).ShouldBeFalse();

        var open = Set(ipRanges: "");
        open.MayUseAnonymousFrom(IPAddress.Parse("198.51.100.1")).ShouldBeTrue();
        open.MayUseAnonymousFrom(null).ShouldBeTrue();
    }

    [Fact]
    public void An_unreadable_ip_range_list_closes_the_anonymous_widgets_only()
    {
        var set = Set("https://site.example", ipRanges: "203.0.113.0/24\nnope");

        set.AnonymousIpRanges.ShouldBeNull();
        set.MayUseAnonymousFrom(IPAddress.Parse("203.0.113.5")).ShouldBeFalse();
        set.MayUseAnonymousFrom(null).ShouldBeFalse();
        set.MayLogin("https://site.example").ShouldBeTrue();
        set.MayUseAnonymous("https://any.example").ShouldBeTrue();
    }
}
