using Android.Runtime;
using Kazo.Jarvis.Mobile.UI.Mobile.Native;
using Microsoft.Maui.ApplicationModel;
using Xamarin.Google.MLKit.Vision.Barcode.Common;
using Xamarin.Google.MLKit.Vision.CodeScanner;

namespace Kazo.Jarvis.Mobile.Native;

/// <summary>
/// Reads the code QR of the PC (US4.2) with the code scanner of Google Play services: its own screen, no camera
/// permission for the app, no image kept.
/// </summary>
public sealed class GoogleQrScanner : IQrScanner
{
    /// <inheritdoc />
    public NativeAvailability Availability => NativeAvailability.Available;

    /// <inheritdoc />
    public Task<string?> ScanAsync(CancellationToken cancellationToken = default)
    {
        var options = new GmsBarcodeScannerOptions.Builder()
            .SetBarcodeFormats(Barcode.FormatQrCode, [])
            .Build();
        var context = Platform.CurrentActivity ?? Android.App.Application.Context;
        var scanner = GmsBarcodeScanning.GetClient(context, options);
        var listener = new ScanListener();
        scanner.StartScan()
            .AddOnSuccessListener(listener)
            .AddOnFailureListener(listener)
            .AddOnCanceledListener(listener);
        cancellationToken.Register(() => listener.Done.TrySetResult(null));
        return listener.Done.Task;
    }

    private sealed class ScanListener : Java.Lang.Object, Android.Gms.Tasks.IOnSuccessListener, Android.Gms.Tasks.IOnFailureListener, Android.Gms.Tasks.IOnCanceledListener
    {
        public TaskCompletionSource<string?> Done { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public void OnSuccess(Java.Lang.Object? result) => Done.TrySetResult(result?.JavaCast<Barcode>()?.RawValue);

        // No Google Play services, or the scanner module could not be fetched: the pairing is typed instead.
        public void OnFailure(Java.Lang.Exception exception) => Done.TrySetResult(null);

        public void OnCanceled() => Done.TrySetResult(null);
    }
}
