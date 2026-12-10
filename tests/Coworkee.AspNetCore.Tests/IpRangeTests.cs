using System.Net;
using Coworkee.Contracts.Net;

namespace Coworkee.AspNetCore.Tests;

public sealed class IpRangeTests
{
    [Theory]
    [InlineData("10.1.2.3/8", "10.0.0.0/8")]
    [InlineData("2001:DB8:0:0::1/32", "2001:db8::/32")]
    [InlineData("::1", "::1/128")]
    [InlineData("203.0.113.7", "203.0.113.7/32")]
    [InlineData("::ffff:203.0.113.0/120", "203.0.113.0/24")]
    public void Parses_and_normalizes(string text, string expected) => IpRange.Parse(text).ToString().ShouldBe(expected);

    [Theory]
    [InlineData("10.0.0.0/33")]
    [InlineData("::/129")]
    [InlineData("10.0.0.0/-1")]
    [InlineData("10.0.0.0/8/8")]
    [InlineData("abc")]
    [InlineData("10/8")]
    [InlineData("192.168/16")]
    [InlineData("010.0.0.0/8")]
    [InlineData("0x0A.0.0.0/8")]
    [InlineData("")]
    [InlineData(null)]
    public void Refuses_garbage(string? text) => IpRange.TryParse(text, out _).ShouldBeFalse();

    [Fact]
    public void An_empty_range_holds_nothing()
    {
        default(IpRange).Contains(IPAddress.Loopback).ShouldBeFalse();
        default(IpRange).ToString().ShouldBe("");
    }

    [Fact]
    public void Serializes_as_its_text()
    {
        IpRange[] ranges = [IpRange.Parse("203.0.113.0/24"), IpRange.Parse("2001:db8::/32")];

        var json = System.Text.Json.JsonSerializer.Serialize(ranges);

        json.ShouldBe("""["203.0.113.0/24","2001:db8::/32"]""");
        System.Text.Json.JsonSerializer.Deserialize<IpRange[]>(json).ShouldBe(ranges);
    }

    [Fact]
    public void A_list_names_the_invalid_entry()
    {
        IpRange.ParseList("10.0.0.0/8, 192.168.0.0/16").Count.ShouldBe(2);
        IpRange.ParseList(null).ShouldBeEmpty();
        Should.Throw<FormatException>(() => IpRange.ParseList("10.0.0.0/8\nnope")).Message.ShouldContain("nope");
    }

    [Fact]
    public void Mapped_ipv4_matches_ipv4_ranges_both_ways()
    {
        IpRange.Parse("203.0.113.0/24").Contains(IPAddress.Parse("::ffff:203.0.113.7")).ShouldBeTrue();
        IpRange.Parse("::ffff:203.0.113.0/120").Contains(IPAddress.Parse("203.0.113.9")).ShouldBeTrue();
        IpRange.Parse("203.0.113.0/24").Contains(IPAddress.Parse("203.0.114.1")).ShouldBeFalse();
    }

    [Fact]
    public void Ipv6_contains_compares_bytes()
    {
        var range = IpRange.Parse("2001:db8::/32");
        range.Contains(IPAddress.Parse("2001:db8:ffff::1")).ShouldBeTrue();
        range.Contains(IPAddress.Parse("2001:db9::1")).ShouldBeFalse();
        range.Contains(IPAddress.Parse("10.0.0.1")).ShouldBeFalse();
    }

    [Fact]
    public void Uneven_prefixes_and_everything_work()
    {
        IpRange.Parse("100.64.0.0/10").Contains(IPAddress.Parse("100.127.255.255")).ShouldBeTrue();
        IpRange.Parse("100.64.0.0/10").Contains(IPAddress.Parse("100.128.0.0")).ShouldBeFalse();
        IpRange.Parse("0.0.0.0/0").Contains(IPAddress.Parse("8.8.8.8")).ShouldBeTrue();
        IpRange.Parse("0.0.0.0/0").Contains(null).ShouldBeFalse();
    }
}
