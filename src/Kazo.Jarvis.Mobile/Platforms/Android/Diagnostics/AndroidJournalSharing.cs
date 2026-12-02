using Kazo.Jarvis.Mobile.UI.Mobile.Native;
using Microsoft.Extensions.Logging;
using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.ApplicationModel.DataTransfer;
using Microsoft.Maui.Storage;

namespace Kazo.Jarvis.Mobile.Diagnostics;

/// <summary>
/// Shares the journal of the phone through Android's share sheet (mail, Drive, a messaging app): a text file in the
/// cache of the app, which is the only place another app may read from.
/// </summary>
public sealed partial class AndroidJournalSharing : IJournalSharing
{
    private readonly ILogger<AndroidJournalSharing> logger;

    /// <summary>Creates the sharing.</summary>
    /// <param name="logger">Logs a sheet that could not open.</param>
    public AndroidJournalSharing(ILogger<AndroidJournalSharing> logger)
    {
        this.logger = logger;
    }

    /// <inheritdoc />
    public NativeAvailability Availability => NativeAvailability.Available;

    /// <inheritdoc />
    public async Task ShareAsync(string text, CancellationToken cancellationToken = default)
    {
        try
        {
            var file = Path.Combine(FileSystem.CacheDirectory, $"jarvis-phone-journal-{DateTime.Now:yyyyMMdd-HHmmss}.txt");
            await File.WriteAllTextAsync(file, text, cancellationToken).ConfigureAwait(false);
            await MainThread.InvokeOnMainThreadAsync(() => Share.Default.RequestAsync(new ShareFileRequest
            {
                Title = "Jarvis",
                File = new ShareFile(file, "text/plain"),
            })).ConfigureAwait(false);
        }
#pragma warning disable CA1031 // Whatever Android raises, the journal stays readable on the screen.
        catch (Exception exception)
#pragma warning restore CA1031
        {
            LogShareFailed(exception);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The journal could not be shared.")]
    private partial void LogShareFailed(Exception exception);
}
