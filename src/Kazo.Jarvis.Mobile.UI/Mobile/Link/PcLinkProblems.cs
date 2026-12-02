using System.Net.Sockets;

namespace Kazo.Jarvis.Mobile.UI.Mobile.Link;

/// <summary>
/// Names the likely cause of a failed attempt to reach the PC, for the log: the raw error of a socket says little to
/// who reads it during a test. Used by the link and by the pairing.
/// </summary>
public static class PcLinkProblems
{
    /// <summary>The likely cause of <paramref name="exception"/>, in a sentence.</summary>
    /// <param name="exception">What the attempt raised.</param>
    /// <returns>The cause, and what to check.</returns>
    public static string Hint(Exception exception)
    {
        ArgumentNullException.ThrowIfNull(exception);
        for (var current = exception; current is not null; current = current.InnerException)
        {
            switch (current)
            {
                case SocketException { SocketErrorCode: SocketError.ConnectionRefused }:
                    return "the PC answers but nothing listens on this port: is the phone server open (Settings, Phones) and is the port the right one?";
                case SocketException { SocketErrorCode: SocketError.TimedOut or SocketError.HostUnreachable or SocketError.NetworkUnreachable or SocketError.HostDown }:
                    return "no answer from this address: the phone is on another network (mobile data, guest Wi-Fi), the address of the PC changed, or the Windows firewall blocks the port";
                case SocketException { SocketErrorCode: SocketError.HostNotFound or SocketError.TryAgain or SocketError.NoData }:
                    return "the name of the PC is unknown on this network: use its numeric address";
                case SocketException socket:
                    return $"network error {socket.SocketErrorCode}";
                case System.Security.Authentication.AuthenticationException:
                    return "TLS failed: the certificate was refused, or the port does not speak HTTPS";
                case HttpRequestException { StatusCode: { } status }:
                    return $"the PC answered HTTP {(int)status}: {((int)status is 401 or 403 ? "the phone is not accepted (revoked, or paired with another PC)" : "something else than Jarvis may listen on this port")}";
                case TimeoutException or TaskCanceledException:
                    return "no answer in time: the phone is on another network, the address of the PC changed, or the Windows firewall blocks the port";
                default:
                    break;
            }
        }

        return "see the error below";
    }
}
