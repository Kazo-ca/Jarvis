using System.Security.Cryptography;
using Kazo.Jarvis.Kernel.PhoneLink;

namespace Kazo.Jarvis.Features.Mobile.Pairing;

/// <summary>
/// The pairing of a phone (US4.2): the PC draws a one-time code of <see cref="CodeLength"/> digits, valid
/// <see cref="Validity"/>, shown in the code QR. The code opens one pairing, and dies after <see cref="MostAttempts"/>
/// wrong tries, so that it cannot be guessed. One code at a time.
/// </summary>
public sealed class PhonePairing
{
    /// <summary>The number of digits of the code.</summary>
    public const int CodeLength = 6;

    /// <summary>Wrong codes accepted before the current one dies.</summary>
    public const int MostAttempts = 5;

    /// <summary>How long a code is valid.</summary>
    public static readonly TimeSpan Validity = TimeSpan.FromMinutes(5);

    private readonly PhoneRegistry phones;
    private readonly TimeProvider time;
    private readonly Lock gate = new();
    private PairingCode? current;

    /// <summary>Creates the pairing.</summary>
    /// <param name="phones">Where a paired phone goes.</param>
    /// <param name="time">The clock of the validity.</param>
    public PhonePairing(PhoneRegistry phones, TimeProvider time)
    {
        this.phones = phones;
        this.time = time;
    }

    /// <summary>Raised when a code starts, ends or is used.</summary>
    public event Action? Changed;

    /// <summary>The code in force, or <see langword="null"/>.</summary>
    public PairingCode? Current
    {
        get
        {
            lock (gate)
            {
                if (current is { } code && time.GetUtcNow() >= code.Until)
                {
                    current = null;
                }

                return current;
            }
        }
    }

    /// <summary>Draws a new code; the previous one dies.</summary>
    /// <returns>The code.</returns>
    public PairingCode Start()
    {
        var digits = RandomNumberGenerator.GetInt32(0, (int)Math.Pow(10, CodeLength)).ToString("D" + CodeLength, System.Globalization.CultureInfo.InvariantCulture);
        var code = new PairingCode(digits, time.GetUtcNow() + Validity);
        lock (gate)
        {
            current = code;
            attempts = 0;
        }

        Changed?.Invoke();
        return code;
    }

    /// <summary>Ends the code in force without pairing.</summary>
    public void Cancel()
    {
        lock (gate)
        {
            current = null;
        }

        Changed?.Invoke();
    }

    /// <summary>A phone sent a code: when it is the one in force, the phone is paired and gets its token.</summary>
    /// <param name="request">The code and the name of the phone.</param>
    /// <param name="cancellationToken">Cancels the writing.</param>
    /// <returns>The token, or why the phone was refused.</returns>
    public async ValueTask<PairingOutcome> PairAsync(PairingRequest? request, CancellationToken cancellationToken = default)
    {
        if (request is null || string.IsNullOrWhiteSpace(request.Code) || string.IsNullOrWhiteSpace(request.Phone))
        {
            return PairingOutcome.Refused(PairingRefusal.Incomplete);
        }

        lock (gate)
        {
            if (Current is not { } code)
            {
                return PairingOutcome.Refused(PairingRefusal.NoCode);
            }

            if (!CryptographicOperations.FixedTimeEquals(
                System.Text.Encoding.ASCII.GetBytes(request.Code.Trim()), System.Text.Encoding.ASCII.GetBytes(code.Digits)))
            {
                if (++attempts >= MostAttempts)
                {
                    current = null;
                }

                return PairingOutcome.Refused(PairingRefusal.WrongCode);
            }

            // One code, one phone.
            current = null;
        }

        var name = request.Phone.Trim();
        var token = await phones.AddAsync(name.Length > 60 ? name[..60] : name, cancellationToken: cancellationToken).ConfigureAwait(false);
        Changed?.Invoke();
        return new PairingOutcome(token, null);
    }

    private int attempts;
}

/// <summary>A one-time pairing code.</summary>
/// <param name="Digits">The digits.</param>
/// <param name="Until">When it dies.</param>
public sealed record PairingCode(string Digits, DateTimeOffset Until);

/// <summary>Why a phone was not paired.</summary>
public enum PairingRefusal
{
    /// <summary>The code or the name is missing.</summary>
    Incomplete,

    /// <summary>No code is in force: none was drawn, or it expired, or it was used.</summary>
    NoCode,

    /// <summary>Not the code in force.</summary>
    WrongCode,
}

/// <summary>The outcome of a pairing request.</summary>
/// <param name="Token">The token of the new phone, or <see langword="null"/> when refused.</param>
/// <param name="Refusal">Why it was refused.</param>
public sealed record PairingOutcome(string? Token, PairingRefusal? Refusal)
{
    /// <summary>A refusal.</summary>
    /// <param name="refusal">Why.</param>
    /// <returns>The outcome.</returns>
    public static PairingOutcome Refused(PairingRefusal refusal) => new(null, refusal);
}
