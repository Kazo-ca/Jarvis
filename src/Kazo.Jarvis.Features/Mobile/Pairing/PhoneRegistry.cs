using System.Security.Cryptography;
using System.Text;
using Kazo.Jarvis.Kernel.PhoneLink;
using Kazo.Jarvis.Kernel.Secrets;
using Kazo.Jarvis.Kernel.Settings;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Kazo.Jarvis.Features.Mobile.Pairing;

/// <summary>
/// The paired phones (US4.2, US4.3): names and dates in the settings, the SHA-256 of each token in the vault. A token
/// is compared by its fingerprint in constant time; the token itself is never kept on the PC. The last connection is
/// written at most once an hour, so a phone that reconnects often does not rewrite <c>config.json</c>.
/// </summary>
public sealed partial class PhoneRegistry : IPairedPhones
{
    /// <summary>How often the last connection of a phone is written.</summary>
    public static readonly TimeSpan SeenStep = TimeSpan.FromHours(1);

    private const string SecretPrefix = "Mobile.Phone.";

    private readonly ISettingsStore settings;
    private readonly ISecretVault vault;
    private readonly TimeProvider time;
    private readonly ILogger logger;
    private readonly SemaphoreSlim turn = new(1, 1);
    private Dictionary<string, byte[]>? fingerprints;

    /// <summary>Creates the registry.</summary>
    /// <param name="settings">Where the names and dates are.</param>
    /// <param name="vault">Where the fingerprints of the tokens are.</param>
    /// <param name="time">The clock of the dates.</param>
    /// <param name="logger">Logs the phones added and revoked, and a damaged entry; never a token.</param>
    public PhoneRegistry(ISettingsStore settings, ISecretVault vault, TimeProvider time, ILogger<PhoneRegistry>? logger = null)
    {
        this.logger = logger ?? NullLogger<PhoneRegistry>.Instance;
        this.settings = settings;
        this.vault = vault;
        this.time = time;
    }

    /// <inheritdoc />
    public event Action<string>? Revoked;

    /// <summary>Raised when a phone is added, revoked or seen.</summary>
    public event Action? Changed;

    /// <summary>The paired phones.</summary>
    public IReadOnlyList<PairedPhoneEntry> Phones => settings.Read(PairedPhonesOptions.Section).Phones;

    /// <inheritdoc />
    public string? NameOf(string id) => Phones.FirstOrDefault(phone => string.Equals(phone.Id, id, StringComparison.Ordinal))?.Name;

    /// <inheritdoc />
    public async ValueTask<PhoneIdentity?> FindAsync(string? token, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(token))
        {
            return null;
        }

        var wanted = Fingerprint(token);
        var known = await FingerprintsAsync(cancellationToken).ConfigureAwait(false);
        string? found = null;
        foreach (var (id, fingerprint) in known)
        {
            // Every entry is compared, so the time taken says nothing about which one matched.
            if (CryptographicOperations.FixedTimeEquals(fingerprint, wanted))
            {
                found = id;
            }
        }

        if (found is null || Phones.FirstOrDefault(phone => phone.Id == found) is not { } entry)
        {
            return null;
        }

