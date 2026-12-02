namespace Kazo.Jarvis.Mobile.UI.Mobile.Native;

/// <summary>
/// Reads a QR code with the camera (US4.2; ADR 0028, section 5): the Google code scanner in the MAUI host. The web
/// version has none; it says so and the pairing is typed.
/// </summary>
public interface IQrScanner
{
    /// <summary>Whether the camera can read a code here.</summary>
    NativeAvailability Availability { get; }

    /// <summary>Opens the camera until a code is read or the user goes back.</summary>
    /// <param name="cancellationToken">Cancels the reading.</param>
    /// <returns>The text of the code, or <see langword="null"/> when the user went back.</returns>
    Task<string?> ScanAsync(CancellationToken cancellationToken = default);
}

/// <summary>No camera: the web version (ADR 0028, section 4), and any host that gives no scanner.</summary>
public sealed class NoQrScanner : IQrScanner
{
    /// <inheritdoc />
    public NativeAvailability Availability { get; } = NativeAvailability.Unavailable("No QR code reader in the web version.");

    /// <inheritdoc />
    public Task<string?> ScanAsync(CancellationToken cancellationToken = default) => Task.FromResult<string?>(null);
}
