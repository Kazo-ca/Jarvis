using Android.App;
using Android.Content;
using Kazo.Jarvis.Kernel.PhoneLink;
using Kazo.Jarvis.Mobile.Notifications;
using Kazo.Jarvis.Mobile.UI.Mobile.Native;
using Microsoft.Extensions.Logging;
using Microsoft.Maui.ApplicationModel;

namespace Kazo.Jarvis.Mobile.Voice;

/// <summary>
/// The phone rings for Jarvis on Android (ADR 0032, sections 2 and 10): an incoming self-managed call declared to Android
/// (<see cref="JarvisCalls"/>), shown by the full-screen notification of <see cref="IncomingCallNotice"/> with the call
/// ringtone, so the lock screen, the car and a Bluetooth headset can take it. When Android refuses the call (Android 7,
/// another call going on), the notification rings alone.
/// </summary>
public sealed partial class AndroidIncomingCall : IIncomingCall, IDisposable
{
    private readonly ILogger<AndroidIncomingCall> logger;
    private readonly Lock gate = new();
    private Guid? current;

    /// <summary>Creates the ringing and listens to the answers given outside the app.</summary>
    /// <param name="logger">Where each call rung, accepted or stopped is written.</param>
    public AndroidIncomingCall(ILogger<AndroidIncomingCall> logger)
    {
        this.logger = logger;
        JarvisCalls.IncomingAnswered += OnAnswered;
        IncomingCallNotice.EnsureChannel(Platform.AppContext);
    }

    /// <inheritdoc />
    public event Action<Guid, bool>? Answered;

    /// <inheritdoc />
    public Task<NativeAvailability> CheckAsync(CancellationToken cancellationToken = default)
    {
        NativeAvailability availability;
        if (!OperatingSystem.IsAndroidVersionAtLeast(26))
        {
            availability = NativeAvailability.Unavailable(NativeReasons.NoDevice);
        }
        else if (Platform.AppContext.GetSystemService(Context.NotificationService) is not NotificationManager manager
            || !manager.AreNotificationsEnabled()
            || manager.GetNotificationChannel(IncomingCallNotice.Channel)?.Importance is NotificationImportance.None
            || (OperatingSystem.IsAndroidVersionAtLeast(34) && !manager.CanUseFullScreenIntent()))
        {
            // Android 14 grants the full screen to calling apps, but the user can take it back in the settings.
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
    public void Ring(PhoneRing ring)
    {
        ArgumentNullException.ThrowIfNull(ring);
        lock (gate)
        {
            if (current == ring.Id)
            {
                return;
            }

            current = ring.Id;
        }

        LogRing(ring.Id, ring.Critical);
        var context = Platform.AppContext;
        if (!JarvisCalls.Ring(context, ring))
        {
            IncomingCallNotice.Show(context, ring);
        }
    }

    /// <inheritdoc />
    public void Accept(Guid ring)
    {
        Forget(ring);
        JarvisCalls.Accept(ring);
        IncomingCallNotice.Cancel(Platform.AppContext, ring);
    }

    /// <inheritdoc />
    public void Stop(Guid ring)
    {
        Forget(ring);
        JarvisCalls.Stop(ring);
        IncomingCallNotice.Cancel(Platform.AppContext, ring);
    }

    /// <inheritdoc />
    public void Dispose() => JarvisCalls.IncomingAnswered -= OnAnswered;

    private void Forget(Guid ring)
    {
        lock (gate)
        {
            if (current == ring)
            {
                current = null;
            }
        }
    }

    private void OnAnswered(Guid ring, bool accept) => Answered?.Invoke(ring, accept);

    [LoggerMessage(Level = LogLevel.Information, Message = "Incoming call: the phone rings for {Ring} (critical: {Critical}).")]
    private partial void LogRing(Guid ring, bool critical);

    [LoggerMessage(Level = LogLevel.Information, Message = "Incoming call: the phone can ring in full screen: {Available} ({Reason}).")]
    private partial void LogChecked(bool available, string? reason);
}
