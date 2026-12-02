using System.Text.Json;
using Kazo.Jarvis.Mobile.UI.Mobile.Native;
using Microsoft.Maui.Storage;

namespace Kazo.Jarvis.Mobile.Native;

/// <summary>
/// The paired PC in the secure storage of Android (US4.2; ADR 0028, section 5): the Keystore encrypts it, so the token
/// never lies in clear in the files of the app.
/// </summary>
public sealed class SecurePairedPcStore : IPairedPcStore
{
    private const string Key = "jarvis.paired-pc";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <inheritdoc />
    public event Action? Changed;

    /// <inheritdoc />
    public async ValueTask<PairedPc?> ReadAsync(CancellationToken cancellationToken = default)
    {
        var text = await SecureStorage.Default.GetAsync(Key).ConfigureAwait(false);
        if (string.IsNullOrEmpty(text))
        {
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize<PairedPc>(text, Json);
        }
        catch (JsonException)
        {
            // Unreadable: the phone pairs again.
            return null;
        }
    }

    /// <inheritdoc />
    public async ValueTask SaveAsync(PairedPc pc, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(pc);
        await SecureStorage.Default.SetAsync(Key, JsonSerializer.Serialize(pc, Json)).ConfigureAwait(false);
        Changed?.Invoke();
    }

    /// <inheritdoc />
    public ValueTask ForgetAsync(CancellationToken cancellationToken = default)
    {
        SecureStorage.Default.Remove(Key);
        Changed?.Invoke();
        return ValueTask.CompletedTask;
    }
}
