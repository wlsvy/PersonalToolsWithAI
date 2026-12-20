using System.Net;
using System.Net.Sockets;

namespace EditorCore;

/// Image links come from documents the user did not necessarily write, so fetching them must not reach this machine
/// or the local network (SSRF): only public unicast addresses are allowed.
public static class PublicAddress
{
    public static bool IsPublic(IPAddress address)
    {
        if (address.IsIPv4MappedToIPv6) address = address.MapToIPv4();
        if (IPAddress.IsLoopback(address) || address.Equals(IPAddress.Any) || address.Equals(IPAddress.IPv6Any)) return false;
        if (address.AddressFamily == AddressFamily.InterNetwork)
        {
            var b = address.GetAddressBytes();
            return !(b[0] == 0 || b[0] == 10 || b[0] == 127                // this network, private, loopback
                     || (b[0] == 100 && b[1] is >= 64 and <= 127)          // carrier-grade NAT
                     || (b[0] == 169 && b[1] == 254)                       // link-local (incl. cloud metadata)
                     || (b[0] == 172 && b[1] is >= 16 and <= 31)           // private
                     || (b[0] == 192 && b[1] == 168)                       // private
                     || b[0] >= 224);                                      // multicast, reserved, broadcast
        }
        if (address.AddressFamily == AddressFamily.InterNetworkV6)
        {
            var b = address.GetAddressBytes();
            return !(address.IsIPv6LinkLocal || address.IsIPv6SiteLocal || address.IsIPv6Multicast
                     || (b[0] & 0xFE) == 0xFC);                            // unique local fc00::/7
        }
        return false;
    }
}
