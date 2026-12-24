using System.Net;
using System.Net.Sockets;

namespace Radar.Contracts;

/// <summary>
/// The addresses Radar may connect to when it calls out to a host it does not control (articles, webhooks): only public unicast ones. Private, loopback, link-local,
/// carrier-grade NAT, documentation, benchmarking, multicast and reserved ranges are refused, also when an IPv6 address
/// embeds one of them (IPv4-mapped, IPv4-compatible, NAT64 and 6to4).
/// </summary>
public static class PublicAddressPolicy
{
    public static bool IsPublic(IPAddress address)
    {
        ArgumentNullException.ThrowIfNull(address);
        if (address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
        }

        return address.AddressFamily switch
        {
            AddressFamily.InterNetwork => IsPublicV4(address.GetAddressBytes()),
            AddressFamily.InterNetworkV6 => IsPublicV6(address),
            _ => false,
        };
    }

    private static bool IsPublicV4(ReadOnlySpan<byte> b) => !(
        b[0] == 0
        || b[0] == 10
        || (b[0] == 100 && (b[1] & 0xC0) == 64)
        || b[0] == 127
        || (b[0] == 169 && b[1] == 254)
        || (b[0] == 172 && (b[1] & 0xF0) == 16)
        || (b[0] == 192 && b[1] == 0 && b[2] is 0 or 2)
        || (b[0] == 192 && b[1] == 88 && b[2] == 99)
        || (b[0] == 192 && b[1] == 168)
        || (b[0] == 198 && (b[1] & 0xFE) == 18)
        || (b[0] == 198 && b[1] == 51 && b[2] == 100)
        || (b[0] == 203 && b[1] == 0 && b[2] == 113)
        || b[0] >= 224);

    private static bool IsPublicV6(IPAddress address)
    {
        if (address.IsIPv6Teredo)
        {
            return false;
        }

        ReadOnlySpan<byte> b = address.GetAddressBytes();
        if (b[..12].IndexOfAnyExcept((byte)0) < 0)
        {
            return IsPublicV4(b[12..]);
        }

        if (b[0] == 0x00 && b[1] == 0x64 && b[2] == 0xFF && b[3] == 0x9B && b[4..12].IndexOfAnyExcept((byte)0) < 0)
        {
            return IsPublicV4(b[12..]);
        }

        if (b[0] == 0x20 && b[1] == 0x02)
        {
            return IsPublicV4(b[2..6]);
        }

        if (b[0] == 0x20 && b[1] == 0x01 && b[2] == 0x0D && b[3] == 0xB8)
        {
            return false;
        }

        // Only global unicast (2000::/3): this leaves out ULA fc00::/7, link-local fe80::/10 and multicast ff00::/8.
        return (b[0] & 0xE0) == 0x20;
    }
}
