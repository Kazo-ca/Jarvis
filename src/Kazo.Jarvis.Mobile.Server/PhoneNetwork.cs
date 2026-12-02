using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace Kazo.Jarvis.Mobile.Server;

/// <summary>
/// What « the local network and the VPN » means for the phone server (US4.1, US4.11): private IPv4 ranges, the shared
/// range of the VPNs such as Tailscale (100.64.0.0/10), link-local and unique local IPv6 addresses, and the loopback.
/// Any other caller is refused, even if a router forwards the port.
/// </summary>
public static class PhoneNetwork
{
    /// <summary>Whether a caller may reach the phone server.</summary>
    /// <param name="address">The remote address.</param>
    /// <returns><see langword="true"/> for the local network, a VPN or this PC.</returns>
    public static bool IsAllowed(IPAddress? address)
    {
        if (address is null)
        {
            return false;
        }

        if (address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
        }

        if (IPAddress.IsLoopback(address))
        {
            return true;
        }

        if (address.AddressFamily == AddressFamily.InterNetworkV6)
        {
            // fe80::/10 link-local, fc00::/7 unique local (Tailscale uses fd7a:115c:a1e0::/48).
            var bytes = address.GetAddressBytes();
            return address.IsIPv6LinkLocal || (bytes[0] & 0xFE) == 0xFC;
        }

        return IsPrivate(address) || IsVpn(address);
    }

    /// <summary>
    /// An address as the log shows it: a server that listens on IPv4 and IPv6 at once sees an IPv4 caller as
    /// <c>::ffff:192.168.1.20</c>, written here <c>192.168.1.20</c>, the way the user knows it.
    /// </summary>
    /// <param name="address">The remote address.</param>
    /// <returns>The address, or <c>?</c> when there is none.</returns>
    public static string Shown(IPAddress? address) =>
        address is null ? "?" : (address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address).ToString();

    /// <summary>An end point as the log shows it (see <see cref="Shown(IPAddress?)"/>).</summary>
    /// <param name="remote">The remote end point.</param>
    /// <returns>The address and the port, or <c>?</c> when there is none.</returns>
    public static string Shown(EndPoint? remote) =>
        remote is IPEndPoint ip ? $"{Shown(ip.Address)}:{ip.Port}" : remote?.ToString() ?? "?";

    /// <summary>The addresses of this PC a phone can use, local network first, then VPN.</summary>
    /// <param name="port">The port of the server.</param>
    /// <param name="scheme">The scheme, <c>https</c> on the PC.</param>
    /// <returns>The addresses.</returns>
    public static IReadOnlyList<Uri> AddressesOf(int port, string scheme)
    {
        var found = new List<IPAddress>();
        try
        {
            foreach (var card in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (card.OperationalStatus != OperationalStatus.Up || card.NetworkInterfaceType == NetworkInterfaceType.Loopback)
                {
                    continue;
                }

                found.AddRange(card.GetIPProperties().UnicastAddresses
                    .Select(unicast => unicast.Address)
                    .Where(address => address.AddressFamily == AddressFamily.InterNetwork && (IsPrivate(address) || IsVpn(address))));
            }
        }
        catch (NetworkInformationException)
        {
            // No list of the cards: the page says the server listens, without an address to show.
        }

        return found
            .Distinct()
            .OrderBy(address => IsVpn(address) ? 1 : 0)
            .Select(address => new UriBuilder(scheme, address.ToString(), port).Uri)
            .ToArray();
    }

    private static bool IsPrivate(IPAddress address)
    {
        var b = address.GetAddressBytes();
        return b.Length == 4 && (b[0] == 10 || (b[0] == 172 && b[1] is >= 16 and <= 31) || (b[0] == 192 && b[1] == 168) || (b[0] == 169 && b[1] == 254));
    }

    private static bool IsVpn(IPAddress address)
    {
        var b = address.GetAddressBytes();
        return b.Length == 4 && b[0] == 100 && b[1] is >= 64 and <= 127;
    }
}
