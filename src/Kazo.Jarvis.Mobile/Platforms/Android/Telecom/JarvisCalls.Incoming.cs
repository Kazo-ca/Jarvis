using Android.Content;
using Android.OS;
using Android.Telecom;
using Kazo.Jarvis.Kernel.PhoneLink;
using Kazo.Jarvis.Mobile.Notifications;
using Microsoft.Extensions.Logging;
using AndroidUri = Android.Net.Uri;

namespace Kazo.Jarvis.Mobile.Voice;

/// <summary>
/// The calls of Jarvis to the phone (ADR 0032, sections 2 and 10): an incoming self-managed call on the "Jarvis" account,
/// whose connection <see cref="JarvisConnectionService"/> hands back, and whose ringing screen is the full-screen
/// notification of <see cref="IncomingCallNotice"/>. Accepted, the connection waits for the call mode, which takes it
/// in <see cref="PlaceAsync"/> instead of placing a new call.
/// </summary>
public static partial class JarvisCalls
{
    /// <summary>The extra that carries the identity of the call, in the call and in the intents of its screen.</summary>
    public const string RingExtra = "ca.kazo.jarvis.RING";

    private static PhoneRing? ringing;
    private static JarvisConnection? incoming;
    private static JarvisConnection? accepted;

    /// <summary>
    /// "Accept" (<see langword="true"/>) or "Decline" pressed outside the app: the full-screen screen, the notification,
    /// the car or a headset. <see cref="AndroidIncomingCall"/> listens to it.
    /// </summary>
    public static event Action<Guid, bool>? IncomingAnswered;

    /// <summary>The call ringing now, if any.</summary>
    public static PhoneRing? Ringing
    {
        get
        {
            lock (Gate)
            {
                return ringing;
            }
        }
    }

    /// <summary>
    /// Rings for <paramref name="ring"/> through Android, from Android 8. Never throws.
    /// </summary>
    /// <param name="context">The application.</param>
    /// <param name="ring">The call from the PC.</param>
    /// <returns>Whether Android took the call; otherwise the caller shows the ringing notification itself.</returns>
    public static bool Ring(Context context, PhoneRing ring)
    {
        ArgumentNullException.ThrowIfNull(ring);
        lock (Gate)
        {
            ringing = ring;
        }

        if (!OperatingSystem.IsAndroidVersionAtLeast(26))
        {
            LogTooOld(Logger, (int)Build.VERSION.SdkInt);
            return false;
        }

        try
        {
            if (context.GetSystemService(Context.TelecomService) is not TelecomManager telecom)
            {
                LogNoTelecom(Logger);
                return false;
            }

            var handle = RegisterAccount(context, telecom);
            if (!telecom.IsIncomingCallPermitted(handle))
            {
                LogIncomingNotPermitted(Logger, ring.Id);
                return false;
            }

            var call = new Bundle();
            call.PutString(RingExtra, ring.Id.ToString());
            var extras = new Bundle();
            extras.PutBundle(TelecomManager.ExtraIncomingCallExtras, call);
            extras.PutParcelable(TelecomManager.ExtraIncomingCallAddress, AndroidUri.FromParts(PhoneAccount.SchemeSip, "jarvis", null));
            telecom.AddNewIncomingCall(handle, extras);
            LogIncomingAdded(Logger, ring.Id, (int)Build.VERSION.SdkInt);
            return true;
        }
        catch (Exception exception) when (exception is Java.Lang.SecurityException or Java.Lang.IllegalArgumentException
            or Java.Lang.UnsupportedOperationException or Java.Lang.IllegalStateException)
        {
            LogIncomingFailed(Logger, ring.Id, exception);
            return false;
        }
    }

    /// <summary>The PC gave the call to this phone: the declared call becomes active and waits for the call mode.</summary>
    /// <param name="ring">The identity of the call.</param>
    public static void Accept(Guid ring)
    {
        JarvisConnection? connection;
        lock (Gate)
        {
            if (ringing?.Id != ring)
            {
                return;
            }

            ringing = null;
            (connection, incoming) = (incoming, null);
            connection = connection is { Ended: false } ? connection : null;
            accepted = connection;
        }

        connection?.SetActive();
        LogAccepted(Logger, ring, connection is not null);
    }

