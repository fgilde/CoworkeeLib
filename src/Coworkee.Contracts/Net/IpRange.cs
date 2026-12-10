using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Coworkee.Contracts.Net;

/// <summary>
/// An IP network (<c>203.0.113.0/24</c>, <c>2001:db8::/32</c>) for opt-in address restrictions; IPv4-mapped IPv6 addresses count as IPv4. JSON writes it
/// as its text (<see cref="IPAddress"/> itself does not serialize), so caches can hold it.
/// </summary>
[JsonConverter(typeof(IpRangeJsonConverter))]
public readonly record struct IpRange(IPAddress Network, int PrefixLength)
{
    /// <summary>Reads <c>a.b.c.d</c>, <c>a.b.c.d/n</c> or IPv6 with or without <c>/n</c>; a bare address is a single host. Host bits are cleared.</summary>
    public static bool TryParse(string? text, out IpRange range)
    {
        range = default;
        var parts = text?.Trim().Split('/');
        if (parts is not { Length: 1 or 2 } || !IPAddress.TryParse(parts[0], out var address) || (address.AddressFamily == AddressFamily.InterNetworkV6 && address.ScopeId != 0)
            // IPAddress also reads "10", "192.168", "010.0.0.1" and "0x0A.0.0.0" as other addresses: IPv4 needs four plain decimal octets
            || (!parts[0].Contains(':') && address.ToString() != parts[0]))
        {
            return false;
        }

        // "::ffff:1.2.3.4/120" is the IPv4 range /24 (prefix >= 96 only; shorter ones span more than IPv4)
        var mapped = address.IsIPv4MappedToIPv6;
        var max = address.AddressFamily == AddressFamily.InterNetwork ? 32 : 128;
        var prefix = max;
        if (parts.Length == 2 && (!parts[1].All(char.IsAsciiDigit) || !int.TryParse(parts[1], out prefix) || prefix > max))
        {
            return false;
        }

        if (mapped && prefix >= 96)
        {
            address = address.MapToIPv4();
            prefix -= 96;
        }

        var bytes = address.GetAddressBytes();
        for (var i = 0; i < bytes.Length; i++)
        {
            var keep = Math.Clamp(prefix - i * 8, 0, 8);
            bytes[i] &= (byte)(0xFF << (8 - keep));
        }

        range = new IpRange(new IPAddress(bytes), prefix);
        return true;
    }

    public static IpRange Parse(string text) =>
        TryParse(text, out var range) ? range : throw new FormatException($"'{text}' is not an IP address or range.");

    /// <summary>Whether the address lies in the range; null is never inside.</summary>
    public bool Contains(IPAddress? address)
    {
        // default(IpRange) has no network and holds nothing
        if (address is null || Network is null)
        {
            return false;
        }

        if (address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
        }

        if (address.AddressFamily != Network.AddressFamily)
        {
            return false;
        }

        var left = address.GetAddressBytes();
        var right = Network.GetAddressBytes();
        for (var i = 0; i < left.Length; i++)
        {
            var keep = Math.Clamp(PrefixLength - i * 8, 0, 8);
            if (keep == 0)
            {
                break;
            }

            var mask = (byte)(0xFF << (8 - keep));
            if ((left[i] & mask) != right[i])
            {
                return false;
            }
        }

        return true;
    }

    public override string ToString() => Network is null ? "" : $"{Network.ToString().ToLowerInvariant()}/{PrefixLength}";

    /// <summary>Ranges one per line or comma separated; an invalid entry throws a <see cref="FormatException"/> naming it. An empty list means "no restriction", callers check <c>Count == 0</c> themselves.</summary>
    public static IReadOnlyList<IpRange> ParseList(string? lines) =>
        (lines ?? "").Split(['\n', '\r', ','], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(Parse).ToList();

    public static bool AnyContains(IReadOnlyList<IpRange> ranges, IPAddress? address) => address is not null && ranges.Any(r => r.Contains(address));
}

internal sealed class IpRangeJsonConverter : JsonConverter<IpRange>
{
    public override IpRange Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        IpRange.TryParse(reader.GetString(), out var range) ? range : throw new JsonException("No IP address or range.");

    public override void Write(Utf8JsonWriter writer, IpRange value, JsonSerializerOptions options) => writer.WriteStringValue(value.ToString());
}
