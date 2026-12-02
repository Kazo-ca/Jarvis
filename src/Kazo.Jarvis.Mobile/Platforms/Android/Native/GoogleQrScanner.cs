using Android.Runtime;
using Kazo.Jarvis.Mobile.UI.Mobile.Native;
using Microsoft.Extensions.Logging;
using Microsoft.Maui.ApplicationModel;
using Xamarin.Google.MLKit.Vision.Barcode.Common;
using Xamarin.Google.MLKit.Vision.CodeScanner;

namespace Kazo.Jarvis.Mobile.Native;

/// <summary>
/// Reads the code QR of the PC (US4.2) with the code scanner of Google Play services: its own screen, no camera
/// permission for the app, no image kept. Why a reading gave nothing is logged: the scanner is a module Google Play
/// fetches at first use, and a phone without Google Play has none.
/// </summary>
public sealed partial class GoogleQrScanner : IQrScanner
{
    private readonly ILogger<GoogleQrScanner> logger;

    /// <summary>Creates the scanner.</summary>
    /// <param name="logger">Logs how each reading ended; never the text of the code, which holds the pairing code.</param>
    public GoogleQrScanner(ILogger<GoogleQrScanner> logger)
    {
        this.logger = logger;
    }

    /// <inheritdoc />
    public NativeAvailability Availability => NativeAvailability.Available;

    /// <inheritdoc />
    public Task<string?> ScanAsync(CancellationToken cancellationToken = default)
    {
        var listener = new ScanListener(this);
        try
        {
            var options = new GmsBarcodeScannerOptions.Builder()
                .SetBarcodeFormats(Barcode.FormatQrCode, [])
                .Build();
            var context = Platform.CurrentActivity ?? Android.App.Application.Context;
            var scanner = GmsBarcodeScanning.GetClient(context, options);
            LogStarted(Platform.CurrentActivity is null ? "the application (no activity in front)" : "the activity");
            scanner.StartScan()
                .AddOnSuccessListener(listener)
                .AddOnFailureListener(listener)
                .AddOnCanceledListener(listener);
        }
#pragma warning disable CA1031 // Whatever Google Play raises, the pairing can still be typed.
        catch (Exception exception)
#pragma warning restore CA1031
        {
            LogFailed(exception, exception.Message);
            return Task.FromResult<string?>(null);
        }

        cancellationToken.Register(() => listener.Done.TrySetResult(null));
        return listener.Done.Task;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "The code scanner of Google Play services opens from {Context}.")]
    private partial void LogStarted(string context);

    [LoggerMessage(Level = LogLevel.Information, Message = "The code scanner read a code of {Length} characters.")]
    private partial void LogRead(int length);

    [LoggerMessage(Level = LogLevel.Information, Message = "The code scanner was closed without a code.")]
    private partial void LogCancelled();

    [LoggerMessage(Level = LogLevel.Warning, Message = "The code scanner failed: {Reason}. Without Google Play services, or while its scanner module is still being fetched, the pairing is typed.")]
    private partial void LogFailed(Exception exception, string? reason);

    private sealed class ScanListener(GoogleQrScanner owner) : Java.Lang.Object, Android.Gms.Tasks.IOnSuccessListener, Android.Gms.Tasks.IOnFailureListener, Android.Gms.Tasks.IOnCanceledListener
    {
        public TaskCompletionSource<string?> Done { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public void OnSuccess(Java.Lang.Object? result)
        {
            var text = result?.JavaCast<Barcode>()?.RawValue;
            owner.LogRead(text?.Length ?? 0);
            Done.TrySetResult(text);
        }

        // No Google Play services, or the scanner module could not be fetched: the pairing is typed instead.
        public void OnFailure(Java.Lang.Exception exception)
        {
            owner.LogFailed(exception, exception.Message);
            Done.TrySetResult(null);
        }

        public void OnCanceled()
        {
            owner.LogCancelled();
            Done.TrySetResult(null);
        }
    }
}