    /// <summary>The ringing stops: declined, taken on another phone, or over. Nothing when it does not ring.</summary>
    /// <param name="ring">The identity of the call.</param>
    public static void Stop(Guid ring)
    {
        JarvisConnection? connection;
        lock (Gate)
        {
            if (ringing?.Id != ring)
            {
                return;
            }

            ringing = null;
            (connection, incoming) = (incoming, null);
        }

        connection?.End(Causes.Rejected);
        LogStopped(Logger, ring, connection is not null);
    }

    /// <summary>"Accept" or "Decline" pressed outside the app (screen, notification, car, headset).</summary>
    /// <param name="ring">The identity of the call.</param>
    /// <param name="accept">Whether it was "Accept".</param>
    internal static void Deliver(Guid ring, bool accept)
    {
        var listening = IncomingAnswered is not null;
        LogPressed(Logger, ring, accept, listening);

        // The ringtone stops at once; the PC's answer then accepts or stops the call.
        IncomingCallNotice.Cancel(Microsoft.Maui.ApplicationModel.Platform.AppContext, ring);
        IncomingAnswered?.Invoke(ring, accept);
    }

    /// <summary>The service created the connection of an incoming call.</summary>
    /// <param name="connection">The connection, ringing.</param>
    /// <returns>Whether the call still rings; otherwise the connection is ended.</returns>
    internal static bool IncomingCreated(JarvisConnection connection)
    {
        bool rings;
        lock (Gate)
        {
            rings = ringing is { } current && (connection.Ring is not { } id || id == current.Id);
            if (rings)
            {
                incoming?.End(Causes.Canceled);
                incoming = connection;
            }
        }

        LogIncomingCreated(Logger, connection.Ring, rings);
        if (!rings)
        {
            connection.End(Causes.Canceled);
        }

        return rings;
    }

    /// <summary>Android asks the app to show its ringing screen: the full-screen notification.</summary>
    /// <param name="context">The service.</param>
    internal static void ShowIncoming(Context context)
    {
        if (Ringing is { } ring)
        {
            IncomingCallNotice.Show(context, ring);
        }
    }

    /// <summary>Android refused the incoming call (another call going on): the notification rings alone.</summary>
    /// <param name="context">The service.</param>
    internal static void IncomingRefused(Context context)
    {
        LogIncomingRefused(Logger);
        ShowIncoming(context);
    }

    /// <summary>The call accepted, once, for the call mode; <see langword="null"/> when none or already over.</summary>
    /// <returns>The active connection, or <see langword="null"/>.</returns>
    private static JarvisConnection? TakeAccepted()
    {
        lock (Gate)
        {
            var connection = accepted;
            accepted = null;
            return connection is { Ended: false } ? connection : null;
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Telecom: Jarvis calls ({Ring}) on Android {Api}; the call is declared as incoming.")]
    private static partial void LogIncomingAdded(ILogger logger, Guid ring, int api);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Telecom: an incoming call is not permitted now ({Ring}); the notification rings alone.")]
    private static partial void LogIncomingNotPermitted(ILogger logger, Guid ring);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Telecom: the incoming call {Ring} could not be declared; the notification rings alone.")]
    private static partial void LogIncomingFailed(ILogger logger, Guid ring, Exception exception);

    [LoggerMessage(Level = LogLevel.Information, Message = "Telecom: the connection of the incoming call {Ring} is created (still ringing: {Rings}).")]
    private static partial void LogIncomingCreated(ILogger logger, Guid? ring, bool rings);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Telecom: Android refused the incoming call (another call may be going on); the notification rings alone.")]
    private static partial void LogIncomingRefused(ILogger logger);

    [LoggerMessage(Level = LogLevel.Information, Message = "Telecom: call {Ring} accepted (declared to Android: {Declared}).")]
    private static partial void LogAccepted(ILogger logger, Guid ring, bool declared);

    [LoggerMessage(Level = LogLevel.Information, Message = "Telecom: call {Ring} stops ringing (declared to Android: {Declared}).")]
    private static partial void LogStopped(ILogger logger, Guid ring, bool declared);

    [LoggerMessage(Level = LogLevel.Information, Message = "Telecom: the ringing screen of {Ring} is shown, in full screen when allowed.")]
    internal static partial void LogRingShown(ILogger logger, Guid ring);

    [LoggerMessage(Level = LogLevel.Information, Message = "Telecom: call {Ring} answered outside the app (accept: {Accept}); the link listens: {Listening}.")]
    private static partial void LogPressed(ILogger logger, Guid ring, bool accept, bool listening);
}
