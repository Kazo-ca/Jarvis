using System.Text.Json;

namespace Kazo.Jarvis.Kernel.PhoneLink;

/// <summary>
/// How a phone is paired (ADR 0028, section 3; US4.2): the PC shows a code QR that carries its addresses, a one-time
/// code and the fingerprint of its certificate; the phone sends the code with its name to <see cref="PairPath"/> and
/// receives its own token. The one-time code is the only secret of that request.
/// </summary>
public static class PhonePairingContract
{
    /// <summary>The path of the pairing request (<c>POST</c>, JSON <see cref="PairingRequest"/>).</summary>
    public const string PairPath = "/phone-pair";

    /// <summary>The prefix of the text of the code QR.</summary>
    public const string QrPrefix = "kazo-jarvis-pair:";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>The text of the code QR.</summary>
    /// <param name="invitation">What the phone needs.</param>
    /// <returns>The prefix followed by the invitation in JSON.</returns>
    public static string QrText(PairingInvitation invitation) => QrPrefix + JsonSerializer.Serialize(invitation, Json);

    /// <summary>Reads the text of a code QR.</summary>
    /// <param name="text">The text read by the camera.</param>
    /// <param name="invitation">The invitation, when the text is one.</param>
    /// <returns>Whether the text is a Jarvis invitation.</returns>
    public static bool TryReadQr(string? text, out PairingInvitation? invitation)
    {
        invitation = null;
        if (text is null || !text.StartsWith(QrPrefix, StringComparison.Ordinal))
        {
            return false;
        }

        try
        {
            invitation = JsonSerializer.Deserialize<PairingInvitation>(text[QrPrefix.Length..], Json);
        }
        catch (JsonException)
        {
            return false;
        }

        return invitation is { Addresses.Count: > 0 } && !string.IsNullOrWhiteSpace(invitation.Code);
    }
}

/// <summary>What the code QR carries.</summary>
/// <param name="Addresses">The addresses of the PC server, best first.</param>
/// <param name="Code">The one-time code.</param>
/// <param name="Fingerprint">The SHA-256 of the certificate of the PC, or <see langword="null"/> without HTTPS.</param>
public sealed record PairingInvitation(IReadOnlyList<Uri> Addresses, string Code, string? Fingerprint);

/// <summary>The phone asks to be paired.</summary>
/// <param name="Code">The one-time code shown by the PC.</param>
/// <param name="Phone">The name of the phone, shown in the list of the PC.</param>
public sealed record PairingRequest(string Code, string Phone);

/// <summary>The PC accepted the phone.</summary>
/// <param name="Token">The token of this phone, to keep in its secure storage.</param>
/// <param name="Pc">The name of the PC, shown on the phone.</param>
public sealed record PairingAnswer(string Token, string Pc);
