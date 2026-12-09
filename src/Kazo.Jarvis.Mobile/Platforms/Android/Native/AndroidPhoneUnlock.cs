using Android.App;
using Android.Content;
using Android.Hardware.Biometrics;
using Android.OS;
using Kazo.Jarvis.Kernel.PhoneLink;
using Kazo.Jarvis.Mobile.Notifications;
using Kazo.Jarvis.Mobile.UI.Mobile.Native;
using Microsoft.Extensions.Logging;
using Microsoft.Maui.ApplicationModel;

namespace Kazo.Jarvis.Mobile.Native;

/// <summary>
/// Approving an action during a call by unlocking the phone (ADR 0032, section 6): the unlock prompt of Android
/// (<c>BiometricPrompt</c>), with a strong biometric or the PIN, pattern or password of the phone from Android 11
/// (Android 10: the same through <c>setDeviceCredentialAllowed</c>; Android 9: a biometric only). One attempt per
/// prompt: a wrong finger or face closes it and counts as a failure. Without a screen in front (the app in the
/// background, the car), the prompt cannot show and the action waits.
/// </summary>
public sealed partial class AndroidPhoneUnlock : IPhoneUnlock
{
    // BiometricManager.Authenticators.BIOMETRIC_STRONG | DEVICE_CREDENTIAL.
    private const int StrongOrCredential = 0x000F | 0x8000;

    // BiometricPrompt.BIOMETRIC_ERROR_*.
    private const int ErrorCanceled = 5;
    private const int ErrorLockout = 7;
    private const int ErrorLockoutPermanent = 9;
    private const int ErrorUserCanceled = 10;
    private const int ErrorNegativeButton = 13;

    private readonly ILogger<AndroidPhoneUnlock> logger;

    /// <summary>Creates the unlock.</summary>
    /// <param name="logger">Where each prompt and its end are written, for the tests on a real phone.</param>
    public AndroidPhoneUnlock(ILogger<AndroidPhoneUnlock> logger)
    {
        this.logger = logger;
    }

    /// <inheritdoc />
    public Task<NativeAvailability> CheckAsync(CancellationToken cancellationToken = default)
    {
        NativeAvailability availability;
        if (!OperatingSystem.IsAndroidVersionAtLeast(28))
        {
            availability = NativeAvailability.Unavailable(NativeReasons.NoDevice);
        }
        else if (Platform.AppContext.GetSystemService(Context.KeyguardService) is KeyguardManager { IsDeviceSecure: false })
        {
            // No PIN, pattern or password: nothing proves who holds the phone.
            availability = NativeAvailability.Unavailable(NativeReasons.PermissionDenied);
        }
        else
        {
            availability = NativeAvailability.Available;
        }

        LogChecked(availability.IsAvailable, availability.Reason);
        return Task.FromResult(availability);
    }

    /// <inheritdoc />
    public async Task<PhoneUnlockResult> UnlockAsync(PhoneConfirmation confirmation, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(confirmation);
        if (!OperatingSystem.IsAndroidVersionAtLeast(28) || Platform.CurrentActivity is not { } activity || activity.IsFinishing)
        {
            LogNoScreen(confirmation.Id);
            return PhoneUnlockResult.Unavailable;
        }

        var ended = new TaskCompletionSource<PhoneUnlockResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        var signal = new CancellationSignal();
        await using var closing = cancellationToken.Register(() => MainThread.BeginInvokeOnMainThread(signal.Cancel));
        try
        {
            await MainThread.InvokeOnMainThreadAsync(() =>
            {
                var builder = new BiometricPrompt.Builder(activity)
                    .SetTitle(NoticeTexts.UnlockTitle)!
                    .SetDescription(confirmation.Summary)!;
                if (OperatingSystem.IsAndroidVersionAtLeast(30))
                {
                    builder.SetAllowedAuthenticators(StrongOrCredential);
                }
                else if (OperatingSystem.IsAndroidVersionAtLeast(29))
                {
#pragma warning disable CA1422 // Android 10 only: replaced by setAllowedAuthenticators.
                    builder.SetDeviceCredentialAllowed(true);
#pragma warning restore CA1422
                }
                else
                {
                    builder.SetNegativeButton(NoticeTexts.Refuse, activity.MainExecutor!, new CancelListener(ended));
                }

                LogShown(confirmation.Id, confirmation.Critical, (int)Build.VERSION.SdkInt);
                builder.Build().Authenticate(signal, activity.MainExecutor!, new Callback(ended, signal));
            }).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is Java.Lang.Exception or InvalidOperationException)
        {
            LogFailedToShow(exception, confirmation.Id);
            return PhoneUnlockResult.Unavailable;
        }

        var result = await ended.Task.ConfigureAwait(false);
        LogEnded(confirmation.Id, result);
        return result;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Unlock: the phone can approve during a call: {Available} ({Reason}).")]
    private partial void LogChecked(bool available, string? reason);

    [LoggerMessage(Level = LogLevel.Information, Message = "Unlock: no screen in front for {Request}; the action waits.")]
    private partial void LogNoScreen(Guid request);

    [LoggerMessage(Level = LogLevel.Information, Message = "Unlock: prompt shown for {Request} (critical: {Critical}) on Android {Api}.")]
    private partial void LogShown(Guid request, bool critical, int api);

    [LoggerMessage(Level = LogLevel.Information, Message = "Unlock: prompt for {Request} ended {Result}.")]
    private partial void LogEnded(Guid request, PhoneUnlockResult result);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Unlock: the prompt for {Request} could not be shown; the action waits.")]
    private partial void LogFailedToShow(Exception exception, Guid request);

    private sealed class Callback(TaskCompletionSource<PhoneUnlockResult> ended, CancellationSignal signal) : BiometricPrompt.AuthenticationCallback
    {
        public override void OnAuthenticationSucceeded(BiometricPrompt.AuthenticationResult? result) =>
            ended.TrySetResult(PhoneUnlockResult.Unlocked);

        public override void OnAuthenticationFailed()
        {
            // One wrong finger or face: the attempt is counted by the PC, and the prompt closes.
            ended.TrySetResult(PhoneUnlockResult.Failed);
            signal.Cancel();
        }

        public override void OnAuthenticationError(BiometricErrorCode errorCode, Java.Lang.ICharSequence? errString)
        {
            ended.TrySetResult((int)errorCode switch
            {
                ErrorUserCanceled or ErrorNegativeButton => PhoneUnlockResult.Cancelled,
                ErrorLockout or ErrorLockoutPermanent => PhoneUnlockResult.Failed,
                ErrorCanceled => PhoneUnlockResult.Unavailable,
                _ => PhoneUnlockResult.Unavailable,
            });
        }
    }

    private sealed class CancelListener(TaskCompletionSource<PhoneUnlockResult> ended) : Java.Lang.Object, IDialogInterfaceOnClickListener
    {
        public void OnClick(IDialogInterface? dialog, int which) => ended.TrySetResult(PhoneUnlockResult.Cancelled);
    }
}