        await NoteSeenAsync(entry, cancellationToken).ConfigureAwait(false);
        return new PhoneIdentity(entry.Id, entry.Name);
    }

    /// <summary>Adds a phone and gives its new token (the pairing, or the simulated phone of the test host).</summary>
    /// <param name="name">The name the phone gave.</param>
    /// <param name="token">A token to use instead of a new one (the test host only).</param>
    /// <param name="cancellationToken">Cancels the writing.</param>
    /// <returns>The token, to send to the phone once.</returns>
    public async ValueTask<string> AddAsync(string name, string? token = null, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        token ??= Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        var id = Guid.NewGuid().ToString("N");
        var fingerprint = Fingerprint(token);
        await turn.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await vault.SetAsync(SecretOf(id), new SecretValue(Convert.ToHexString(fingerprint)), cancellationToken).ConfigureAwait(false);
            var current = settings.Read(PairedPhonesOptions.Section);
            var entry = new PairedPhoneEntry { Id = id, Name = name.Trim(), PairedAt = time.GetUtcNow() };
            await settings.WriteAsync(PairedPhonesOptions.Section, current with { Phones = [.. current.Phones, entry] }, cancellationToken).ConfigureAwait(false);
            (fingerprints ??= await ReadFingerprintsAsync(cancellationToken).ConfigureAwait(false))[id] = fingerprint;
        }
        finally
        {
            turn.Release();
        }

        LogAdded(name.Trim(), id);
        Changed?.Invoke();
        return token;
    }

    /// <summary>Revokes a phone (US4.3): its token opens nothing from now on, and its links close.</summary>
    /// <param name="id">The identity of the phone.</param>
    /// <param name="cancellationToken">Cancels the writing.</param>
    /// <returns>Whether the phone was known.</returns>
    public async ValueTask<bool> RevokeAsync(string id, CancellationToken cancellationToken = default)
    {
        bool known;
        await turn.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            fingerprints?.Remove(id);
            await vault.DeleteAsync(SecretOf(id), cancellationToken).ConfigureAwait(false);
            var current = settings.Read(PairedPhonesOptions.Section);
            known = current.Phones.Any(phone => phone.Id == id);
            if (known)
            {
                await settings.WriteAsync(PairedPhonesOptions.Section, current with { Phones = [.. current.Phones.Where(phone => phone.Id != id)] }, cancellationToken).ConfigureAwait(false);
            }
        }
        finally
        {
            turn.Release();
        }

        LogRevoked(id, known ? "its links are closed" : "it was not in the list");
        Revoked?.Invoke(id);
        Changed?.Invoke();
        return known;
    }

    private static SecretRef SecretOf(string id) => new(SecretPrefix + id);

    private static byte[] Fingerprint(string token) => SHA256.HashData(Encoding.UTF8.GetBytes(token));

    private async ValueTask<Dictionary<string, byte[]>> FingerprintsAsync(CancellationToken cancellationToken)
    {
        if (fingerprints is { } loaded)
        {
            return loaded;
        }

        await turn.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return fingerprints ??= await ReadFingerprintsAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            turn.Release();
        }
    }

    private async ValueTask<Dictionary<string, byte[]>> ReadFingerprintsAsync(CancellationToken cancellationToken)
    {
        var read = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        foreach (var phone in settings.Read(PairedPhonesOptions.Section).Phones)
        {
            if (await vault.GetAsync(SecretOf(phone.Id), cancellationToken).ConfigureAwait(false) is { } secret)
            {
                try
                {
                    read[phone.Id] = Convert.FromHexString(secret.Reveal());
                }
                catch (FormatException)
                {
                    // A damaged entry opens nothing; the phone pairs again.
                    LogDamaged(phone.Name, phone.Id);
                }
            }
            else
            {
                LogDamaged(phone.Name, phone.Id);
            }
        }

        return read;
    }

    private async ValueTask NoteSeenAsync(PairedPhoneEntry entry, CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow();
        if (entry.LastSeen is { } seen && now - seen < SeenStep)
        {
            return;
        }

        await turn.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var current = settings.Read(PairedPhonesOptions.Section);
            var phones = current.Phones.Select(phone => phone.Id == entry.Id ? phone with { LastSeen = now } : phone).ToArray();
            await settings.WriteAsync(PairedPhonesOptions.Section, current with { Phones = phones }, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            turn.Release();
        }

        Changed?.Invoke();
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Phone « {Name} » ({Phone}) added to the paired phones.")]
    private partial void LogAdded(string name, string phone);

    [LoggerMessage(Level = LogLevel.Information, Message = "Phone {Phone} revoked: {Outcome}.")]
    private partial void LogRevoked(string phone, string outcome);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The vault has no readable token fingerprint for phone « {Name} » ({Phone}): it is refused until it is paired again.")]
    private partial void LogDamaged(string name, string phone);
}
