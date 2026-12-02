using System.Net;
using System.Net.Http.Json;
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

        LogStarted(string.Join(", ", invitation.Addresses), invitation.Fingerprint is null ? "typed, the first certificate seen is kept" : "code QR, certificate SHA-256 " + invitation.Fingerprint);
        var outcome = PcPairingOutcome.Unreachable;
        foreach (var address in invitation.Addresses)
        {
            var started = System.Diagnostics.Stopwatch.GetTimestamp();
            outcome = await TryAsync(address, invitation, cancellationToken).ConfigureAwait(false);
            LogOutcome(address, outcome, System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds);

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
            LogAnswer(address, (int)response.StatusCode, pin.Describe());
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
            // The other addresses of the invitation are kept for later (US4.11): the VPN when away from home.
            var others = invitation.Addresses.Where(other => other != address).ToArray();
            await store.SaveAsync(new PairedPc(address, answer.Token, fingerprint, answer.Pc) { Others = others }, cancellationToken).ConfigureAwait(false);
            return PcPairingOutcome.Paired;
        }
        catch (Exception) when (pin.Refused)
        {
            // Another certificate than the one of the code QR: perhaps not the PC of the user. The check itself says
            // so, whatever error the platform raises for a refused certificate.
            LogWrongCertificate(address, pin.Describe());
            return PcPairingOutcome.WrongCertificate;
        }
#pragma warning disable CA1031 // Whatever the platform raises (Android has its own errors), the address did not answer: the screen says so and the log says why.
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
#pragma warning restore CA1031
        {
            LogUnreachable(exception, address, PcLinkProblems.Hint(exception), pin.Describe());
            return PcPairingOutcome.Unreachable;
        }
    }

    private static bool HasPort(string text)
    {
        var authority = text.Contains("://", StringComparison.Ordinal) ? text[(text.IndexOf("://", StringComparison.Ordinal) + 3)..] : text;
        authority = authority.Split('/')[0];
        return authority.LastIndexOf(':') > authority.LastIndexOf(']');
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Pairing starts. Addresses, in order: {Addresses}. Invitation: {Invitation}.")]
    private partial void LogStarted(string addresses, string invitation);

    [LoggerMessage(Level = LogLevel.Information, Message = "Pairing with {Address}: {Outcome} after {Elapsed:F0} ms.")]
    private partial void LogOutcome(Uri address, PcPairingOutcome outcome, double elapsed);

    [LoggerMessage(Level = LogLevel.Information, Message = "The PC at {Address} answered the pairing with HTTP {Status}; {Certificate}.")]
    private partial void LogAnswer(Uri address, int status, string certificate);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The PC at {Address} did not answer the pairing: {Hint}; {Certificate}.")]
    private partial void LogUnreachable(Exception exception, Uri address, string hint, string certificate);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The computer at {Address} is not the one of the code QR, nothing was sent to it: {Certificate}.")]
    private partial void LogWrongCertificate(Uri address, string certificate);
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
