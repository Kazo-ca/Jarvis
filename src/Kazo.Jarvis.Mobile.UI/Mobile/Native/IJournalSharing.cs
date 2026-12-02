namespace Kazo.Jarvis.Mobile.UI.Mobile.Native;

/// <summary>
/// Hands the journal of the phone to another app (ADR 0028, section 5): the share sheet of Android in the MAUI host,
/// so the user can send it by mail or save it. The web version has none.
/// </summary>
public interface IJournalSharing
{
    /// <summary>Whether the journal can be shared here.</summary>
    NativeAvailability Availability { get; }

    /// <summary>Opens the share sheet with the journal as a text file.</summary>
    /// <param name="text">The journal.</param>
    /// <param name="cancellationToken">Cancels the sharing.</param>
    /// <returns>When the sheet is shown.</returns>
    Task ShareAsync(string text, CancellationToken cancellationToken = default);
}

/// <summary>No share sheet: the web version, where the journal is read on the screen.</summary>
public sealed class NoJournalSharing : IJournalSharing
{
    /// <inheritdoc />
    public NativeAvailability Availability { get; } = NativeAvailability.Unavailable(NativeReasons.NotSupported);

    /// <inheritdoc />
    public Task ShareAsync(string text, CancellationToken cancellationToken = default) => Task.CompletedTask;
}
