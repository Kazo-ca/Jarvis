using System.Net;
using System.Net.Http.Json;
using System.Security.Authentication;
using Kazo.Jarvis.Kernel.PhoneLink;
using Kazo.Jarvis.Mobile.UI.Mobile.Link;
using Kazo.Jarvis.Mobile.UI.Mobile.Native;
using Microsoft.Extensions.Logging;

namespace Kazo.Jarvis.Mobile.UI.Mobile.Pairing;

/// <summary>
/// The phone side of the pairing (US4.2): sends the one-time code to each address of the invitation, best first,
/// checks the certificate of the PC, and keeps the PC and the token it gives in <see cref="IPairedPcStore"/>.
/// </summary>
public sealed partial class PcPairingClient
{
    /// <summary>How long one address may take to answer.</summary>
    public static readonly TimeSpan AddressTimeout = TimeSpan.FromSeconds(6);

    private readonly IPairedPcStore store;
    private readonly IDeviceName device;
    private readonly ILogger<PcPairingClient> logger;

    /// <summary>Creates the client.</summary>
    /// <param name="store">Where the paired PC is kept.</param>
    /// <param name="device">The name of this phone, sent to the PC.</param>
    /// <param name="logger">Logs the failed attempts; never the code nor the token.</param>
    public PcPairingClient(IPairedPcStore store, IDeviceName device, ILogger<PcPairingClient> logger)
    {
        this.store = store;
        this.device = device;
        this.logger = logger;
    }

    /// <summary>
    /// Reads an address typed by the user: <c>https</c> when no scheme is given, <see cref="PhoneServerOptions.DefaultPort"/>
    /// when no port is given.
    /// </summary>
    /// <param name="typed">What the user typed, such as <c>192.168.1.20</c> or <c>192.168.1.20:47822</c>.</param>
    /// <param name="address">The address of the PC server.</param>
    /// <returns>Whether the text is an address.</returns>
    public static bool TryReadAddress(string? typed, out Uri address)
    {
        address = null!;
        var text = typed?.Trim() ?? string.Empty;
        if (text.Length == 0)
        {
            return false;
        }

        var hasScheme = text.Contains("://", StringComparison.Ordinal);
        if (!Uri.TryCreate(hasScheme ? text : "https://" + text, UriKind.Absolute, out var read)
            || (read.Scheme != Uri.UriSchemeHttps && read.Scheme != Uri.UriSchemeHttp)
            || string.IsNullOrEmpty(read.Host))
        {
            return false;
        }

        // A typed address without port means the port of Jarvis, not the port of HTTPS.
        var port = read.IsDefaultPort && !HasPort(text) ? PhoneServerOptions.DefaultPort : read.Port;
        address = new UriBuilder(read.Scheme, read.Host, port).Uri;
        return true;
    }

    /// <summary>Pairs the phone with the PC of <paramref name="invitation"/>.</summary>
    /// <param name="invitation">Read from the code QR, or typed (one address, no fingerprint).</param>
    /// <param name="cancellationToken">Cancels the pairing.</param>
    /// <returns>What happened; the PC is kept only on <see cref="PcPairingOutcome.Paired"/>.</returns>
    public async Task<PcPairingOutcome> PairAsync(PairingInvitation invitation, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(invitation);
        if (invitation.Addresses.Count == 0 || string.IsNullOrWhiteSpace(invitation.Code))
        {
            return PcPairingOutcome.Incomplete;
        }

        var outcome = PcPairingOutcome.Unreachable;
        foreach (var address in invitation.Addresses)
        {
            outcome = await TryAsync(address, invitation, cancellationToken).ConfigureAwait(false);

            // Only an address that does not answer sends to the next one: a refused code is refused everywhere.
            if (outcome != PcPairingOutcome.Unreachable)
            {
                break;
            }
        }

        return outcome;
    }

    private async Task<PcPairingOutcome> TryAsync(Uri address, PairingInvitation invitation, CancellationToken cancellationToken)
    {
        var pin = new PinnedCertificate(invitation.Fingerprint);
        using var http = new HttpClient(pin.Handler(), disposeHandler: true) { Timeout = AddressTimeout };
        try
        {
            using var response = await http.PostAsJsonAsync(
                new Uri(address, PhonePairingContract.PairPath),
                new PairingRequest(invitation.Code.Trim(), device.Name),
                cancellationToken).ConfigureAwait(false);
            if (response.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.BadRequest)
            {
                return PcPairingOutcome.WrongCode;
            }

            response.EnsureSuccessStatusCode();
            var answer = await response.Content.ReadFromJsonAsync<PairingAnswer>(cancellationToken).ConfigureAwait(false);
            if (answer is null || string.IsNullOrEmpty(answer.Token))
            {
                return PcPairingOutcome.Unreachable;
            }

            // Typed without fingerprint: the certificate seen now is the one kept (first use).
            var fingerprint = address.Scheme == Uri.UriSchemeHttps ? invitation.Fingerprint ?? pin.Seen : null;
            await store.SaveAsync(new PairedPc(address, answer.Token, fingerprint, answer.Pc), cancellationToken).ConfigureAwait(false);
            return PcPairingOutcome.Paired;
        }
        catch (HttpRequestException exception) when (exception.InnerException is AuthenticationException && invitation.Fingerprint is not null)
        {
            // Another certificate than the one of the code QR: perhaps not the PC of the user.
            LogWrongCertificate(address);
            return PcPairingOutcome.WrongCertificate;
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException
            && !cancellationToken.IsCancellationRequested)
        {
            LogUnreachable(address, exception);
            return PcPairingOutcome.Unreachable;
        }
    }

    private static bool HasPort(string text)
    {
        var authority = text.Contains("://", StringComparison.Ordinal) ? text[(text.IndexOf("://", StringComparison.Ordinal) + 3)..] : text;
        authority = authority.Split('/')[0];
        return authority.LastIndexOf(':') > authority.LastIndexOf(']');
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "The PC at {Address} did not answer the pairing.")]
    private partial void LogUnreachable(Uri address, Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The PC at {Address} showed another certificate than the one of the code QR.")]
    private partial void LogWrongCertificate(Uri address);
}

/// <summary>What a pairing attempt gave.</summary>
public enum PcPairingOutcome
{
    /// <summary>The PC accepted the phone; it is kept.</summary>
    Paired,

    /// <summary>No address or no code.</summary>
    Incomplete,

    /// <summary>The PC refused the code: wrong, expired, or too many attempts.</summary>
    WrongCode,

    /// <summary>No address answered.</summary>
    Unreachable,

    /// <summary>The PC showed another certificate than the one of the code QR.</summary>
    WrongCertificate,
}
